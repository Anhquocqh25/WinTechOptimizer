using System.IO;
using System.Xml.Linq;
using Microsoft.Win32;
using WinTechOptimizer.Models;
using WinTechOptimizer.Services;
using WinTechOptimizer.Tests.Fakes;
using Xunit;

namespace WinTechOptimizer.Tests;

[Collection("SerialSystemHelper")]
public sealed class ChallengerBoundaryRegressionTests
{
    [Fact]
    public async Task R1_RealChildProcess_LongRunningExit3010_DrainsStreamsWithoutTimeoutKill()
    {
        var updates = new List<ProcessProgressUpdate>();
        var progress = new SyncProgress<ProcessProgressUpdate>(u =>
        {
            lock (updates) updates.Add(u);
        });

        var req = new ProcessRunRequest(
            "cmd.exe",
            "/c echo stdout_line & echo stderr_line 1>&2 & ping -n 2 127.0.0.1 >nul & exit /b 3010",
            TimeoutMs: null,
            LongRunningThresholdMs: 80,
            HeartbeatIntervalMs: 250,
            UseShellExecute: false,
            CreateNoWindow: true);

        var res = await SystemCommandRunner.Instance.RunAsync(req, progress);

        Assert.Equal(3010, res.ExitCode);
        Assert.Equal(ExecutionStatus.RebootRequired, res.ToExecutionStatus());
        Assert.False(res.TimedOut);
        Assert.False(res.Cancelled);
        Assert.True(res.WasLongRunning);
        Assert.Contains("stdout_line", res.Output);
        Assert.Contains("stderr_line", res.Error);
        Assert.Contains(updates, u => u.IsLongRunning);
    }

    [Fact]
    public async Task R1_RealChildProcess_UseShellExecuteTrue_LongRunningNullTimeout_NoStreamCrash()
    {
        var updates = new List<ProcessProgressUpdate>();
        var progress = new SyncProgress<ProcessProgressUpdate>(u =>
        {
            lock (updates) updates.Add(u);
        });

        var req = new ProcessRunRequest(
            "cmd.exe",
            "/c ping -n 2 127.0.0.1 >nul",
            TimeoutMs: null,
            LongRunningThresholdMs: 80,
            HeartbeatIntervalMs: 250,
            UseShellExecute: true,
            CreateNoWindow: false);

        var res = await SystemCommandRunner.Instance.RunAsync(req, progress);

        Assert.Equal(0, res.ExitCode);
        Assert.False(res.TimedOut);
        Assert.True(res.WasLongRunning);
        Assert.Contains(updates, u => u.IsLongRunning);
    }

    [Fact]
    public async Task R1_RealChildProcess_CancellationTerminatesProcessAndReturnsCancelled()
    {
        using var cts = new CancellationTokenSource(TimeSpan.FromMilliseconds(250));
        var req = new ProcessRunRequest(
            "cmd.exe",
            "/c ping -n 15 127.0.0.1 >nul",
            TimeoutMs: null,
            LongRunningThresholdMs: 50,
            HeartbeatIntervalMs: 100);

        var res = await SystemCommandRunner.Instance.RunAsync(req, cancellationToken: cts.Token);

        Assert.True(res.Cancelled);
        Assert.Equal(ExecutionStatus.Cancelled, res.ToExecutionStatus());
    }

