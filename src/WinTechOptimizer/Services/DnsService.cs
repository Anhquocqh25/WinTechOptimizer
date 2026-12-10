using System.Text;
using System.Text.Json;
using WinTechOptimizer.Models;

namespace WinTechOptimizer.Services;

public sealed class DnsService
{
    private readonly ICommandRunner _commandRunner;
    private readonly IBackupService? _backupService;

    public DnsService()
        : this(null, null)
    {
    }

    public DnsService(ICommandRunner? commandRunner = null, IBackupService? backupService = null)
    {
        _commandRunner = commandRunner ?? SystemCommandHelper.CommandRunner;
        _backupService = backupService ?? SystemCommandHelper.Backup;
    }

    public static IReadOnlyList<NetworkAdapterInfo> GetNetworkAdapters() =>
        new DnsService().GetAdapters();

    public static OperationResult SetDnsForAdapters(
        IReadOnlyList<int> interfaceIndices,
        string primary,
        string secondary,
        string label,
        IBackupService? backupService = null) =>
        new DnsService(backupService: backupService).SetAdaptersDns(interfaceIndices, primary, secondary, label, backupService);

    public static OperationResult RestoreOriginalDns(IBackupService backupService) =>
        new DnsService(backupService: backupService).RestoreDns(backupService);

    public static (bool Success, string Message) SetDnsForActiveAdapters(string primary, string secondary, string label)
    {
        var svc = new DnsService();
        var adapters = svc.GetAdapters();
        var indices = adapters
            .Where(a => string.Equals(a.Status, "Up", StringComparison.OrdinalIgnoreCase) && !a.IsVirtual)
            .Select(a => a.InterfaceIndex)
            .ToList();

        if (indices.Count == 0)
        {
            indices = adapters
                .Where(a => string.Equals(a.Status, "Up", StringComparison.OrdinalIgnoreCase))
                .Select(a => a.InterfaceIndex)
                .ToList();
        }

        if (indices.Count == 0)
            return (false, "No active network adapters found.");

        var res = svc.SetAdaptersDns(indices, primary, secondary, label, SystemCommandHelper.Backup);
        return (res.IsSuccessOrReboot, res.Message);
    }

    public IReadOnlyList<NetworkAdapterInfo> GetAdapters() =>
        GetAdaptersWithMeta().Select(a => a.Adapter).ToList();

    public OperationResult SetAdaptersDns(
        IReadOnlyList<int> interfaceIndices,
        string primary,
        string secondary,
        string label,
        IBackupService? backupService = null)
    {
        if (interfaceIndices is null || interfaceIndices.Count == 0)
            return new OperationResult(ExecutionStatus.Skipped, "No network adapters selected.");

        var indices = interfaceIndices.Distinct().ToList();
        var backup = backupService ?? _backupService ?? SystemCommandHelper.Backup;

        if (backup is not null)
        {
            var currentMap = GetAdaptersWithMeta()
                .ToDictionary(x => x.Adapter.InterfaceIndex, x => x);

            var backups = new List<DnsAdapterBackup>(indices.Count);
            foreach (var idx in indices)
            {
                if (currentMap.TryGetValue(idx, out var info))
                {
                    backups.Add(new DnsAdapterBackup
                    {
                        InterfaceIndex = idx,
                        AdapterName = info.Adapter.Name,
                        WasDhcp = info.WasDhcp,
                        OriginalServers = info.Adapter.CurrentDnsServers
                    });
                }
                else
                {
                    backups.Add(new DnsAdapterBackup
                    {
                        InterfaceIndex = idx,
                        AdapterName = $"Adapter #{idx}",
                        WasDhcp = true,
                        OriginalServers = []
                    });
                }
            }

            var session = backup.CreateSession("Dns");
            backup.RecordDnsBackup(session, backups);
            backup.SaveSession(session);
        }

        var indexList = string.Join(",", indices);
        string script;
        if (string.IsNullOrWhiteSpace(primary))
        {
            script = $@"
$indices = @({indexList})
foreach ($idx in $indices) {{
    Set-DnsClientServerAddress -InterfaceIndex $idx -ResetServerAddresses -ErrorAction Stop
}}
ipconfig /flushdns | Out-Null
";
        }
        else
        {
            var p = SystemCommandHelper.EscapePowerShellSingleQuoted(primary.Trim());
            var s = SystemCommandHelper.EscapePowerShellSingleQuoted((secondary ?? string.Empty).Trim());
            var serverExpr = string.IsNullOrWhiteSpace(s) ? $"('{p}')" : $"('{p}','{s}')";
            script = $@"
$indices = @({indexList})
foreach ($idx in $indices) {{
    Set-DnsClientServerAddress -InterfaceIndex $idx -ServerAddresses {serverExpr} -ErrorAction Stop
}}
ipconfig /flushdns | Out-Null
";
        }

        var res = RunPowerShell(script, 20_000);
        var status = res.ToExecutionStatus();
        if (status is ExecutionStatus.Success or ExecutionStatus.RebootRequired)
        {
            var targetSummary = string.IsNullOrWhiteSpace(primary)
                ? "DHCP"
                : string.IsNullOrWhiteSpace(secondary) ? primary : $"{primary}, {secondary}";
            return new OperationResult(
                status,
                $"DNS set to {label} ({targetSummary}) on {indices.Count} adapter(s).",
                res.ExitCode,
                res.WasLongRunning);
        }

        var errMsg = string.IsNullOrWhiteSpace(res.Error) ? res.Output : res.Error;
        return new OperationResult(
            ExecutionStatus.Failed,
            $"Failed to set DNS: {errMsg}",
            res.ExitCode,
            res.WasLongRunning);
    }

