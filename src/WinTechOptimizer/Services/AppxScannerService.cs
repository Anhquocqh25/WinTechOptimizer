using System.Text;
using System.Text.Json;
using WinTechOptimizer.Models;

namespace WinTechOptimizer.Services;

public sealed class AppxScannerService
{
    private static readonly string[] ProtectedPatterns =
    [
        "VCLibs", "NET.Native", "UI.Xaml", "WindowsAppRuntime",
        "ShellExperienceHost", "StartMenuExperienceHost", "WindowsStore",
        "DesktopAppInstaller", "SecHealthUI", "AAD.BrokerPlugin",
        "AccountsControl", "LockApp", "CloudExperienceHost", "Win32WebViewHost"
    ];

    private static readonly string[] KnownSafeBloat =
    [
        "BingWeather", "BingNews", "BingSports", "BingFinance", "BingSearch",
        "MicrosoftSolitaireCollection", "GetHelp", "Getstarted", "SkypeApp",
        "MicrosoftOfficeHub", "Clipchamp", "Microsoft3DViewer", "MixedReality",
        "YourPhone", "ZuneMusic", "ZuneVideo", "MicrosoftTeams", "DevHome",
        "OutlookForWindows", "PowerAutomateDesktop", "OneConnect", "People",
        "FeedbackHub", "Maps", "WindowsMaps", "549981C3F5F10"
    ];

    private readonly ICommandRunner _commandRunner;

    public AppxScannerService()
        : this(null)
    {
    }

    public AppxScannerService(ICommandRunner? commandRunner = null)
    {
        _commandRunner = commandRunner ?? SystemCommandHelper.CommandRunner;
    }

    public static List<AppxPackageItem> ScanInstalledApps() =>
        ScanInstalledApps(AppxRemovalScope.CurrentUserOnly);

    public static List<AppxPackageItem> ScanInstalledApps(AppxRemovalScope scope) =>
        new AppxScannerService().Scan(scope);

    public static bool RemovePackage(AppxPackageItem item) =>
        RemovePackage(item, item.ScannedScope).IsSuccessOrReboot;

    public static OperationResult RemovePackage(AppxPackageItem item, AppxRemovalScope scope) =>
        new AppxScannerService().Remove(item, scope);