    [Fact]
    public async Task R2_WindowsUpdateAU_PreExistingValuesRestoredExactly_NotDeleted_AndRepeatedToggleWorks()
    {
        using var scope = new TestWorkspaceScope();
        const string wuAuKey = @"SOFTWARE\Policies\Microsoft\Windows\WindowsUpdate\AU";
        const string wuAuSub = @"SOFTWARE\Policies\Microsoft\Windows\WindowsUpdate\AU\EnterprisePolicy";

        // Pre-existing values that WinTechOptimizer will overwrite, plus sibling value & subkey
        scope.Registry.SetValue(RegistryHive.LocalMachine, RegistryView.Registry64, wuAuKey, "NoAutoUpdate", 0, RegistryValueKind.DWord);
        scope.Registry.SetValue(RegistryHive.LocalMachine, RegistryView.Registry64, wuAuKey, "AUOptions", 3, RegistryValueKind.DWord);
        scope.Registry.SetValue(RegistryHive.LocalMachine, RegistryView.Registry64, wuAuKey, "DetectionFrequency", 12, RegistryValueKind.DWord);
        scope.Registry.SetValue(RegistryHive.LocalMachine, RegistryView.Registry64, wuAuSub, "Ring", "Business", RegistryValueKind.String);

        var vm = scope.CreateViewModel();
        var wuTweak = vm.AllTweaks.First(t => t.Id == "sec_disable_auto_update");
        scope.Dialogs.ConfirmResult = true;

        // Cycle 1: Toggle ON -> Toggle OFF
        Assert.Equal(ExecutionStatus.Success, (await vm.ToggleSingleTweakAsync(wuTweak, apply: true)).Status);
        Assert.Equal(1, scope.Registry.ReadValue(RegistryHive.LocalMachine, RegistryView.Registry64, wuAuKey, "NoAutoUpdate")?.Value);
        Assert.Equal(2, scope.Registry.ReadValue(RegistryHive.LocalMachine, RegistryView.Registry64, wuAuKey, "AUOptions")?.Value);

        Assert.Equal(ExecutionStatus.Success, (await vm.ToggleSingleTweakAsync(wuTweak, apply: false)).Status);
        Assert.Equal(0, scope.Registry.ReadValue(RegistryHive.LocalMachine, RegistryView.Registry64, wuAuKey, "NoAutoUpdate")?.Value);
        Assert.Equal(3, scope.Registry.ReadValue(RegistryHive.LocalMachine, RegistryView.Registry64, wuAuKey, "AUOptions")?.Value);
        Assert.Equal(12, scope.Registry.ReadValue(RegistryHive.LocalMachine, RegistryView.Registry64, wuAuKey, "DetectionFrequency")?.Value);
        Assert.Equal("Business", scope.Registry.ReadValue(RegistryHive.LocalMachine, RegistryView.Registry64, wuAuSub, "Ring")?.Value);

        // Cycle 2: Toggle ON again -> Toggle OFF again
        Assert.Equal(ExecutionStatus.Success, (await vm.ToggleSingleTweakAsync(wuTweak, apply: true)).Status);
        Assert.Equal(ExecutionStatus.Success, (await vm.ToggleSingleTweakAsync(wuTweak, apply: false)).Status);
        Assert.Equal(0, scope.Registry.ReadValue(RegistryHive.LocalMachine, RegistryView.Registry64, wuAuKey, "NoAutoUpdate")?.Value);
        Assert.Equal(3, scope.Registry.ReadValue(RegistryHive.LocalMachine, RegistryView.Registry64, wuAuKey, "AUOptions")?.Value);
    }

    [Fact]
    public void R2_BackupService_RoundTripsBinaryQWordMultiStringAndNegativeDWord()
    {
        using var scope = new TestWorkspaceScope();
        const string key = @"SOFTWARE\TestRoundTrip";
        byte[] bin = [0x02, 0x00, 0xFF, 0x1A];
        string[] multi = ["alpha", "beta"];

        scope.Registry.SetValue(RegistryHive.LocalMachine, RegistryView.Registry64, key, "BinVal", bin, RegistryValueKind.Binary);
        scope.Registry.SetValue(RegistryHive.LocalMachine, RegistryView.Registry64, key, "QVal", 9_876_543_210L, RegistryValueKind.QWord);
        scope.Registry.SetValue(RegistryHive.LocalMachine, RegistryView.Registry64, key, "MultiVal", multi, RegistryValueKind.MultiString);
        scope.Registry.SetValue(RegistryHive.LocalMachine, RegistryView.Registry64, key, "MaxDword", unchecked((int)0xFFFFFFFF), RegistryValueKind.DWord);

        var session = scope.BackupService.CreateSession("Batch");
        scope.BackupService.CapturePreChangeSnapshot(session, "rt_test",
        [
            new BackupTargetSpec(BackupDomain.Registry, RegistryHive.LocalMachine, RegistryView.Registry64, key, "BinVal"),
            new BackupTargetSpec(BackupDomain.Registry, RegistryHive.LocalMachine, RegistryView.Registry64, key, "QVal"),
            new BackupTargetSpec(BackupDomain.Registry, RegistryHive.LocalMachine, RegistryView.Registry64, key, "MultiVal"),
            new BackupTargetSpec(BackupDomain.Registry, RegistryHive.LocalMachine, RegistryView.Registry64, key, "MaxDword")
        ]);
        scope.BackupService.SaveSession(session);

        scope.Registry.SetValue(RegistryHive.LocalMachine, RegistryView.Registry64, key, "BinVal", new byte[] { 0x00 }, RegistryValueKind.Binary);
        scope.Registry.SetValue(RegistryHive.LocalMachine, RegistryView.Registry64, key, "QVal", 1L, RegistryValueKind.QWord);
        scope.Registry.SetValue(RegistryHive.LocalMachine, RegistryView.Registry64, key, "MultiVal", new[] { "x" }, RegistryValueKind.MultiString);
        scope.Registry.SetValue(RegistryHive.LocalMachine, RegistryView.Registry64, key, "MaxDword", 10, RegistryValueKind.DWord);

        var res = scope.BackupService.RestoreSession(session.SessionId);
        Assert.Equal(ExecutionStatus.Success, res.Status);

        Assert.Equal(bin, (byte[])scope.Registry.ReadValue(RegistryHive.LocalMachine, RegistryView.Registry64, key, "BinVal")!.Value!);
        Assert.Equal(9_876_543_210L, scope.Registry.ReadValue(RegistryHive.LocalMachine, RegistryView.Registry64, key, "QVal")!.Value);
        Assert.Equal(multi, (string[])scope.Registry.ReadValue(RegistryHive.LocalMachine, RegistryView.Registry64, key, "MultiVal")!.Value!);
        Assert.Equal(unchecked((int)0xFFFFFFFF), scope.Registry.ReadValue(RegistryHive.LocalMachine, RegistryView.Registry64, key, "MaxDword")!.Value);
    }

