namespace WinTechOptimizer.Models;

public sealed class SystemDashboardInfo
{
    public string OsName { get; set; } = "Unknown";
    public string OsBuild { get; set; } = "Unknown";
    public string Architecture { get; set; } = "x64";
    public string CpuName { get; set; } = "Unknown";
    public string RamTotal { get; set; } = "Unknown";
    public string GpuName { get; set; } = "Unknown";
    public string Motherboard { get; set; } = "Unknown";
    public string SystemDriveLetter { get; set; } = "C";
    public string SystemDriveSummary { get; set; } = "Unknown";
    public double DriveCUsedPercent { get; set; }
    public string InstallationsSummary { get; set; } = string.Empty;
    public bool IsMultiBoot { get; set; }
    public string PhysicalDisksSummary { get; set; } = "Unknown";
    public string DefenderStatus { get; set; } = "Unknown";
    public string WindowsUpdateStatus { get; set; } = "Unknown";
    public string Uptime { get; set; } = "Unknown";
}
