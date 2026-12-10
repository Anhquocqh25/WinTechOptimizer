using System.IO;
using WinTechOptimizer.Models;
using WinTechOptimizer.Services;

namespace WinTechOptimizer.Tests.Fakes;

public sealed class FakeSystemEnvironment : ISystemEnvironment
{
    public string WindowsDirectory { get; set; }
    public string SystemDriveLetter { get; set; } = "C";
    public List<WindowsInstallationInfo> Installations { get; set; }
    public Dictionary<string, DriveSpaceSnapshot> DriveSpaces { get; } = new(StringComparer.OrdinalIgnoreCase);
    public string TempPath { get; set; }
    public string LocalAppDataFolder { get; set; }
    public string UserStartupFolder { get; set; }
    public string AllUsersStartupFolder { get; set; }
    public string AppBaseDirectory { get; set; }
    public List<string> RunningProcessNames { get; set; } = [];
    public SystemCapabilities? CapabilitiesOverride { get; set; }

    public int OsBuildNumber { get; set; } = 22631;
    public List<string> GpuNames { get; set; } = ["NVIDIA GeForce RTX 4070"];
    public bool HasNvidiaGpu { get; set; } = true;
    public bool HasAmdGpu { get; set; }
    public bool HasIntelGpu { get; set; }
    public bool HasBasicDisplayOnly { get; set; }
    public double? WddmVersion { get; set; } = 3.1;
    public bool SupportsHags { get; set; } = true;
    public bool SupportsMpo { get; set; } = true;
    public bool IsVirtualMachine { get; set; }
    public bool IsDefenderTamperProtected { get; set; }
    public HashSet<string> ExistingServices { get; set; } = new(StringComparer.OrdinalIgnoreCase)
    {
        "WinDefend", "DiagTrack", "SysMain", "NvTelemetryContainer"
    };

    public FakeSystemEnvironment(string tempRoot)
    {
        WindowsDirectory = Path.Combine(tempRoot, "Windows");
        TempPath = Path.Combine(tempRoot, "UserTemp");
        LocalAppDataFolder = Path.Combine(tempRoot, "LocalAppData");
        UserStartupFolder = Path.Combine(tempRoot, "UserStartup");
        AllUsersStartupFolder = Path.Combine(tempRoot, "AllUsersStartup");
        AppBaseDirectory = Path.Combine(tempRoot, "AppBase");

        Directory.CreateDirectory(WindowsDirectory);
        Directory.CreateDirectory(TempPath);
        Directory.CreateDirectory(LocalAppDataFolder);
        Directory.CreateDirectory(UserStartupFolder);
        Directory.CreateDirectory(AllUsersStartupFolder);
        Directory.CreateDirectory(AppBaseDirectory);

        Installations = [new WindowsInstallationInfo("C", WindowsDirectory, true)];
        DriveSpaces["C"] = new DriveSpaceSnapshot("C", 500L * 1024 * 1024 * 1024, 250L * 1024 * 1024 * 1024);
    }

    public string GetWindowsDirectory() => WindowsDirectory;
    public string GetSystemDriveLetter() => SystemDriveLetter;
    public IReadOnlyList<WindowsInstallationInfo> DetectWindowsInstallations() => Installations;

    public DriveSpaceSnapshot? GetDriveSpace(string driveLetter) =>
        DriveSpaces.TryGetValue(driveLetter, out var snap) ? snap : null;

    public string GetTempPath() => TempPath;
    public string GetLocalAppDataFolder() => LocalAppDataFolder;
    public string GetStartupFolder(bool allUsers) => allUsers ? AllUsersStartupFolder : UserStartupFolder;
    public string GetAppBaseDirectory() => AppBaseDirectory;
    public IReadOnlyList<string> GetRunningProcessNames() => RunningProcessNames;

    public SystemCapabilities GetSystemCapabilities() =>
        CapabilitiesOverride ?? new SystemCapabilities(
            OsBuildNumber: OsBuildNumber,
            IsWindows11: OsBuildNumber >= 22000,
            SystemDriveLetter: SystemDriveLetter,
            WindowsDirectory: WindowsDirectory,
            Installations: Installations,
            GpuNames: GpuNames,
            HasNvidiaGpu: HasNvidiaGpu,
            HasAmdGpu: HasAmdGpu,
            HasIntelGpu: HasIntelGpu,
            HasBasicDisplayOnly: HasBasicDisplayOnly,
            WddmVersion: WddmVersion,
            SupportsHags: SupportsHags,
            SupportsMpo: SupportsMpo,
            IsVirtualMachine: IsVirtualMachine,
            IsDefenderTamperProtected: IsDefenderTamperProtected,
            ExistingServices: ExistingServices);
}