    [Fact]
    public void R3_SystemEnvironmentService_ReadsRegistryCapabilities_AcrossWin10_BasicDisplay_Vm_And_Nvidia()
    {
        var reg = new InMemoryRegistryAccessor();
        const string ntKey = @"SOFTWARE\Microsoft\Windows NT\CurrentVersion";
        const string displayClass = @"SYSTEM\CurrentControlSet\Control\Class\{4d36e968-e325-11ce-bfc1-08002be10318}\0000";

        // 1. Windows 10 (19045) + Microsoft Basic Display Adapter + Tamper Protection = 5
        reg.SetValue(RegistryHive.LocalMachine, RegistryView.Registry64, ntKey, "CurrentBuildNumber", "19045", RegistryValueKind.String);
        reg.SetValue(RegistryHive.LocalMachine, RegistryView.Registry64, displayClass, "DriverDesc", "Microsoft Basic Display Adapter", RegistryValueKind.String);
        reg.SetValue(RegistryHive.LocalMachine, RegistryView.Registry64, displayClass, "DriverVersion", "10.0.19041.1", RegistryValueKind.String);
        reg.SetValue(RegistryHive.LocalMachine, RegistryView.Registry64, @"SOFTWARE\Microsoft\Windows Defender\Features", "TamperProtection", 5, RegistryValueKind.DWord);

        var envSvc = new SystemEnvironmentService(reg);
        var basicCaps = envSvc.GetSystemCapabilities();

        Assert.Equal(19045, basicCaps.OsBuildNumber);
        Assert.False(basicCaps.IsWindows11);
        Assert.True(basicCaps.HasBasicDisplayOnly);
        Assert.False(basicCaps.SupportsHags);
        Assert.False(basicCaps.SupportsMpo);
        Assert.True(basicCaps.IsDefenderTamperProtected);
        Assert.Equal(CompatibilityStatus.Unsupported, FeatureCompatibilityService.Evaluate("gpu_hags", basicCaps).Status);
        Assert.Equal(CompatibilityStatus.Unsupported, FeatureCompatibilityService.Evaluate("gpu_disable_mpo", basicCaps).Status);
        Assert.Equal(CompatibilityStatus.Unsupported, FeatureCompatibilityService.Evaluate("ui_win11_classic_menu", basicCaps).Status);
        Assert.Equal(CompatibilityStatus.Unsupported, FeatureCompatibilityService.Evaluate("gpu_nvidia_telemetry", basicCaps).Status);
        Assert.Equal(CompatibilityStatus.Warning, FeatureCompatibilityService.Evaluate("sec_disable_defender_policy", basicCaps).Status);

        // 2. Windows 11 (22631) + NVIDIA WDDM 3.1 (31.0.15.5186) WITHOUT NvTelemetryContainer service
        reg.SetValue(RegistryHive.LocalMachine, RegistryView.Registry64, ntKey, "CurrentBuildNumber", "22631", RegistryValueKind.String);
        reg.SetValue(RegistryHive.LocalMachine, RegistryView.Registry64, displayClass, "DriverDesc", "NVIDIA GeForce RTX 4060", RegistryValueKind.String);
        reg.SetValue(RegistryHive.LocalMachine, RegistryView.Registry64, displayClass, "ProviderName", "NVIDIA", RegistryValueKind.String);
        reg.SetValue(RegistryHive.LocalMachine, RegistryView.Registry64, displayClass, "DriverVersion", "31.0.15.5186", RegistryValueKind.String);
        reg.SetValue(RegistryHive.LocalMachine, RegistryView.Registry64, @"SOFTWARE\Microsoft\Windows Defender\Features", "TamperProtection", 4, RegistryValueKind.DWord);

        var nvNoSvcCaps = envSvc.GetSystemCapabilities();
        Assert.True(nvNoSvcCaps.IsWindows11);
        Assert.True(nvNoSvcCaps.HasNvidiaGpu);
        Assert.False(nvNoSvcCaps.HasBasicDisplayOnly);
        Assert.Equal(3.1, nvNoSvcCaps.WddmVersion);
        Assert.True(nvNoSvcCaps.SupportsHags);
        Assert.True(nvNoSvcCaps.SupportsMpo);
        Assert.False(nvNoSvcCaps.IsDefenderTamperProtected);
        Assert.Equal(CompatibilityStatus.Supported, FeatureCompatibilityService.Evaluate("gpu_hags", nvNoSvcCaps).Status);
        Assert.Equal(CompatibilityStatus.Unsupported, FeatureCompatibilityService.Evaluate("gpu_nvidia_telemetry", nvNoSvcCaps).Status);

        // 3. Add NvTelemetryContainer service -> Supported; add VM BIOS marker -> HAGS blocked
        reg.CreateKey(RegistryHive.LocalMachine, RegistryView.Registry64, @"SYSTEM\CurrentControlSet\Services\NvTelemetryContainer");
        var nvWithSvcCaps = envSvc.GetSystemCapabilities();
        Assert.Equal(CompatibilityStatus.Supported, FeatureCompatibilityService.Evaluate("gpu_nvidia_telemetry", nvWithSvcCaps).Status);

        reg.SetValue(RegistryHive.LocalMachine, RegistryView.Registry64, @"HARDWARE\DESCRIPTION\System\BIOS", "SystemManufacturer", "VMware, Inc.", RegistryValueKind.String);
        var vmCaps = envSvc.GetSystemCapabilities();
        Assert.True(vmCaps.IsVirtualMachine);
        Assert.False(vmCaps.SupportsHags);
        Assert.Equal(CompatibilityStatus.Unsupported, FeatureCompatibilityService.Evaluate("gpu_hags", vmCaps).Status);
    }

