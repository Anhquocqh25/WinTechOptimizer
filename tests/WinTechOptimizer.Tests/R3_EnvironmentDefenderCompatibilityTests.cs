using System.IO;
using Microsoft.Win32;
using WinTechOptimizer.Models;
using WinTechOptimizer.Services;
using WinTechOptimizer.Tests.Fakes;
using Xunit;

namespace WinTechOptimizer.Tests;

[Collection("SerialSystemHelper")]
public sealed class R3_EnvironmentDefenderCompatibilityTests
{
    [Fact]
    public void R3_7_DynamicWindowsDrive_D_AndMultiBoot_TargetsDriveDWithoutTouchingC()
    {
        using var scope = new TestWorkspaceScope();
        scope.Environment.SystemDriveLetter = "D";
        scope.Environment.WindowsDirectory = @"D:\Windows";
        scope.Environment.Installations =
        [
            new WindowsInstallationInfo("D", @"D:\Windows", IsCurrentOs: true),
            new WindowsInstallationInfo("C", @"C:\Windows", IsCurrentOs: false)
        ];
        scope.Environment.DriveSpaces["D"] = new DriveSpaceSnapshot("D", 400L * 1024 * 1024 * 1024, 150L * 1024 * 1024 * 1024);

        // 1. Restore point targets D:\ not C:\
        var backupRes = scope.BackupService.CreateManualBackup(includeRestorePoint: true);
        Assert.Equal(ExecutionStatus.Success, backupRes.Status);
        var rpCmd = Assert.Single(scope.CommandRunner.Commands, c =>
            c.DecodedPowerShellScript.Contains("Enable-ComputerRestore", StringComparison.OrdinalIgnoreCase));
        Assert.Contains("Enable-ComputerRestore -Drive 'D:\\'", rpCmd.DecodedPowerShellScript);
        Assert.DoesNotContain("'C:\\'", rpCmd.DecodedPowerShellScript);

        // 2. DiskCleanupService resolves D:\Windows\* and D:\Windows.old and warns about multi-boot C:\
        var cleanup = new DiskCleanupService(scope.CommandRunner, scope.Environment);
        var targets = cleanup.ScanTargets();
        var tempTarget = targets.First(t => t.Id == "temp");
        var wuTarget = targets.First(t => t.Id == "wu_cache");
        var winOldTarget = targets.First(t => t.Id == "windows_old");

        Assert.Contains(@"D:\Windows\Temp", tempTarget.ResolvedPaths);
        Assert.Contains(@"D:\Windows\SoftwareDistribution\Download", wuTarget.ResolvedPaths);
        Assert.Contains(@"D:\Windows\Prefetch", targets.First(t => t.Id == "prefetch").ResolvedPaths);
        Assert.Contains(@"D:\Windows\Minidump", targets.First(t => t.Id == "crash_dumps").ResolvedPaths);
        Assert.Contains(@"D:\$Recycle.Bin", targets.First(t => t.Id == "recycle_bin").ResolvedPaths);
        Assert.Contains(@"D:\Windows.old", winOldTarget.ResolvedPaths);
        Assert.DoesNotContain(targets.SelectMany(t => t.ResolvedPaths), p =>
            p.StartsWith(@"C:\Windows", StringComparison.OrdinalIgnoreCase) ||
            p.StartsWith(@"C:\$Recycle.Bin", StringComparison.OrdinalIgnoreCase));

        winOldTarget.IsSelected = true;
        var preview = cleanup.BuildPreview(targets, resetBase: false, compactOs: false);
        Assert.Equal("D", preview.SystemDriveLetter);
        Assert.Contains(preview.Warnings, w => w.Contains("C:\\") && w.Contains("D:\\"));

        // 3. SystemInfoService reflects D: and Multi-boot
        var dashboard = SystemInfoService.Collect();
        Assert.Equal("D", dashboard.SystemDriveLetter);
        Assert.True(dashboard.IsMultiBoot);
        Assert.Contains(@"D:\Windows (Active)", dashboard.InstallationsSummary);
        Assert.Contains(@"C:\Windows", dashboard.InstallationsSummary);
    }

