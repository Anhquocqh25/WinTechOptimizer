using System.Management;
using System.Text.Json;

namespace WinTechOptimizer.Services;

public sealed class DiagnosticsReport
{
    public string LicenseStatus { get; set; } = "Unknown";
    public string BatteryHealth { get; set; } = "N/A (Desktop / No Battery)";
    public string DiskHealthSummary { get; set; } = "Unknown";
    public int MissingDriverCount { get; set; }
    public List<string> ProblemDevices { get; set; } = [];
}

public static class DiagnosticsService
{
    public static DiagnosticsReport RunDiagnostics()
    {
        var report = new DiagnosticsReport();

        // 1. Missing / Problem Drivers
        try
        {
            using var searcher = new ManagementObjectSearcher("SELECT Name, ConfigManagerErrorCode FROM Win32_PnPEntity WHERE ConfigManagerErrorCode != 0");
            foreach (ManagementObject obj in searcher.Get())
            {
                var name = obj["Name"]?.ToString() ?? "Unknown Device";
                var code = obj["ConfigManagerErrorCode"]?.ToString() ?? "?";
                report.ProblemDevices.Add($"{name} (Code {code})");
            }
            report.MissingDriverCount = report.ProblemDevices.Count;
        }
        catch { }

        // 2. Windows Activation Status
        try
        {
            var (_, output, _) = SystemCommandHelper.RunPowerShell(@"
$lic = Get-CimInstance SoftwareLicensingProduct -Filter ""ApplicationID='55c92734-d682-4d71-983e-d6ec3f16059f' AND PartialProductKey IS NOT NULL"" -ErrorAction SilentlyContinue | Select-Object -First 1
if ($lic) {
    switch ($lic.LicenseStatus) {
        1 { 'Licensed (Activated)' }
        2 { 'OOB Grace' }
        5 { 'Notification (Not Activated)' }
        default { ""Status $($lic.LicenseStatus)"" }
    }
} else { 'Not Activated' }
", 15_000);
            if (!string.IsNullOrWhiteSpace(output)) report.LicenseStatus = output.Trim();
        }
        catch { }

        // 3. Physical Disk Health (SMART / Get-PhysicalDisk)
        try
        {
            var (_, json, _) = SystemCommandHelper.RunPowerShell(@"
Get-PhysicalDisk | Select-Object FriendlyName, MediaType, HealthStatus, OperationalStatus | ConvertTo-Json -Compress
", 15_000);
            if (!string.IsNullOrWhiteSpace(json))
            {
                using var doc = JsonDocument.Parse(json);
                var items = doc.RootElement.ValueKind == JsonValueKind.Array
                    ? doc.RootElement.EnumerateArray().ToList()
                    : [doc.RootElement];

                var summaries = items.Select(el =>
                {
                    var name = el.GetProperty("FriendlyName").GetString() ?? "Disk";
                    var health = el.GetProperty("HealthStatus").GetString() ?? "Unknown";
                    var media = el.GetProperty("MediaType").GetString() ?? "";
                    return $"{name} [{media}]: {health}";
                });
                report.DiskHealthSummary = string.Join(" | ", summaries);
            }
        }
        catch { }

        // 4. Battery Health (Laptops)
        try
        {
            var (_, batOut, _) = SystemCommandHelper.RunPowerShell(@"
$bat = Get-CimInstance -Namespace root\wmi -ClassName BatteryStaticData -ErrorAction SilentlyContinue | Select-Object -First 1
$full = Get-CimInstance -Namespace root\wmi -ClassName BatteryFullChargedCapacity -ErrorAction SilentlyContinue | Select-Object -First 1
if ($bat -and $full -and $bat.DesignedCapacity -gt 0) {
    $pct = [math]::Round(($full.FullChargedCapacity / $bat.DesignedCapacity) * 100, 1)
    ""$pct% ($($full.FullChargedCapacity) / $($bat.DesignedCapacity) mWh)""
} else { 'N/A (Desktop / No Battery)' }
", 10_000);
            if (!string.IsNullOrWhiteSpace(batOut)) report.BatteryHealth = batOut.Trim();
        }
        catch { }

        return report;
    }
}