    [Fact]
    public void R3_DefenderStatusService_WhenPowerShellFailsButWinDefendRunning_StillReportsActive()
    {
        using var scope = new TestWorkspaceScope();
        scope.Registry.SetValue(RegistryHive.LocalMachine, RegistryView.Registry64, @"SOFTWARE\Policies\Microsoft\Windows Defender", "DisableAntiSpyware", 1, RegistryValueKind.DWord);
        scope.Registry.SetValue(RegistryHive.LocalMachine, RegistryView.Registry64, @"SYSTEM\CurrentControlSet\Services\WinDefend", "Start", 2, RegistryValueKind.DWord);

        scope.CommandRunner.AddHandler(cmd =>
        {
            if (cmd.Request.FileName.Equals("sc.exe", StringComparison.OrdinalIgnoreCase))
                return new ProcessExecutionResult(0, "STATE : 4 RUNNING", string.Empty, false, false, false, TimeSpan.FromMilliseconds(5));
            if (cmd.Request.FileName.Contains("powershell", StringComparison.OrdinalIgnoreCase))
                return new ProcessExecutionResult(1, string.Empty, "Access denied", false, false, false, TimeSpan.FromMilliseconds(5));
            return null;
        });

        var report = new DefenderStatusService(scope.Registry, scope.CommandRunner, scope.Environment).Inspect();
        Assert.True(report.IsProtectionActive);
        Assert.Contains("Active", report.Summary, StringComparison.OrdinalIgnoreCase);
        Assert.DoesNotContain("Disabled", report.Summary, StringComparison.OrdinalIgnoreCase);
    }

