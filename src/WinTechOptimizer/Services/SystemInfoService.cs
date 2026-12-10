using System.Management;
using Microsoft.Win32;
using WinTechOptimizer.Models;

namespace WinTechOptimizer.Services;

public static class SystemInfoService
{
    public static SystemDashboardInfo Collect()
    {
        var info = new SystemDashboardInfo();
        var env = SystemCommandHelper.Environment;
        var caps = env.GetSystemCapabilities();

        info.SystemDriveLetter = caps.SystemDriveLetter;
        info.IsMultiBoot = caps.Installations.Count > 1;
        info.InstallationsSummary = caps.Installations.Count > 0
            ? string.Join(", ", caps.Installations.Select(i => i.IsCurrentOs
                ? $"{i.DriveLetter}:\\Windows (Active)"
                : $"{i.DriveLetter}:\\Windows"))
            : $"{caps.SystemDriveLetter}:\\Windows (Active)";
        if (caps.OsBuildNumber > 0)
            info.OsBuild = caps.OsBuildNumber.ToString();
        if (caps.GpuNames.Count > 0)
            info.GpuName = string.Join(" | ", caps.GpuNames);

        try
        {
            using var osSearcher = new ManagementObjectSearcher("SELECT Caption, BuildNumber, OSArchitecture, LastBootUpTime FROM Win32_OperatingSystem");
            foreach (ManagementObject obj in osSearcher.Get())
            {
                info.OsName = obj["Caption"]?.ToString()?.Trim() ?? "Windows";
                info.OsBuild = obj["BuildNumber"]?.ToString() ?? info.OsBuild;
                info.Architecture = obj["OSArchitecture"]?.ToString() ?? "x64";
                if (obj["LastBootUpTime"] is string rawBoot)
                {
                    var bootTime = ManagementDateTimeConverter.ToDateTime(rawBoot);
                    var uptime = DateTime.Now - bootTime;
                    info.Uptime = $"{(int)uptime.TotalHours}h {uptime.Minutes}m";
                }
                break;
            }
        }
        catch { }

        try
        {
            using var cpuSearcher = new ManagementObjectSearcher("SELECT Name FROM Win32_Processor");
            foreach (ManagementObject obj in cpuSearcher.Get())
            {
                info.CpuName = obj["Name"]?.ToString()?.Trim() ?? "Unknown";
                break;
            }
        }
        catch { }

        try
        {
            ulong totalBytes = 0;
            using var ramSearcher = new ManagementObjectSearcher("SELECT Capacity FROM Win32_PhysicalMemory");
            foreach (ManagementObject obj in ramSearcher.Get())
            {
                if (ulong.TryParse(obj["Capacity"]?.ToString(), out var cap))
                    totalBytes += cap;
            }
            if (totalBytes > 0)
                info.RamTotal = $"{Math.Round(totalBytes / (1024.0 * 1024 * 1024), 1)} GB";
        }
        catch { }

        try
        {
            if (info.GpuName == "Unknown")
            {
                var gpus = new List<string>();
                using var gpuSearcher = new ManagementObjectSearcher("SELECT Name FROM Win32_VideoController");
                foreach (ManagementObject obj in gpuSearcher.Get())
                {
                    var name = obj["Name"]?.ToString()?.Trim();
                    if (!string.IsNullOrWhiteSpace(name)) gpus.Add(name);
                }
                if (gpus.Count > 0) info.GpuName = string.Join(" | ", gpus);
            }
        }
        catch { }

        try
        {
            using var mbSearcher = new ManagementObjectSearcher("SELECT Manufacturer, Product FROM Win32_BaseBoard");
            foreach (ManagementObject obj in mbSearcher.Get())
            {
                info.Motherboard = $"{obj["Manufacturer"]} {obj["Product"]}".Trim();
                break;
            }
        }
        catch { }

        try
        {
            var space = env.GetDriveSpace(caps.SystemDriveLetter);
            if (space is not null && space.TotalBytes > 0)
            {
                var freeGb = Math.Round(space.AvailableFreeBytes / (1024.0 * 1024 * 1024), 1);
                var totalGb = Math.Round(space.TotalBytes / (1024.0 * 1024 * 1024), 1);
                info.DriveCUsedPercent = Math.Round(((space.TotalBytes - space.AvailableFreeBytes) / (double)space.TotalBytes) * 100.0, 1);
                info.SystemDriveSummary = $"{space.DriveLetter}:\\ Free {freeGb} GB / {totalGb} GB ({info.DriveCUsedPercent}% used)";
            }
        }
        catch { }

        try
        {
            var disks = new List<string>();
            using var diskSearcher = new ManagementObjectSearcher("SELECT Model, Size FROM Win32_DiskDrive");
            foreach (ManagementObject obj in diskSearcher.Get())
            {
                var model = obj["Model"]?.ToString()?.Trim() ?? "Disk";
                if (ulong.TryParse(obj["Size"]?.ToString(), out var size))
                {
                    var gb = Math.Round(size / (1000.0 * 1000 * 1000), 0);
                    disks.Add($"{model} ({gb} GB)");
                }
            }
            if (disks.Count > 0) info.PhysicalDisksSummary = string.Join(", ", disks);
        }
        catch { }

        try
        {
            info.DefenderStatus = DefenderStatusService.GetCurrentStatus().Summary;
        }
        catch
        {
            info.DefenderStatus = "Unknown";
        }

        var wuDisabled = SystemCommandHelper.IsServiceDisabled("wuauserv") ||
                         SystemCommandHelper.GetRegDword(RegistryHive.LocalMachine, @"SOFTWARE\Policies\Microsoft\Windows\WindowsUpdate\AU", "NoAutoUpdate") == 1;
        info.WindowsUpdateStatus = wuDisabled ? "Paused / Disabled" : "Enabled";

        return info;
    }
}