    [Fact]
    public async Task R3_8_WindowsOldAndResetBase_DefaultUnchecked_PreviewGenerated_AndBlockedWithoutOptIn()
    {
        using var scope = new TestWorkspaceScope();
        var safeWinDir = Path.Combine(scope.TempRoot, "SafeWindows");
        var safeWinTemp = Path.Combine(safeWinDir, "Temp");
        Directory.CreateDirectory(safeWinTemp);
        File.WriteAllBytes(Path.Combine(safeWinTemp, "junk.bin"), new byte[1024 * 512]);
        scope.Environment.WindowsDirectory = safeWinDir;

        var vm = scope.CreateViewModel();
        Assert.False(vm.CleanupResetBase);

        await vm.ScanCleanupAsync();
        var winOld = vm.CleanupTargets.First(t => t.Id == "windows_old");
        Assert.False(winOld.IsSelected);
        Assert.True(winOld.IsDestructive);
        Assert.All(vm.CleanupTargets.Where(t => t.Id != "windows_old"), t => Assert.True(t.IsSelected));

        // Dynamic EstimatedCleanupMb recalculates immediately when CleanupTargetItem.IsSelected toggles
        var tempTarget = vm.CleanupTargets.First(t => t.Id == "temp");
        Assert.True(tempTarget.SizeMb > 0);
        double beforeMb = vm.EstimatedCleanupMb;
        tempTarget.IsSelected = false;
        Assert.Equal(Math.Round(beforeMb - tempTarget.SizeMb, 1), Math.Round(vm.EstimatedCleanupMb, 1));
        tempTarget.IsSelected = true;
        Assert.Equal(Math.Round(beforeMb, 1), Math.Round(vm.EstimatedCleanupMb, 1));

        // BuildCleanupPreview on destructive selections
        winOld.IsSelected = true;
        vm.CleanupResetBase = true;
        var svc = new DiskCleanupService(scope.CommandRunner, scope.Environment);
        var preview = svc.BuildPreview(vm.CleanupTargets, resetBase: true, compactOs: false);

        Assert.True(preview.RequiresExplicitOptIn);
        Assert.Contains(preview.Targets, t => t.Id == "windows_old" && t.IsDestructive);
        Assert.NotEmpty(preview.Warnings);

        // Blocked when ConfirmCleanupScope returns false
        scope.Dialogs.ConfirmCleanupScopeResult = false;
        scope.CommandRunner.ClearCommands();
        await vm.RunDeepCleanupAsync();
        Assert.Single(scope.Dialogs.CleanupPreviews);
        Assert.DoesNotContain(scope.CommandRunner.Commands, c => c.Request.FileName.Contains("dism", StringComparison.OrdinalIgnoreCase));

        // Direct RunCleanupAsync without explicit opt-in skips destructive steps
        var (_, skipReport, _) = await svc.RunCleanupAsync([winOld], runDismResetBase: true, enableCompactOs: true, confirmDestructiveOptIn: false);
        Assert.Contains("Bỏ qua", skipReport);
        Assert.DoesNotContain(scope.CommandRunner.Commands, c => c.Request.FileName.Contains("dism", StringComparison.OrdinalIgnoreCase));
        Assert.DoesNotContain(scope.CommandRunner.Commands, c => c.Request.FileName.Contains("compact", StringComparison.OrdinalIgnoreCase));

        // Runs when explicitly opted in
        scope.Dialogs.ConfirmCleanupScopeResult = true;
        await vm.RunDeepCleanupAsync();
        Assert.Contains(scope.CommandRunner.Commands, c =>
            c.Request.FileName.Contains("dism", StringComparison.OrdinalIgnoreCase) &&
            c.Request.Arguments.Contains("/ResetBase", StringComparison.OrdinalIgnoreCase) &&
            c.Request.TimeoutMs == null);
    }

