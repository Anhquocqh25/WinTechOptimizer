using System.IO;
using Microsoft.Win32;
using WinTechOptimizer.Models;
using WinTechOptimizer.Services;
using WinTechOptimizer.Tests.Fakes;
using WinTechOptimizer.ViewModels;
using Xunit;

namespace WinTechOptimizer.Tests;

[Collection("SerialSystemHelper")]
public sealed class R1_SafetyAndExecutionTests
{
    [Fact]
    public async Task R1_1_AutoSetup_WhenDialogCancelledWithNull_HaltsImmediatelyWithZeroMutations()
    {
        using var scope = new TestWorkspaceScope();
        var junkFile = Path.Combine(scope.Environment.TempPath, "keep_me.tmp");
        File.WriteAllText(junkFile, "do not delete");

        scope.Dialogs.AutoSetupResult = null;
        var vm = scope.CreateViewModel();
        vm.NetworkAdapters.Add(new SelectableNetworkAdapter(
            new NetworkAdapterInfo(1, "Ethernet", "Intel NIC", "Up", false, []), true));

        await vm.RunAutoSetupAsync(PresetProfile.OfficeSafe);

        Assert.Single(scope.Dialogs.AutoSetupContexts);
        Assert.Empty(scope.CommandRunner.Commands);
        Assert.False(Directory.Exists(scope.BackupsRoot));
        Assert.True(File.Exists(junkFile));
        Assert.Empty(scope.Dialogs.InfoCalls);
        Assert.Contains("hủy", vm.StatusText, StringComparison.OrdinalIgnoreCase);
    }

    [Fact]
    public async Task R1_1_AutoSetup_WhenDialogConfirmedIsFalse_HaltsImmediatelyWithZeroMutations()
    {
        using var scope = new TestWorkspaceScope();
        var junkFile = Path.Combine(scope.Environment.TempPath, "keep_me_2.tmp");
        File.WriteAllText(junkFile, "do not delete");

        scope.Dialogs.AutoSetupResult = new AutoSetupConfigResult(
            Confirmed: false,
            ApplyDns: true,
            DnsPresetTag: "CF",
            SelectedAdapterIndices: [1],
            AppxScope: AppxRemovalScope.AllUsersAndProvisioned,
            RunCleanup: true,
            IncludeWindowsOld: true,
            IncludeResetBase: true);

        var vm = scope.CreateViewModel();
        vm.NetworkAdapters.Add(new SelectableNetworkAdapter(
            new NetworkAdapterInfo(1, "Ethernet", "Intel NIC", "Up", false, []), true));

        await vm.RunAutoSetupAsync(PresetProfile.GamingPerformance);

        Assert.Empty(scope.CommandRunner.Commands);
        Assert.False(Directory.Exists(scope.BackupsRoot));
        Assert.True(File.Exists(junkFile));
        Assert.Empty(scope.Dialogs.InfoCalls);
        Assert.Contains("hủy", vm.StatusText, StringComparison.OrdinalIgnoreCase);
    }

    [Fact]
    public async Task R1_1_AutoSetup_WhenHighImpactConfirmDeclinedInsideApply_HaltsBeforeTweaksDnsAndCleanup()
    {
        using var scope = new TestWorkspaceScope();
        var junkFile = Path.Combine(scope.Environment.TempPath, "keep_me_3.tmp");
        File.WriteAllText(junkFile, "do not delete");

        scope.Dialogs.AutoSetupResult = new AutoSetupConfigResult(
            Confirmed: true,
            ApplyDns: true,
            DnsPresetTag: "CF",
            SelectedAdapterIndices: [1],
            AppxScope: AppxRemovalScope.CurrentUserOnly,
            RunCleanup: true,
            IncludeWindowsOld: false,
            IncludeResetBase: false);
        scope.Dialogs.ConfirmResult = false;

        var vm = scope.CreateViewModel();
        vm.NetworkAdapters.Add(new SelectableNetworkAdapter(
            new NetworkAdapterInfo(1, "Ethernet", "Intel NIC", "Up", false, []), true));

        await vm.RunAutoSetupAsync(PresetProfile.MaximumLite);

        Assert.NotEmpty(scope.Dialogs.ConfirmCalls);
        Assert.Empty(scope.CommandRunner.Commands);
        Assert.False(Directory.Exists(scope.BackupsRoot));
        Assert.True(File.Exists(junkFile));
        Assert.Empty(scope.Dialogs.InfoCalls);
        Assert.Contains("hủy", vm.StatusText, StringComparison.OrdinalIgnoreCase);
    }

