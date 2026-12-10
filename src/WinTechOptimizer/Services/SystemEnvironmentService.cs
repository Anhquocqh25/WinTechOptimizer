using System.Diagnostics;
using System.IO;
using System.Management;
using Microsoft.Win32;
using WinTechOptimizer.Models;

namespace WinTechOptimizer.Services;

public sealed class SystemEnvironmentService : ISystemEnvironment
{
    public static SystemEnvironmentService Instance { get; } = new();

    private readonly Func<IRegistryAccessor> _registryFactory;

    private SystemEnvironmentService()
        : this(() => SystemCommandHelper.Registry)
    {
    }

    public SystemEnvironmentService(IRegistryAccessor registry)
        : this(() => registry)
    {
    }

    private SystemEnvironmentService(Func<IRegistryAccessor> registryFactory)
    {
        _registryFactory = registryFactory;
    }

    public string GetWindowsDirectory()
    {
        var winDir = Environment.GetFolderPath(Environment.SpecialFolder.Windows);
        if (!string.IsNullOrWhiteSpace(winDir)) return winDir.TrimEnd('\\');

        var envRoot = Environment.GetEnvironmentVariable("SystemRoot");
        if (!string.IsNullOrWhiteSpace(envRoot)) return envRoot.TrimEnd('\\');

        return @"C:\Windows";
    }

    public string GetSystemDriveLetter()
    {
        var winDir = GetWindowsDirectory();
        var root = Path.GetPathRoot(winDir);
        if (!string.IsNullOrWhiteSpace(root))
        {
            var letter = root.Trim().TrimEnd('\\', ':');
            if (letter.Length > 0)
                return char.ToUpperInvariant(letter[0]).ToString();
        }
        return "C";
    }

    public IReadOnlyList<WindowsInstallationInfo> DetectWindowsInstallations()
    {
        var currentDrive = GetSystemDriveLetter();
        var currentWinDir = GetWindowsDirectory();
        var list = new List<WindowsInstallationInfo>();

        try
        {
            foreach (var drive in DriveInfo.GetDrives())
            {
                if (drive.DriveType != DriveType.Fixed || !drive.IsReady) continue;
                var letter = drive.Name.Trim().TrimEnd('\\', ':');
                if (string.IsNullOrWhiteSpace(letter)) continue;
                letter = char.ToUpperInvariant(letter[0]).ToString();

                var winDir = Path.Combine(drive.RootDirectory.FullName, "Windows");
                var kernelPath = Path.Combine(winDir, "System32", "ntoskrnl.exe");
                bool isCurrent = string.Equals(letter, currentDrive, StringComparison.OrdinalIgnoreCase);

                if (File.Exists(kernelPath) || (isCurrent && Directory.Exists(winDir)))
                {
                    list.Add(new WindowsInstallationInfo(letter, isCurrent ? currentWinDir : winDir, isCurrent));
                }
            }
        }
        catch
        {
            // Fallback below if DriveInfo enumeration fails
        }

        if (!list.Any(i => i.IsCurrentOs))
        {
            list.Insert(0, new WindowsInstallationInfo(currentDrive, currentWinDir, true));
        }

        return list
            .OrderByDescending(i => i.IsCurrentOs)
            .ThenBy(i => i.DriveLetter, StringComparer.OrdinalIgnoreCase)
            .ToList();
    }

    public DriveSpaceSnapshot? GetDriveSpace(string driveLetter)
    {
        if (string.IsNullOrWhiteSpace(driveLetter)) return null;
        var letter = char.ToUpperInvariant(driveLetter.Trim().TrimEnd('\\', ':')[0]).ToString();
        try
        {
            var di = new DriveInfo(letter);
            if (!di.IsReady) return null;
            return new DriveSpaceSnapshot(letter, di.TotalSize, di.AvailableFreeSpace);
        }
        catch
        {
            return null;
        }
    }

    public string GetTempPath() => Path.GetTempPath();