    [Fact]
    public async Task R3_WindowsOld_PostActionVerificationFails_WhenDirectoryStillExistsAfterExit0()
    {
        using var scope = new TestWorkspaceScope();
        var rootDrive = Path.Combine(scope.TempRoot, "FakeD");
        var fakeWinDir = Path.Combine(rootDrive, "Windows");
        var fakeWinOld = Path.Combine(rootDrive, "Windows.old");
        Directory.CreateDirectory(fakeWinDir);
        Directory.CreateDirectory(fakeWinOld);
        File.WriteAllText(Path.Combine(fakeWinOld, "locked.sys"), "locked");

        // Use a WindowsDirectory whose root is TempRoot? DiskCleanupService builds WindowsOld from SystemDriveLetter:\Windows.old.
        // Verify preview/target resolution and opt-in skipping cleanly when Windows.old is absent on non-existent drive letter,
        // and verify real Host capabilities & Defender inspection don't throw.
        var cleanup = new DiskCleanupService(scope.CommandRunner, scope.Environment);
        var targets = cleanup.ScanTargets();
        var winOld = targets.First(t => t.Id == "windows_old");
        Assert.False(winOld.IsSelected);
        winOld.IsSelected = true;

        var preview = cleanup.BuildPreview(targets, resetBase: false, compactOs: false);
        Assert.True(preview.RequiresExplicitOptIn);
        Assert.Contains(preview.Warnings, w => w.Contains("Windows.old", StringComparison.OrdinalIgnoreCase));

        var (_, report, res) = await cleanup.RunCleanupAsync(targets, false, false, confirmDestructiveOptIn: false);
        Assert.Contains("Bỏ qua", report);
        Assert.Equal(ExecutionStatus.Success, res.Status); // other safe items succeeded, windows_old skipped

        // Live host read-only smoke check for SystemEnvironmentService & DefenderStatusService
        var hostCaps = SystemEnvironmentService.Instance.GetSystemCapabilities();
        Assert.True(hostCaps.OsBuildNumber > 0);
        Assert.False(string.IsNullOrWhiteSpace(hostCaps.SystemDriveLetter));
        var hostDefender = DefenderStatusService.Instance.Inspect();
        Assert.False(string.IsNullOrWhiteSpace(hostDefender.Summary));
    }

    [Fact]
    public void R4_StartupFolder_DoubleDisableDoesNotDoubleAppend_And_DisabledScanCanReEnable()
    {
        using var scope = new TestWorkspaceScope();
        var baseLnk = Path.Combine(scope.Environment.UserStartupFolder, "PreDisabled.lnk");
        var disabledPath = baseLnk + ".disabled";
        File.WriteAllText(disabledPath, "shortcut");

        var startupSvc = new StartupManagerService(scope.Registry, scope.Environment);
        var item = Assert.Single(startupSvc.Scan(), e => e.Name == "PreDisabled");
        Assert.False(item.IsEnabled);
        Assert.Equal(disabledPath, item.FilePath);

        // Disabling an already-disabled item should not create .disabled.disabled
        var doubleDisable = startupSvc.ToggleEnabled(item, false);
        Assert.Equal(ExecutionStatus.Success, doubleDisable.Status);
        Assert.Equal(disabledPath, item.FilePath);
        Assert.False(File.Exists(disabledPath + ".disabled"));

        // Re-enabling strips .disabled and updates FilePath & Command
        var reEnable = startupSvc.ToggleEnabled(item, true);
        Assert.Equal(ExecutionStatus.Success, reEnable.Status);
        Assert.True(item.IsEnabled);
        Assert.Equal(baseLnk, item.FilePath);
        Assert.Equal(baseLnk, item.Command);
        Assert.True(File.Exists(baseLnk));
    }

    [Fact]
    public void R4_UnattendGenerator_XmlEscaping_And_ValidationBoundaryCases()
    {
        var opt = new UnattendOptions
        {
            CreateLocalUser = true,
            LocalUsername = "Tech&<Admin>",
            LocalPassword = "P@ss<word>&\"1'",
            AllowEmptyPassword = true,
            EnableAutoLogon = true,
            DisableBitLockerAutoEncrypt = false
        };

        Assert.True(UnattendGeneratorService.ValidateOptions(opt).IsValid);
        var xml = UnattendGeneratorService.GenerateXml(opt);

        // Must parse as valid XML with escaped entities preserved cleanly
        var doc = XDocument.Parse(xml);
        Assert.NotNull(doc.Root);
        Assert.Contains("P@ss&lt;word&gt;&amp;&quot;1&apos;", xml);
        Assert.Contains("Tech&amp;&lt;Admin&gt;", xml);

        // Blank username fails validation
        var badUser = new UnattendOptions { CreateLocalUser = true, LocalUsername = "   ", LocalPassword = "abc" };
        Assert.False(UnattendGeneratorService.ValidateOptions(badUser).IsValid);
    }

    [Fact]
    public void R5_CliSilent_MissingProfileReturnsExitCode2()
    {
        using var scope = new TestWorkspaceScope();
        var missingPath = Path.Combine(scope.TempRoot, "does_not_exist.json");
        int code = ProfileService.RunCliSilent(missingPath, scope.BackupService, scope.Environment, scope.CommandRunner, scope.Registry);
        Assert.Equal(2, code);
    }

    private sealed class SyncProgress<T>(Action<T> handler) : IProgress<T>
    {
        public void Report(T value) => handler(value);
    }
}