    [Theory]
    [InlineData(0, false, false, ExecutionStatus.Success)]
    [InlineData(3010, false, false, ExecutionStatus.RebootRequired)]
    [InlineData(1641, false, false, ExecutionStatus.RebootRequired)]
    [InlineData(1, false, false, ExecutionStatus.Failed)]
    [InlineData(5, false, false, ExecutionStatus.Failed)]
    [InlineData(0, true, false, ExecutionStatus.Failed)]
    [InlineData(0, false, true, ExecutionStatus.Cancelled)]
    public void R1_2_ProcessExecutionResult_ToExecutionStatus_MapsAllCodesAccurately(
        int exitCode, bool timedOut, bool cancelled, ExecutionStatus expected)
    {
        var result = new ProcessExecutionResult(
            exitCode, string.Empty, string.Empty, timedOut, cancelled, false, TimeSpan.FromMilliseconds(10));

        Assert.Equal(expected, result.ToExecutionStatus());
    }

    [Fact]
    public async Task R1_2_TweakPostActionVerificationFailure_ReportsFailedNeverFalseSuccess()
    {
        using var scope = new TestWorkspaceScope();
        var vm = scope.CreateViewModel();

        // Simulate a tweak whose action runs without throwing, but CheckIsApplied() stays false
        var failingVerifyTweak = new TweakItem
        {
            Id = "test_verify_fail",
            Category = TweakCategory.PerformanceAndNetwork,
            Risk = TweakRisk.Safe,
            TitleVi = "Test Verify Fail",
            TitleEn = "Test Verify Fail",
            DescriptionVi = "Test",
            DescriptionEn = "Test",
            CheckIsApplied = () => false,
            ApplyAction = () => { }
        };

        var toggleRes = await vm.ToggleSingleTweakAsync(failingVerifyTweak, apply: true);
        Assert.Equal(ExecutionStatus.Failed, toggleRes.Status);
        Assert.Equal(ExecutionStatus.Failed, failingVerifyTweak.LastStatus);

        // Also test real catalog tweak (perf_ntfs_last_access) when fsutil fails with exit 1
        scope.CommandRunner.AddHandler(cmd =>
        {
            if (cmd.Request.FileName.Contains("fsutil", StringComparison.OrdinalIgnoreCase) &&
                cmd.Request.Arguments.Contains("set", StringComparison.OrdinalIgnoreCase))
            {
                return new ProcessExecutionResult(1, string.Empty, "Access denied", false, false, false, TimeSpan.FromMilliseconds(5));
            }
            return null;
        });

        vm.AllTweaks.Clear();
        var ntfsTweak = TweakCatalogService.BuildCatalog().First(t => t.Id == "perf_ntfs_last_access");
        ntfsTweak.IsSelected = true;
        vm.AllTweaks.Add(ntfsTweak);

        var batchStatus = await vm.ApplySelectedTweaksAsync();
        Assert.Equal(ExecutionStatus.Failed, batchStatus);
        Assert.Equal(ExecutionStatus.Failed, ntfsTweak.LastStatus);
    }