    public List<AppxPackageItem> Scan(AppxRemovalScope scope = AppxRemovalScope.CurrentUserOnly)
    {
        var allUsersFlag = scope == AppxRemovalScope.AllUsersAndProvisioned ? " -AllUsers" : string.Empty;
        var res = RunPowerShell($@"
Get-AppxPackage{allUsersFlag} | Where-Object {{ $_.IsFramework -eq $false -and $_.SignatureKind -ne 'System' }} |
Select-Object Name, PackageFullName, Version | ConvertTo-Json -Compress
", 30_000);

        var result = new List<AppxPackageItem>();
        if (res.ExitCode != 0 || string.IsNullOrWhiteSpace(res.Output))
            return result;

        try
        {
            using var doc = JsonDocument.Parse(res.Output);
            var elements = doc.RootElement.ValueKind == JsonValueKind.Array
                ? doc.RootElement.EnumerateArray().ToList()
                : doc.RootElement.ValueKind == JsonValueKind.Object
                    ? [doc.RootElement]
                    : [];

            foreach (var el in elements)
            {
                var name = el.TryGetProperty("Name", out var n) ? n.GetString() ?? string.Empty : string.Empty;
                var full = el.TryGetProperty("PackageFullName", out var f) ? f.GetString() ?? string.Empty : string.Empty;
                var ver = el.TryGetProperty("Version", out var v) ? v.GetString() ?? string.Empty : string.Empty;

                if (string.IsNullOrWhiteSpace(name)) continue;
                if (ProtectedPatterns.Any(p => name.Contains(p, StringComparison.OrdinalIgnoreCase)))
                    continue;

                var isSafe = KnownSafeBloat.Any(b => name.Contains(b, StringComparison.OrdinalIgnoreCase));
                result.Add(new AppxPackageItem
                {
                    Name = name,
                    PackageFullName = full,
                    Version = ver,
                    SafetyLevel = isSafe ? "Safe" : "Caution",
                    ScannedScope = scope
                });
            }
        }
        catch
        {
            // Ignore malformed JSON output
        }

        return result.OrderBy(a => a.SafetyLevel).ThenBy(a => a.Name).ToList();
    }

    public OperationResult Remove(AppxPackageItem item, AppxRemovalScope scope = AppxRemovalScope.CurrentUserOnly)
    {
        var escapedFull = SystemCommandHelper.EscapePowerShellSingleQuoted(item.PackageFullName);
        var escapedName = SystemCommandHelper.EscapePowerShellSingleQuoted(item.Name);

        string script;
        if (scope == AppxRemovalScope.CurrentUserOnly)
        {
            script = !string.IsNullOrWhiteSpace(escapedFull)
                ? $"Remove-AppxPackage -Package '{escapedFull}' -ErrorAction Stop"
                : $"Get-AppxPackage -Name '*{escapedName}*' -ErrorAction SilentlyContinue | Remove-AppxPackage -ErrorAction Stop";
        }
        else
        {
            var removePkg = !string.IsNullOrWhiteSpace(escapedFull)
                ? $"Remove-AppxPackage -Package '{escapedFull}' -AllUsers -ErrorAction SilentlyContinue"
                : $"Get-AppxPackage -Name '*{escapedName}*' -AllUsers -ErrorAction SilentlyContinue | Remove-AppxPackage -AllUsers -ErrorAction SilentlyContinue";

            script = $@"
{removePkg}
Get-AppxProvisionedPackage -Online -ErrorAction SilentlyContinue | Where-Object {{ $_.DisplayName -eq '{escapedName}' }} | Remove-AppxProvisionedPackage -Online -ErrorAction SilentlyContinue
";
        }

        var res = RunPowerShell(script, 45_000);
        if (res.TimedOut || res.Cancelled || res.ExitCode != 0)
        {
            var err = string.IsNullOrWhiteSpace(res.Error) ? res.Output : res.Error;
            return new OperationResult(
                ExecutionStatus.Failed,
                string.IsNullOrWhiteSpace(err) ? $"Failed removing '{item.Name}'." : err,
                res.ExitCode,
                res.WasLongRunning);
        }

        if (IsPackagePresent(escapedFull, escapedName, scope))
        {
            return new OperationResult(
                ExecutionStatus.Failed,
                $"Package '{item.Name}' is still present after removal ({scope}).",
                -1,
                res.WasLongRunning);
        }

        return new OperationResult(
            ExecutionStatus.Success,
            $"Removed AppX '{item.Name}' ({scope}).",
            0,
            res.WasLongRunning);
    }

    private bool IsPackagePresent(string escapedFull, string escapedName, AppxRemovalScope scope)
    {
        var allUsersFlag = scope == AppxRemovalScope.AllUsersAndProvisioned ? " -AllUsers" : string.Empty;
        var filterExpr = !string.IsNullOrWhiteSpace(escapedFull)
            ? $"Get-AppxPackage{allUsersFlag} -ErrorAction SilentlyContinue | Where-Object {{ $_.PackageFullName -eq '{escapedFull}' }}"
            : $"Get-AppxPackage -Name '*{escapedName}*'{allUsersFlag} -ErrorAction SilentlyContinue";

        var verifyRes = RunPowerShell(
            $"if ({filterExpr}) {{ '1' }} else {{ '0' }}",
            20_000);

        return verifyRes.ExitCode == 0 && verifyRes.Output.Trim() == "1";
    }

    private ProcessExecutionResult RunPowerShell(string script, int timeoutMs)
    {
        var encoded = Convert.ToBase64String(Encoding.Unicode.GetBytes(script));
        return _commandRunner.Run(new ProcessRunRequest(
            "powershell.exe",
            $"-NoProfile -NonInteractive -ExecutionPolicy Bypass -EncodedCommand {encoded}",
            TimeoutMs: timeoutMs));
    }
}
