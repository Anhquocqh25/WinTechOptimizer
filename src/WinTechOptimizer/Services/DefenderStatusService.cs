using System.Text;
using System.Text.Json;
using Microsoft.Win32;
using WinTechOptimizer.Models;

namespace WinTechOptimizer.Services;

public sealed record DefenderStatusReport(
    string Summary,
    bool IsProtectionActive,
    bool IsTamperProtected,
    bool? RealTimeProtectionEnabled,
    bool WinDefendRunning,
    bool PolicyDisableAntiSpyware,
    bool PolicyDisableRealtimeMonitoring,
    IReadOnlyList<string> ThirdPartyAvProducts);

public sealed class DefenderStatusService
{
    public static DefenderStatusService Instance { get; } = new();

    private readonly Func<IRegistryAccessor> _registryFactory;
    private readonly Func<ICommandRunner> _commandRunnerFactory;
    private readonly Func<ISystemEnvironment> _environmentFactory;

    private DefenderStatusService()
        : this(
            () => SystemCommandHelper.Registry,
            () => SystemCommandHelper.CommandRunner,
            () => SystemCommandHelper.Environment)
    {
    }

    public DefenderStatusService(
        IRegistryAccessor registry,
        ICommandRunner commandRunner,
        ISystemEnvironment environment)
        : this(() => registry, () => commandRunner, () => environment)
    {
    }

    private DefenderStatusService(
        Func<IRegistryAccessor> registryFactory,
        Func<ICommandRunner> commandRunnerFactory,
        Func<ISystemEnvironment> environmentFactory)
    {
        _registryFactory = registryFactory;
        _commandRunnerFactory = commandRunnerFactory;
        _environmentFactory = environmentFactory;
    }