    [Fact]
    public async Task R1_2_DiskCleanup_ExitCodes3010_Failure_And_Skipped_ReportAccurately()
    {
        using var scope = new TestWorkspaceScope();
        var svc = new DiskCleanupService(scope.CommandRunner, scope.Environment);

        // 3010 on DISM ResetBase -> RebootRequired
        scope.CommandRunner.AddHandler(cmd =>
        {
            if (cmd.Request.FileName.Contains("dism", StringComparison.OrdinalIgnoreCase))
                return new ProcessExecutionResult(3010, "Reboot needed", string.Empty, false, false, false, TimeSpan.FromMilliseconds(10));
            if (cmd.Request.FileName.Contains("compact", StringComparison.OrdinalIgnoreCase))
                return new ProcessExecutionResult(5, string.Empty, "Compact error", false, false, false, TimeSpan.FromMilliseconds(10));
            return null;
        });

        var (_, rebootReport, rebootRes) = await svc.RunCleanupAsync(
            [], runDismResetBase: true, enableCompactOs: false, confirmDestructiveOptIn: true);
        Assert.Equal(ExecutionStatus.RebootRequired, rebootRes.Status);
        Assert.Contains("3010", rebootReport);

        var (_, failReport, failRes) = await svc.RunCleanupAsync(
            [], runDismResetBase: false, enableCompactOs: true, confirmDestructiveOptIn: true);
        Assert.Equal(ExecutionStatus.Failed, failRes.Status);
        Assert.Contains("✗", failReport);

        var (_, skipReport, skipRes) = await svc.RunCleanupAsync(
            [], runDismResetBase: true, enableCompactOs: false, confirmDestructiveOptIn: false);
        Assert.Equal(ExecutionStatus.Skipped, skipRes.Status);
        Assert.Contains("Bỏ qua", skipReport);
    }