    [Fact]
    public async Task R3_9_DefenderStatusService_ChecksRuntimeServiceAndTamper_InsteadOfPolicyOnly()
    {
        using var scope = new TestWorkspaceScope();

        // Scenario 1: DisableAntiSpyware = 1, BUT WinDefend is running + RealTimeProtectionEnabled = true + TamperProtected = true
        scope.Registry.SetValue(RegistryHive.LocalMachine, RegistryView.Registry64, @"SOFTWARE\Policies\Microsoft\Windows Defender", "DisableAntiSpyware", 1, RegistryValueKind.DWord);
        scope.Registry.SetValue(RegistryHive.LocalMachine, RegistryView.Registry64, @"SYSTEM\CurrentControlSet\Services\WinDefend", "Start", 2, RegistryValueKind.DWord);

        scope.CommandRunner.AddHandler(cmd =>
        {
            if (cmd.Request.FileName.Equals("sc.exe", StringComparison.OrdinalIgnoreCase) &&
                cmd.Request.Arguments.Contains("WinDefend", StringComparison.OrdinalIgnoreCase))
            {
                return new ProcessExecutionResult(0, "STATE : 4 RUNNING", string.Empty, false, false, false, TimeSpan.FromMilliseconds(5));
            }
            if (cmd.DecodedPowerShellScript.Contains("Get-MpComputerStatus", StringComparison.OrdinalIgnoreCase))
            {
                return new ProcessExecutionResult(0,
                    "{\"Mp\":{\"AMServiceEnabled\":true,\"AntivirusEnabled\":true,\"RealTimeProtectionEnabled\":true,\"IsTamperProtected\":true},\"Pref\":{\"DisableRealtimeMonitoring\":false},\"AvProducts\":[]}",
                    string.Empty, false, false, false, TimeSpan.FromMilliseconds(5));
            }
            return null;
        });

        var defenderSvc = new DefenderStatusService(scope.Registry, scope.CommandRunner, scope.Environment);
        var activeReport = defenderSvc.Inspect();
        Assert.True(activeReport.IsProtectionActive);
        Assert.True(activeReport.IsTamperProtected);
        Assert.DoesNotContain("Disabled", activeReport.Summary, StringComparison.OrdinalIgnoreCase);
        Assert.Contains("Active", activeReport.Summary, StringComparison.OrdinalIgnoreCase);

        // sec_disable_defender_policy must NOT falsely report Success or IsApplied == true when runtime/Tamper keeps Defender active
        var vm = scope.CreateViewModel();
        var defenderTweak = vm.AllTweaks.First(t => t.Id == "sec_disable_defender_policy");
        scope.Dialogs.ConfirmResult = true;
        var applyRes = await vm.ToggleSingleTweakAsync(defenderTweak, apply: true);
        Assert.Equal(ExecutionStatus.Failed, applyRes.Status);
        Assert.False(defenderTweak.IsApplied);
        Assert.Equal(ExecutionStatus.Failed, defenderTweak.LastStatus);

        // Scenario 2: Policy set + WinDefend stopped/disabled + RealTimeProtectionEnabled = false -> Disabled (Policy)
        using var scope2 = new TestWorkspaceScope();
        scope2.Registry.SetValue(RegistryHive.LocalMachine, RegistryView.Registry64, @"SOFTWARE\Policies\Microsoft\Windows Defender", "DisableAntiSpyware", 1, RegistryValueKind.DWord);
        scope2.Registry.SetValue(RegistryHive.LocalMachine, RegistryView.Registry64, @"SYSTEM\CurrentControlSet\Services\WinDefend", "Start", 4, RegistryValueKind.DWord);
        scope2.CommandRunner.AddHandler(cmd =>
        {
            if (cmd.Request.FileName.Equals("sc.exe", StringComparison.OrdinalIgnoreCase))
                return new ProcessExecutionResult(0, "STATE : 1 STOPPED", string.Empty, false, false, false, TimeSpan.FromMilliseconds(5));
            if (cmd.DecodedPowerShellScript.Contains("Get-MpComputerStatus", StringComparison.OrdinalIgnoreCase))
                return new ProcessExecutionResult(0,
                    "{\"Mp\":{\"AMServiceEnabled\":false,\"AntivirusEnabled\":false,\"RealTimeProtectionEnabled\":false,\"IsTamperProtected\":false},\"Pref\":{\"DisableRealtimeMonitoring\":true},\"AvProducts\":[]}",
                    string.Empty, false, false, false, TimeSpan.FromMilliseconds(5));
            return null;
        });

        var disabledReport = new DefenderStatusService(scope2.Registry, scope2.CommandRunner, scope2.Environment).Inspect();
        Assert.False(disabledReport.IsProtectionActive);
        Assert.Equal("Disabled (Policy)", disabledReport.Summary);
    }