    public DefenderStatusReport Inspect()
    {
        var reg = _registryFactory();
        var runner = _commandRunnerFactory();
        _ = _environmentFactory();

        bool policyDisableAntiSpyware = ReadDword(reg, @"SOFTWARE\Policies\Microsoft\Windows Defender", "DisableAntiSpyware") == 1;
        bool policyDisableRt = ReadDword(reg, @"SOFTWARE\Policies\Microsoft\Windows Defender\Real-Time Protection", "DisableRealtimeMonitoring") == 1;
        int? tamperReg = ReadDword(reg, @"SOFTWARE\Microsoft\Windows Defender\Features", "TamperProtection");
        bool regTamperProtected = tamperReg is 1 or 5;

        int? winDefendStart = ReadDword(reg, @"SYSTEM\CurrentControlSet\Services\WinDefend", "Start");
        bool winDefendServiceRunning = false;
        bool winDefendServiceExists = winDefendStart.HasValue;

        if (winDefendServiceExists)
        {
            var scResult = runner.Run(new ProcessRunRequest("sc.exe", "query WinDefend", TimeoutMs: 10_000));
            if (scResult.ExitCode == 0 &&
                scResult.Output.Contains("RUNNING", StringComparison.OrdinalIgnoreCase))
            {
                winDefendServiceRunning = true;
            }
        }

        bool? amServiceEnabled = null;
        bool? antivirusEnabled = null;
        bool? realTimeEnabled = null;
        bool? mpTamperProtected = null;
        bool? prefDisableRt = null;
        var thirdPartyAv = new List<string>();

        var psScript = @"
$mp = $null
$pref = $null
try { $mp = Get-MpComputerStatus -ErrorAction Stop | Select-Object AMServiceEnabled, AntivirusEnabled, RealTimeProtectionEnabled, IsTamperProtected } catch {}
try { $pref = Get-MpPreference -ErrorAction Stop | Select-Object DisableRealtimeMonitoring } catch {}
$avs = @()
try {
    $avs = @(Get-CimInstance -Namespace root\SecurityCenter2 -ClassName AntiVirusProduct -ErrorAction Stop | ForEach-Object {
        [PSCustomObject]@{ displayName = $_.displayName; productState = $_.productState }
    })
} catch {}
[PSCustomObject]@{
    Mp = $mp
    Pref = $pref
    AvProducts = $avs
} | ConvertTo-Json -Depth 4 -Compress
";
        var encoded = Convert.ToBase64String(Encoding.Unicode.GetBytes(psScript));
        var psResult = runner.Run(new ProcessRunRequest(
            "powershell.exe",
            $"-NoProfile -NonInteractive -ExecutionPolicy Bypass -EncodedCommand {encoded}",
            TimeoutMs: 15_000));

        if (psResult.ExitCode == 0 && !string.IsNullOrWhiteSpace(psResult.Output))
        {
            try
            {
                using var doc = JsonDocument.Parse(psResult.Output);
                var root = doc.RootElement;

                if (root.TryGetProperty("Mp", out var mpEl) && mpEl.ValueKind == JsonValueKind.Object)
                {
                    amServiceEnabled = ReadNullableBool(mpEl, "AMServiceEnabled");
                    antivirusEnabled = ReadNullableBool(mpEl, "AntivirusEnabled");
                    realTimeEnabled = ReadNullableBool(mpEl, "RealTimeProtectionEnabled");
                    mpTamperProtected = ReadNullableBool(mpEl, "IsTamperProtected");
                }

                if (root.TryGetProperty("Pref", out var prefEl) && prefEl.ValueKind == JsonValueKind.Object)
                {
                    prefDisableRt = ReadNullableBool(prefEl, "DisableRealtimeMonitoring");
                }

                if (root.TryGetProperty("AvProducts", out var avEl))
                {
                    IEnumerable<JsonElement> items = avEl.ValueKind == JsonValueKind.Array
                        ? avEl.EnumerateArray()
                        : avEl.ValueKind == JsonValueKind.Object ? [avEl] : [];

                    foreach (var av in items)
                    {
                        var name = av.TryGetProperty("displayName", out var nEl) ? nEl.GetString() : null;
                        if (string.IsNullOrWhiteSpace(name)) continue;
                        if (name.Contains("Windows Defender", StringComparison.OrdinalIgnoreCase) ||
                            name.Contains("Microsoft Defender", StringComparison.OrdinalIgnoreCase))
                            continue;

                        // ProductState bit 0x1000 indicates enabled in SecurityCenter2
                        bool avEnabled = true;
                        if (av.TryGetProperty("productState", out var stEl) && stEl.TryGetInt32(out int state))
                            avEnabled = (state & 0x1000) != 0;

                        if (avEnabled && !thirdPartyAv.Contains(name, StringComparer.OrdinalIgnoreCase))
                            thirdPartyAv.Add(name);
                    }
                }
            }
            catch
            {
                // Ignore malformed JSON from PowerShell; rely on service & registry checks
            }
        }

        bool isTamperProtected = mpTamperProtected ?? regTamperProtected;
        bool hasPolicyDisable = policyDisableAntiSpyware || policyDisableRt;

        // Determine true protection status: runtime/MpComputerStatus/WinDefend beats policy flag!
        bool runtimeActive = realTimeEnabled == true
                             || (amServiceEnabled == true && antivirusEnabled == true && prefDisableRt != true)
                             || (realTimeEnabled is null && winDefendServiceRunning && isTamperProtected);

        string summary;
        if (runtimeActive)
        {
            if (hasPolicyDisable)
                summary = "Active (Tamper Protection / Runtime Active — Policy Ignored)";
            else if (isTamperProtected)
                summary = "Active (Tamper Protected)";
            else
                summary = "Active";
        }
        else if (thirdPartyAv.Count > 0)
        {
            summary = $"Managed by {string.Join(", ", thirdPartyAv)}";
        }
        else if (realTimeEnabled == false && winDefendServiceRunning)
        {
            summary = hasPolicyDisable ? "Real-Time Disabled (Service Running)" : "Real-Time Off";
        }
        else if (!winDefendServiceRunning && (winDefendStart == 4 || hasPolicyDisable))
        {
            summary = hasPolicyDisable ? "Disabled (Policy)" : "Disabled (Service)";
        }
        else if (hasPolicyDisable && !winDefendServiceExists)
        {
            summary = "Disabled (Policy)";
        }
        else if (winDefendServiceRunning)
        {
            summary = hasPolicyDisable
                ? "Active (Runtime Running — Policy Unverified)"
                : "Active";
            runtimeActive = true;
        }
        else
        {
            summary = "Inactive / Unknown";
        }

        return new DefenderStatusReport(
            Summary: summary,
            IsProtectionActive: runtimeActive,
            IsTamperProtected: isTamperProtected,
            RealTimeProtectionEnabled: realTimeEnabled,
            WinDefendRunning: winDefendServiceRunning,
            PolicyDisableAntiSpyware: policyDisableAntiSpyware,
            PolicyDisableRealtimeMonitoring: policyDisableRt,
            ThirdPartyAvProducts: thirdPartyAv);
    }

    public static DefenderStatusReport GetCurrentStatus() => Instance.Inspect();

    private static int? ReadDword(IRegistryAccessor reg, string subKey, string valueName)
    {
        var snap = reg.ReadValue(RegistryHive.LocalMachine, RegistryView.Registry64, subKey, valueName);
        if (snap is not { Exists: true, Value: not null }) return null;
        try { return Convert.ToInt32(snap.Value); }
        catch { return null; }
    }

    private static bool? ReadNullableBool(JsonElement obj, string propName)
    {
        if (!obj.TryGetProperty(propName, out var el)) return null;
        return el.ValueKind switch
        {
            JsonValueKind.True => true,
            JsonValueKind.False => false,
            _ => null
        };
    }
}