    [Fact]
    public async Task R1_2_InstallerServicesTasksBackupAndCli_ReportExactStatuses()
    {
        using var scope = new TestWorkspaceScope();
        var installer = new InstallerService(scope.CommandRunner, scope.Environment);

        var msiPath = Path.Combine(scope.TempRoot, "tool.msi");
        var exePath = Path.Combine(scope.TempRoot, "app.exe");
        File.WriteAllText(msiPath, "dummy");
        File.WriteAllText(exePath, "dummy");

        scope.CommandRunner.AddHandler(cmd =>
        {
            if (cmd.Request.FileName.Contains("msiexec", StringComparison.OrdinalIgnoreCase))
                return new ProcessExecutionResult(3010, string.Empty, string.Empty, false, false, false, TimeSpan.FromMilliseconds(5));
            if (cmd.Request.FileName.Contains("winget", StringComparison.OrdinalIgnoreCase))
                return new ProcessExecutionResult(1641, string.Empty, string.Empty, false, false, false, TimeSpan.FromMilliseconds(5));
            if (cmd.Request.FileName.Contains("pnputil", StringComparison.OrdinalIgnoreCase))
                return new ProcessExecutionResult(2, string.Empty, "Driver error", false, false, false, TimeSpan.FromMilliseconds(5));
            return null;
        });

        var msiItem = new AppInstallItem { Id = "m1", Name = "MSI Tool", Category = "Test", SourceType = InstallSourceType.LocalFile, LocalPath = msiPath };
        var msiRes = await installer.InstallItemInternalAsync(msiItem);
        Assert.Equal(ExecutionStatus.RebootRequired, msiRes.Status);
        Assert.Equal("Reboot Required", msiItem.Status);

        var wingetItem = new AppInstallItem { Id = "w1", Name = "Winget Tool", Category = "Test", SourceType = InstallSourceType.Winget, WingetId = "Test.App" };
        var wingetRes = await installer.InstallItemInternalAsync(wingetItem);
        Assert.Equal(ExecutionStatus.RebootRequired, wingetRes.Status);
        Assert.Equal("Reboot Required", wingetItem.Status);

        var infItem = new AppInstallItem { Id = "d1", Name = "INF Driver", Category = "Test", SourceType = InstallSourceType.LocalDriverInf, LocalPath = scope.TempRoot };
        var infRes = await installer.InstallItemInternalAsync(infItem);
        Assert.Equal(ExecutionStatus.Failed, infRes.Status);
        Assert.Equal("Failed", infItem.Status);

        var unknownExe = new AppInstallItem { Id = "u1", Name = "Unknown EXE", Category = "Test", SourceType = InstallSourceType.LocalFile, LocalPath = exePath, HasKnownSilentArgs = false };
        var skipRes = await installer.InstallItemInternalAsync(unknownExe, unattendedCliMode: true);
        Assert.Equal(ExecutionStatus.Skipped, skipRes.Status);
        Assert.Equal("Skipped", unknownExe.Status);

        // ServicesManagerService: post-action verification failure when sc qc stays AUTO_START after sc config disabled
        var svcRunner = new FakeCommandRunner();
        svcRunner.AddHandler(cmd =>
        {
            if (cmd.Request.Arguments.StartsWith("qc ", StringComparison.OrdinalIgnoreCase))
                return new ProcessExecutionResult(0, "START_TYPE : 2 AUTO_START", string.Empty, false, false, false, TimeSpan.FromMilliseconds(5));
            if (cmd.Request.Arguments.StartsWith("query ", StringComparison.OrdinalIgnoreCase))
                return new ProcessExecutionResult(0, "STATE : 1 STOPPED", string.Empty, false, false, false, TimeSpan.FromMilliseconds(5));
            return null;
        });
        var svcMgr = new ServicesManagerService(scope.Registry, svcRunner, scope.BackupService);
        var svcItem = new WindowsServiceItem { Name = "TestSvc", DisplayName = "Test Svc", StartType = "Automatic", Status = "Stopped" };
        var svcFailRes = svcMgr.SetStartType(svcItem, "Disabled");
        Assert.Equal(ExecutionStatus.Failed, svcFailRes.Status);

        // ServicesManagerService: 3010 with verified DISABLED -> RebootRequired
        var svcRebootRunner = new FakeCommandRunner();
        svcRebootRunner.AddHandler(cmd =>
        {
            if (cmd.Request.Arguments.StartsWith("config ", StringComparison.OrdinalIgnoreCase))
                return new ProcessExecutionResult(3010, string.Empty, string.Empty, false, false, false, TimeSpan.FromMilliseconds(5));
            if (cmd.Request.Arguments.StartsWith("qc ", StringComparison.OrdinalIgnoreCase))
                return new ProcessExecutionResult(0, "START_TYPE : 4 DISABLED", string.Empty, false, false, false, TimeSpan.FromMilliseconds(5));
            if (cmd.Request.Arguments.StartsWith("query ", StringComparison.OrdinalIgnoreCase))
                return new ProcessExecutionResult(0, "STATE : 1 STOPPED", string.Empty, false, false, false, TimeSpan.FromMilliseconds(5));
            return null;
        });
        var svcRebootMgr = new ServicesManagerService(scope.Registry, svcRebootRunner, scope.BackupService);
        var svcRebootRes = svcRebootMgr.SetStartType(svcItem, "Disabled");
        Assert.Equal(ExecutionStatus.RebootRequired, svcRebootRes.Status);

        // ScheduledTasksService: verification mismatch -> Failed
        var taskRunner = new FakeCommandRunner();
        taskRunner.AddHandler(cmd =>
        {
            if (cmd.Request.Arguments.Contains("/Query", StringComparison.OrdinalIgnoreCase))
                return new ProcessExecutionResult(0, "Status: Ready", string.Empty, false, false, false, TimeSpan.FromMilliseconds(5));
            return null;
        });
        var taskMgr = new ScheduledTasksService(taskRunner, scope.BackupService);
        var taskItem = new ScheduledTaskItem { TaskName = "TestTask", TaskPath = "\\", State = "Ready" };
        var taskFailRes = taskMgr.SetEnabled(taskItem, false);
        Assert.Equal(ExecutionStatus.Failed, taskFailRes.Status);

        // BackupService: reg export error -> Failed
        var regFailRunner = new FakeCommandRunner();
        regFailRunner.AddHandler(cmd =>
        {
            if (cmd.Request.FileName.Contains("reg.exe", StringComparison.OrdinalIgnoreCase))
                return new ProcessExecutionResult(1, string.Empty, "Access denied", false, false, false, TimeSpan.FromMilliseconds(5));
            return null;
        });
        var failingBackup = new BackupService(scope.Registry, regFailRunner, scope.Environment, scope.BackupsRoot);
        var backupFailRes = failingBackup.CreateManualBackup(includeRestorePoint: false);
        Assert.Equal(ExecutionStatus.Failed, backupFailRes.Status);

        // ProfileService.RunCliSilent: skips unsupported + returns 1 on failure
        scope.Environment.OsBuildNumber = 19045; // Win10 -> ui_win11_classic_menu unsupported
        var cliRunner = new FakeCommandRunner();
        cliRunner.AddHandler(cmd =>
        {
            if (cmd.Request.FileName.Contains("fsutil", StringComparison.OrdinalIgnoreCase) &&
                cmd.Request.Arguments.Contains("set", StringComparison.OrdinalIgnoreCase))
                return new ProcessExecutionResult(1, string.Empty, "fsutil error", false, false, false, TimeSpan.FromMilliseconds(5));
            return null;
        });

        var profilePath = Path.Combine(scope.TempRoot, "cli_profile.json");
        var tweaks = new List<TweakItem>
        {
            new() { Id = "ui_win11_classic_menu", Category = TweakCategory.ExplorerAndUI, Risk = TweakRisk.Safe, TitleVi = "A", TitleEn = "A", DescriptionVi = "A", DescriptionEn = "A", IsSelected = true },
            new() { Id = "perf_ntfs_last_access", Category = TweakCategory.PerformanceAndNetwork, Risk = TweakRisk.Safe, TitleVi = "B", TitleEn = "B", DescriptionVi = "B", DescriptionEn = "B", IsSelected = true }
        };
        ProfileService.ExportProfile(profilePath, "CliTest", tweaks, []);
        var cliLogs = new List<string>();
        int cliCode = ProfileService.RunCliSilent(profilePath, scope.BackupService, scope.Environment, cliRunner, scope.Registry, cliLogs.Add);

        Assert.Equal(1, cliCode);
        Assert.Contains(cliLogs, l => l.Contains("[SKIPPED] ui_win11_classic_menu"));
        Assert.Contains(cliLogs, l => l.Contains("[FAILED] perf_ntfs_last_access"));
    }