    [Fact]
    public async Task R3_10_FeatureCompatibility_BlocksAndWarnsOnPrerequisites_ManualVsBatch()
    {
        using var scope = new TestWorkspaceScope();

        var win10BasicCaps = new SystemCapabilities(
            OsBuildNumber: 18363,
            IsWindows11: false,
            SystemDriveLetter: "C",
            WindowsDirectory: @"C:\Windows",
            Installations: [new WindowsInstallationInfo("C", @"C:\Windows", true)],
            GpuNames: ["Microsoft Basic Display Adapter"],
            HasNvidiaGpu: false,
            HasAmdGpu: false,
            HasIntelGpu: false,
            HasBasicDisplayOnly: true,
            WddmVersion: 2.0,
            SupportsHags: false,
            SupportsMpo: false,
            IsVirtualMachine: false,
            IsDefenderTamperProtected: true,
            ExistingServices: new HashSet<string>(StringComparer.OrdinalIgnoreCase));

        Assert.Equal(CompatibilityStatus.Unsupported, FeatureCompatibilityService.Evaluate("gpu_hags", win10BasicCaps).Status);
        Assert.Equal(CompatibilityStatus.Unsupported, FeatureCompatibilityService.Evaluate("gpu_disable_mpo", win10BasicCaps).Status);
        Assert.Equal(CompatibilityStatus.Unsupported, FeatureCompatibilityService.Evaluate("ui_win11_classic_menu", win10BasicCaps).Status);
        Assert.Equal(CompatibilityStatus.Unsupported, FeatureCompatibilityService.Evaluate("gpu_nvidia_telemetry", win10BasicCaps).Status);
        Assert.Equal(CompatibilityStatus.Warning, FeatureCompatibilityService.Evaluate("sec_disable_defender_policy", win10BasicCaps).Status);

        var vmCaps = win10BasicCaps with
        {
            OsBuildNumber = 22631,
            IsWindows11 = true,
            HasBasicDisplayOnly = false,
            HasNvidiaGpu = true,
            GpuNames = ["VMware SVGA 3D"],
            WddmVersion = 2.6,
            IsVirtualMachine = true
        };
        Assert.Equal(CompatibilityStatus.Unsupported, FeatureCompatibilityService.Evaluate("gpu_hags", vmCaps).Status);
        Assert.Equal(CompatibilityStatus.Unsupported, FeatureCompatibilityService.Evaluate("gpu_nvidia_telemetry", vmCaps).Status); // no NvTelemetryContainer service
        Assert.Equal(CompatibilityStatus.Warning, FeatureCompatibilityService.Evaluate("bloat_cortana", vmCaps).Status);

        var fullSupportedCaps = vmCaps with
        {
            IsVirtualMachine = false,
            WddmVersion = 3.1,
            SupportsHags = true,
            SupportsMpo = true,
            ExistingServices = new HashSet<string>(["NvTelemetryContainer"], StringComparer.OrdinalIgnoreCase)
        };
        Assert.Equal(CompatibilityStatus.Supported, FeatureCompatibilityService.Evaluate("gpu_hags", fullSupportedCaps).Status);
        Assert.Equal(CompatibilityStatus.Supported, FeatureCompatibilityService.Evaluate("gpu_disable_mpo", fullSupportedCaps).Status);
        Assert.Equal(CompatibilityStatus.Supported, FeatureCompatibilityService.Evaluate("ui_win11_classic_menu", fullSupportedCaps).Status);
        Assert.Equal(CompatibilityStatus.Supported, FeatureCompatibilityService.Evaluate("gpu_nvidia_telemetry", fullSupportedCaps).Status);

        // Manual toggle blocks Unsupported and leaves registry untouched; Batch marks Skipped
        scope.Environment.CapabilitiesOverride = win10BasicCaps;
        var vm = scope.CreateViewModel();
        var classicMenu = vm.AllTweaks.First(t => t.Id == "ui_win11_classic_menu");

        var manualRes = await vm.ToggleSingleTweakAsync(classicMenu, apply: true);
        Assert.Equal(ExecutionStatus.Skipped, manualRes.Status);
        Assert.NotEmpty(scope.Dialogs.InfoCalls);
        Assert.False(scope.Registry.KeyExists(RegistryHive.CurrentUser, RegistryView.Registry64, @"Software\Classes\CLSID\{86ca1aa0-34aa-4e8b-a509-50c905bae2a2}\InprocServer32"));

        vm.SelectPreset(null);
        classicMenu.IsSelected = true;
        var batchRes = await vm.ApplySelectedTweaksAsync();
        Assert.Equal(ExecutionStatus.Skipped, batchRes);
        Assert.Equal(ExecutionStatus.Skipped, classicMenu.LastStatus);
        Assert.False(scope.Registry.KeyExists(RegistryHive.CurrentUser, RegistryView.Registry64, @"Software\Classes\CLSID\{86ca1aa0-34aa-4e8b-a509-50c905bae2a2}\InprocServer32"));
    }
}