    public string GetLocalAppDataFolder() =>
        Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData);

    public string GetStartupFolder(bool allUsers) =>
        Environment.GetFolderPath(allUsers
            ? Environment.SpecialFolder.CommonStartup
            : Environment.SpecialFolder.Startup);

    public string GetAppBaseDirectory() => AppContext.BaseDirectory;

    public IReadOnlyList<string> GetRunningProcessNames()
    {
        var names = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        try
        {
            foreach (var proc in Process.GetProcesses())
            {
                try
                {
                    if (!string.IsNullOrWhiteSpace(proc.ProcessName))
                        names.Add(proc.ProcessName);
                }
                catch { }
                finally
                {
                    proc.Dispose();
                }
            }
        }
        catch { }
        return names.ToList();
    }

    public SystemCapabilities GetSystemCapabilities()
    {
        var reg = _registryFactory();
        var winDir = GetWindowsDirectory();
        var driveLetter = GetSystemDriveLetter();
        var installations = DetectWindowsInstallations();

        int osBuild = ReadOsBuildNumber(reg);
        bool isWin11 = osBuild >= 22000;

        var serviceNames = reg.GetSubKeyNames(
            RegistryHive.LocalMachine,
            RegistryView.Registry64,
            @"SYSTEM\CurrentControlSet\Services");
        var existingServices = new HashSet<string>(serviceKeysOrEmpty(serviceNames), StringComparer.OrdinalIgnoreCase);

        bool isTamperProtected = ReadTamperProtectionState(reg);

        var (gpuNames, hasNvidia, hasAmd, hasIntel, hasBasicOnly, wddmVersion, isVmFromGpu) = DetectGpuCapabilities(reg);
        bool isVm = isVmFromGpu || DetectVirtualMachineFromBios(reg);

        var hwSchMode = reg.ReadValue(
            RegistryHive.LocalMachine,
            RegistryView.Registry64,
            @"SYSTEM\CurrentControlSet\Control\GraphicsDrivers",
            "HwSchMode");

        bool supportsHags = osBuild >= 19041
                            && !hasBasicOnly
                            && !isVm
                            && ((wddmVersion.HasValue && wddmVersion.Value >= 2.7) || (!wddmVersion.HasValue && hwSchMode is { Exists: true }));
        bool supportsMpo = osBuild >= 19041 && !hasBasicOnly;

        return new SystemCapabilities(
            OsBuildNumber: osBuild,
            IsWindows11: isWin11,
            SystemDriveLetter: driveLetter,
            WindowsDirectory: winDir,
            Installations: installations,
            GpuNames: gpuNames,
            HasNvidiaGpu: hasNvidia,
            HasAmdGpu: hasAmd,
            HasIntelGpu: hasIntel,
            HasBasicDisplayOnly: hasBasicOnly,
            WddmVersion: wddmVersion,
            SupportsHags: supportsHags,
            SupportsMpo: supportsMpo,
            IsVirtualMachine: isVm,
            IsDefenderTamperProtected: isTamperProtected,
            ExistingServices: existingServices);

        static IReadOnlyList<string> serviceKeysOrEmpty(IReadOnlyList<string>? names) => names ?? [];
    }

    private static int ReadOsBuildNumber(IRegistryAccessor reg)
    {
        const string ntKey = @"SOFTWARE\Microsoft\Windows NT\CurrentVersion";
        var buildVal = reg.ReadValue(RegistryHive.LocalMachine, RegistryView.Registry64, ntKey, "CurrentBuildNumber")?.Value?.ToString()
                       ?? reg.ReadValue(RegistryHive.LocalMachine, RegistryView.Registry64, ntKey, "CurrentBuild")?.Value?.ToString();
        if (int.TryParse(buildVal, out int parsed) && parsed > 0)
            return parsed;

        return Environment.OSVersion.Version.Build;
    }

    private static bool ReadTamperProtectionState(IRegistryAccessor reg)
    {
        var tp = reg.ReadValue(
            RegistryHive.LocalMachine,
            RegistryView.Registry64,
            @"SOFTWARE\Microsoft\Windows Defender\Features",
            "TamperProtection");
        if (tp is { Exists: true, Value: not null })
        {
            try
            {
                int val = Convert.ToInt32(tp.Value);
                // Windows Security TamperProtection: 5 = Enabled, 4 = Disabled, 0 = Off/Unset, 1 = On
                return val is 1 or 5;
            }
            catch { }
        }
        return false;
    }

    private static (
        IReadOnlyList<string> GpuNames,
        bool HasNvidia,
        bool HasAmd,
        bool HasIntel,
        bool HasBasicOnly,
        double? WddmVersion,
        bool IsVm) DetectGpuCapabilities(IRegistryAccessor reg)
    {
        const string displayClassKey = @"SYSTEM\CurrentControlSet\Control\Class\{4d36e968-e325-11ce-bfc1-08002be10318}";
        var gpuNames = new List<string>();
        var providers = new List<string>();
        double? bestWddm = null;

        try
        {
            foreach (var sub in reg.GetSubKeyNames(RegistryHive.LocalMachine, RegistryView.Registry64, displayClassKey))
            {
                if (sub.Length != 4 || !sub.All(char.IsDigit)) continue;
                var adapterKey = $@"{displayClassKey}\{sub}";

                var desc = reg.ReadValue(RegistryHive.LocalMachine, RegistryView.Registry64, adapterKey, "DriverDesc")?.Value?.ToString()?.Trim();
                var provider = reg.ReadValue(RegistryHive.LocalMachine, RegistryView.Registry64, adapterKey, "ProviderName")?.Value?.ToString()?.Trim();
                var driverVer = reg.ReadValue(RegistryHive.LocalMachine, RegistryView.Registry64, adapterKey, "DriverVersion")?.Value?.ToString()?.Trim();

                if (!string.IsNullOrWhiteSpace(desc) && !gpuNames.Contains(desc, StringComparer.OrdinalIgnoreCase))
                    gpuNames.Add(desc);
                if (!string.IsNullOrWhiteSpace(provider))
                    providers.Add(provider);

                if (!IsBasicOrVirtualDisplayName(desc))
                {
                    var wddm = ParseWddmFromDriverVersion(driverVer);
                    if (wddm.HasValue && (!bestWddm.HasValue || wddm.Value > bestWddm.Value))
                        bestWddm = wddm.Value;
                }
            }
        }
        catch { }

        if (gpuNames.Count == 0)
        {
            try
            {
                using var searcher = new ManagementObjectSearcher("SELECT Name, AdapterCompatibility, DriverVersion FROM Win32_VideoController");
                foreach (ManagementObject obj in searcher.Get())
                {
                    var name = obj["Name"]?.ToString()?.Trim();
                    var compat = obj["AdapterCompatibility"]?.ToString()?.Trim();
                    var driverVer = obj["DriverVersion"]?.ToString()?.Trim();

                    if (!string.IsNullOrWhiteSpace(name) && !gpuNames.Contains(name, StringComparer.OrdinalIgnoreCase))
                        gpuNames.Add(name);
                    if (!string.IsNullOrWhiteSpace(compat))
                        providers.Add(compat);

                    if (!IsBasicOrVirtualDisplayName(name))
                    {
                        var wddm = ParseWddmFromDriverVersion(driverVer);
                        if (wddm.HasValue && (!bestWddm.HasValue || wddm.Value > bestWddm.Value))
                            bestWddm = wddm.Value;
                    }
                }
            }
            catch { }
        }

        var combined = gpuNames.Concat(providers).ToList();
        bool hasNvidia = combined.Any(s => s.Contains("NVIDIA", StringComparison.OrdinalIgnoreCase));
        bool hasAmd = combined.Any(s =>
            s.Contains("AMD", StringComparison.OrdinalIgnoreCase) ||
            s.Contains("Radeon", StringComparison.OrdinalIgnoreCase) ||
            s.Contains("ATI ", StringComparison.OrdinalIgnoreCase) ||
            s.Contains("Advanced Micro Devices", StringComparison.OrdinalIgnoreCase));
        bool hasIntel = combined.Any(s => s.Contains("Intel", StringComparison.OrdinalIgnoreCase));

        bool hasBasicOnly = gpuNames.Count == 0 || gpuNames.All(IsBasicDisplayAdapterName);
        bool isVm = gpuNames.Any(IsVirtualGpuName);

        return (gpuNames, hasNvidia, hasAmd, hasIntel, hasBasicOnly, bestWddm, isVm);
    }

    private static bool DetectVirtualMachineFromBios(IRegistryAccessor reg)
    {
        const string biosKey = @"HARDWARE\DESCRIPTION\System\BIOS";
        var manufacturer = reg.ReadValue(RegistryHive.LocalMachine, RegistryView.Registry64, biosKey, "SystemManufacturer")?.Value?.ToString() ?? string.Empty;
        var product = reg.ReadValue(RegistryHive.LocalMachine, RegistryView.Registry64, biosKey, "SystemProductName")?.Value?.ToString() ?? string.Empty;
        var sysBiosVer = reg.ReadValue(RegistryHive.LocalMachine, RegistryView.Registry64, biosKey, "BIOSVendor")?.Value?.ToString() ?? string.Empty;

        string[] vmMarkers =
        [
            "VMware", "VirtualBox", "VBOX", "QEMU", "KVM", "Xen", "Parallels",
            "Virtual Machine", "Bochs", "HVM domU", "innotek"
        ];

        return vmMarkers.Any(m =>
            manufacturer.Contains(m, StringComparison.OrdinalIgnoreCase) ||
            product.Contains(m, StringComparison.OrdinalIgnoreCase) ||
            sysBiosVer.Contains(m, StringComparison.OrdinalIgnoreCase));
    }

    private static bool IsBasicDisplayAdapterName(string? name)
    {
        if (string.IsNullOrWhiteSpace(name)) return true;
        return name.Contains("Microsoft Basic Display", StringComparison.OrdinalIgnoreCase) ||
               name.Contains("Microsoft Basic Render", StringComparison.OrdinalIgnoreCase) ||
               name.Contains("Standard VGA", StringComparison.OrdinalIgnoreCase);
    }

    private static bool IsVirtualGpuName(string? name)
    {
        if (string.IsNullOrWhiteSpace(name)) return false;
        return name.Contains("VMware", StringComparison.OrdinalIgnoreCase) ||
               name.Contains("VirtualBox", StringComparison.OrdinalIgnoreCase) ||
               name.Contains("Hyper-V", StringComparison.OrdinalIgnoreCase) ||
               name.Contains("QXL", StringComparison.OrdinalIgnoreCase) ||
               name.Contains("VirtIO", StringComparison.OrdinalIgnoreCase) ||
               name.Contains("Parallels", StringComparison.OrdinalIgnoreCase);
    }

    private static bool IsBasicOrVirtualDisplayName(string? name) =>
        IsBasicDisplayAdapterName(name) || IsVirtualGpuName(name);

    internal static double? ParseWddmFromDriverVersion(string? driverVersion)
    {
        if (string.IsNullOrWhiteSpace(driverVersion)) return null;
        var dotIndex = driverVersion.IndexOf('.');
        var majorSpan = dotIndex > 0 ? driverVersion.AsSpan(0, dotIndex) : driverVersion.AsSpan();
        if (!int.TryParse(majorSpan, out int major)) return null;

        // Windows WDDM driver major version mapping:
        // 20..29 -> WDDM 2.0..2.9; 30 -> 3.0; 31 -> 3.1; 32 -> 3.2
        if (major >= 20 && major <= 49)
            return Math.Round(major / 10.0, 1);
        if (major is >= 6 and <= 10)
        {
            return major switch
            {
                6 or 7 => 1.0,
                8 => 1.1,
                9 => 1.2,
                10 => 1.3,
                _ => null
            };
        }
        return null;
    }
}