    [Fact]
    public async Task R1_3_SystemCommandRunner_LongRunningWithNullTimeout_NotKilledAndEmitsLongRunningProgress()
    {
        using var scope = new TestWorkspaceScope();
        var updates = new List<ProcessProgressUpdate>();
        var progress = new SynchronousProgress<ProcessProgressUpdate>(u =>
        {
            lock (updates) updates.Add(u);
        });

        // ping -n 2 127.0.0.1 takes ~1000ms on Windows, safely crossing LongRunningThresholdMs=80 and HeartbeatIntervalMs=250
        var req = new ProcessRunRequest(
            "cmd.exe",
            "/c ping -n 2 127.0.0.1 >nul",
            TimeoutMs: null,
            LongRunningThresholdMs: 80,
            HeartbeatIntervalMs: 250,
            UseShellExecute: false,
            CreateNoWindow: true);

        var res = await SystemCommandRunner.Instance.RunAsync(req, progress);

        Assert.Equal(0, res.ExitCode);
        Assert.False(res.TimedOut);
        Assert.False(res.Cancelled);
        Assert.True(res.WasLongRunning);
        Assert.Contains(updates, u => u.IsLongRunning &&
            (u.Message.Contains("Đang chạy lâu", StringComparison.OrdinalIgnoreCase) ||
             u.Message.Contains("Long running", StringComparison.OrdinalIgnoreCase)));
    }

    [Fact]
    public async Task R1_3_SystemCommandRunner_UseShellExecuteTrue_DoesNotThrowStreamRedirectionInvalidOperation()
    {
        var req = new ProcessRunRequest(
            "cmd.exe",
            "/c exit 0",
            TimeoutMs: 10_000,
            UseShellExecute: true,
            CreateNoWindow: false);

        var syncRes = SystemCommandRunner.Instance.Run(req);
        Assert.Equal(0, syncRes.ExitCode);
        Assert.DoesNotContain("StandardOut", syncRes.Error, StringComparison.OrdinalIgnoreCase);

        var asyncRes = await SystemCommandRunner.Instance.RunAsync(req);
        Assert.Equal(0, asyncRes.ExitCode);
        Assert.DoesNotContain("StandardOut", asyncRes.Error, StringComparison.OrdinalIgnoreCase);
    }

    private sealed class SynchronousProgress<T>(Action<T> handler) : IProgress<T>
    {
        public void Report(T value) => handler(value);
    }
}