    public OperationResult RestoreDns(IBackupService? backupService = null)
    {
        var backup = backupService ?? _backupService ?? SystemCommandHelper.Backup;
        if (backup is null)
            return new OperationResult(ExecutionStatus.Failed, "Backup service is not available.");

        return backup.RestoreDnsBackup(null);
    }

    private List<(NetworkAdapterInfo Adapter, bool WasDhcp)> GetAdaptersWithMeta()
    {
        const string script = @"
$adapters = @(Get-NetAdapter -ErrorAction SilentlyContinue | ForEach-Object {
    $idx = [int]$_.ifIndex
    $dns = @(Get-DnsClientServerAddress -InterfaceIndex $idx -AddressFamily IPv4 -ErrorAction SilentlyContinue | Select-Object -ExpandProperty ServerAddresses)
    $ifKey = ""HKLM:\SYSTEM\CurrentControlSet\Services\Tcpip\Parameters\Interfaces\$($_.InterfaceGuid)""
    $ns = (Get-ItemProperty -Path $ifKey -Name NameServer -ErrorAction SilentlyContinue).NameServer
    $desc = [string]$_.InterfaceDescription
    $isVirtual = [bool]($_.Virtual -eq $true -or $desc -match 'Virtual|Hyper-V|VMware|VirtualBox|TAP|TUN|WireGuard|OpenVPN|Loopback|Bluetooth|Npcap|ZeroTier|Tailscale|Hamachi|Radmin|VPN')
    [PSCustomObject]@{
        InterfaceIndex = $idx
        Name = [string]$_.Name
        InterfaceDescription = $desc
        Status = [string]$_.Status
        IsVirtual = $isVirtual
        CurrentDnsServers = @($dns | Where-Object { $_ })
        WasDhcp = [string]::IsNullOrWhiteSpace([string]$ns)
    }
})
$adapters | ConvertTo-Json -Compress -Depth 3
";
        var res = RunPowerShell(script, 15_000);
        var list = new List<(NetworkAdapterInfo, bool)>();
        if (res.ExitCode != 0 || string.IsNullOrWhiteSpace(res.Output))
            return list;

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
                if (!TryGetProperty(el, "InterfaceIndex", out var idxProp) || idxProp.ValueKind != JsonValueKind.Number)
                    continue;

                int idx = idxProp.GetInt32();
                string name = GetStringProp(el, "Name") ?? $"Adapter {idx}";
                string desc = GetStringProp(el, "InterfaceDescription") ?? string.Empty;
                string status = GetStringProp(el, "Status") ?? "Unknown";
                bool isVirtual = GetBoolProp(el, "IsVirtual") ?? IsVirtualDescription(desc);
                string[] servers = GetStringArrayProp(el, "CurrentDnsServers");
                bool wasDhcp = GetBoolProp(el, "WasDhcp") ?? (servers.Length == 0);

                list.Add((new NetworkAdapterInfo(idx, name, desc, status, isVirtual, servers), wasDhcp));
            }
        }
        catch
        {
            // Ignore malformed JSON from external command
        }

        return list;
    }

    private ProcessExecutionResult RunPowerShell(string script, int timeoutMs)
    {
        var encoded = Convert.ToBase64String(Encoding.Unicode.GetBytes(script));
        return _commandRunner.Run(new ProcessRunRequest(
            "powershell.exe",
            $"-NoProfile -NonInteractive -ExecutionPolicy Bypass -EncodedCommand {encoded}",
            TimeoutMs: timeoutMs));
    }

    private static bool IsVirtualDescription(string desc)
    {
        if (string.IsNullOrWhiteSpace(desc)) return false;
        string[] markers =
        [
            "Virtual", "Hyper-V", "VMware", "VirtualBox", "TAP", "TUN",
            "WireGuard", "OpenVPN", "Loopback", "Bluetooth", "Npcap",
            "ZeroTier", "Tailscale", "Hamachi", "Radmin", "VPN"
        ];
        return markers.Any(m => desc.Contains(m, StringComparison.OrdinalIgnoreCase));
    }

    private static bool TryGetProperty(JsonElement el, string name, out JsonElement value)
    {
        if (el.TryGetProperty(name, out value)) return true;
        foreach (var prop in el.EnumerateObject())
        {
            if (string.Equals(prop.Name, name, StringComparison.OrdinalIgnoreCase))
            {
                value = prop.Value;
                return true;
            }
        }
        value = default;
        return false;
    }

    private static string? GetStringProp(JsonElement el, string name) =>
        TryGetProperty(el, name, out var prop) && prop.ValueKind == JsonValueKind.String
            ? prop.GetString()
            : null;

    private static bool? GetBoolProp(JsonElement el, string name) =>
        TryGetProperty(el, name, out var prop) && prop.ValueKind is JsonValueKind.True or JsonValueKind.False
            ? prop.GetBoolean()
            : null;

    private static string[] GetStringArrayProp(JsonElement el, string name)
    {
        if (!TryGetProperty(el, name, out var prop)) return [];
        if (prop.ValueKind == JsonValueKind.Array)
        {
            return prop.EnumerateArray()
                .Where(e => e.ValueKind == JsonValueKind.String)
                .Select(e => e.GetString()!)
                .Where(s => !string.IsNullOrWhiteSpace(s))
                .ToArray();
        }
        if (prop.ValueKind == JsonValueKind.String)
        {
            var val = prop.GetString();
            return string.IsNullOrWhiteSpace(val) ? [] : [val];
        }
        return [];
    }
}
