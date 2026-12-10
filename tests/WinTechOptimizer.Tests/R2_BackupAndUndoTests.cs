using System.IO;
using System.Text.Json;
using Microsoft.Win32;
using WinTechOptimizer.Models;
using WinTechOptimizer.Services;
using WinTechOptimizer.Tests.Fakes;
using Xunit;

namespace WinTechOptimizer.Tests;

[Collection("SerialSystemHelper")]
public sealed class R2_BackupAndUndoTests
{
    [Fact]
    public async Task R2_4_ToggleSingleTweak_CreatesPreChangeBackupBeforeMutation_AndRestoresOriginalOnToggleOff()
    {
        using var scope = new TestWorkspaceScope();
        const string subKey = @"Software\Microsoft\Windows\CurrentVersion\Explorer\Advanced";
        scope.Registry.SetValue(RegistryHive.CurrentUser, RegistryView.Registry64, subKey, "Hidden", 2, RegistryValueKind.DWord);

        var spyBackup = new OrderingSpyBackupService(scope.BackupService, () =>
            scope.Registry.ReadValue(RegistryHive.CurrentUser, RegistryView.Registry64, subKey, "Hidden")?.Value);

        var vm = scope.CreateViewModel(backupOverride: spyBackup);
        var showHidden = vm.AllTweaks.First(t => t.Id == "ui_show_hidden");

        var applyRes = await vm.ToggleSingleTweakAsync(showHidden, apply: true);

        Assert.Equal(ExecutionStatus.Success, applyRes.Status);
        Assert.True(spyBackup.CaptureCalled);
        Assert.Equal(2, Convert.ToInt32(spyBackup.RegistryValueAtCaptureTime));
        Assert.Equal(1, scope.Registry.ReadValue(RegistryHive.CurrentUser, RegistryView.Registry64, subKey, "Hidden")?.Value);

        // Verify snapshot file exists on disk with SingleToggle trigger
        var snapshotFiles = Directory.GetFiles(scope.BackupsRoot, "snapshot.json", SearchOption.AllDirectories);
        Assert.Single(snapshotFiles);
        var savedSession = JsonSerializer.Deserialize<BackupSession>(File.ReadAllText(snapshotFiles[0]));
        Assert.NotNull(savedSession);
        Assert.Equal("SingleToggle", savedSession!.Trigger);
        Assert.Contains(savedSession.Entries, e => e.TweakId == "ui_show_hidden");

        // Now toggle off -> restores original value 2
        var revertRes = await vm.ToggleSingleTweakAsync(showHidden, apply: false);
        Assert.Equal(ExecutionStatus.Success, revertRes.Status);
        Assert.Equal(2, scope.Registry.ReadValue(RegistryHive.CurrentUser, RegistryView.Registry64, subKey, "Hidden")?.Value);
    }

    [Fact]
    public void R2_5_BackupAndRestore_AllFiveDomains_RestoreExactOriginalState()
    {
        using var scope = new TestWorkspaceScope();

        // 1. Registry setup (existing DWord, existing String, and non-existent value under existing key)
        const string teleKey = @"SOFTWARE\Policies\Microsoft\Windows\DataCollection";
        const string desktopKey = @"Control Panel\Desktop";
        const string systemPolicyKey = @"SOFTWARE\Policies\Microsoft\Windows\System";
        scope.Registry.SetValue(RegistryHive.LocalMachine, RegistryView.Registry64, teleKey, "AllowTelemetry", 3, RegistryValueKind.DWord);
        scope.Registry.SetValue(RegistryHive.CurrentUser, RegistryView.Registry64, desktopKey, "MenuShowDelay", "400", RegistryValueKind.String);
        scope.Registry.SetValue(RegistryHive.LocalMachine, RegistryView.Registry64, systemPolicyKey, "KeepSibling", 1, RegistryValueKind.DWord);

        // 2. Service setup
        scope.Registry.SetValue(RegistryHive.LocalMachine, RegistryView.Registry64, @"SYSTEM\CurrentControlSet\Services\DiagTrack", "Start", 3, RegistryValueKind.DWord);
        string diagQueryState = "RUNNING";
        scope.CommandRunner.AddHandler(cmd =>
        {
            if (cmd.Request.FileName.Equals("sc.exe", StringComparison.OrdinalIgnoreCase) &&
                cmd.Request.Arguments.Contains("query \"DiagTrack\"", StringComparison.OrdinalIgnoreCase))
            {
                return new ProcessExecutionResult(0, $"STATE : 4 {diagQueryState}", string.Empty, false, false, false, TimeSpan.FromMilliseconds(5));
            }
            if (cmd.Request.FileName.Equals("schtasks.exe", StringComparison.OrdinalIgnoreCase) &&
                cmd.Request.Arguments.Contains("/Query", StringComparison.OrdinalIgnoreCase))
            {
                return new ProcessExecutionResult(0, "Status: Ready", string.Empty, false, false, false, TimeSpan.FromMilliseconds(5));
            }
            if (cmd.Request.FileName.Equals("powercfg.exe", StringComparison.OrdinalIgnoreCase) &&
                cmd.Request.Arguments.Contains("/getactivescheme", StringComparison.OrdinalIgnoreCase))
            {
                return new ProcessExecutionResult(0, "Power Scheme GUID: 381b4222-f694-41f0-9685-ff5bb260df2e  (Balanced)", string.Empty, false, false, false, TimeSpan.FromMilliseconds(5));
            }
            if (cmd.Request.FileName.Equals("bcdedit.exe", StringComparison.OrdinalIgnoreCase) &&
                cmd.Request.Arguments.Contains("/enum", StringComparison.OrdinalIgnoreCase))
            {
                return new ProcessExecutionResult(0, "identifier {current}\ndisabledynamictick No", string.Empty, false, false, false, TimeSpan.FromMilliseconds(5));
            }
            if (cmd.EffectiveText.Contains("Get-NetAdapter", StringComparison.OrdinalIgnoreCase))
            {
                return new ProcessExecutionResult(0,
                    "[{\"InterfaceIndex\":10,\"AdapterName\":\"Ethernet\",\"WasDhcp\":false,\"OriginalServers\":[\"192.168.1.1\",\"192.168.1.2\"]}]",
                    string.Empty, false, false, false, TimeSpan.FromMilliseconds(5));
            }
            return null;
        });

        // 5. Power Hibernate original
        scope.Registry.SetValue(RegistryHive.LocalMachine, RegistryView.Registry64, @"SYSTEM\CurrentControlSet\Control\Power", "HibernateEnabled", 1, RegistryValueKind.DWord);

        // Capture all 5 domains in a session
        var session = scope.BackupService.CreateSession("Batch");
        scope.BackupService.CapturePreChangeSnapshot(session, "five_domain_tweak",
        [
            new BackupTargetSpec(BackupDomain.Registry, RegistryHive.LocalMachine, RegistryView.Registry64, teleKey, "AllowTelemetry"),
            new BackupTargetSpec(BackupDomain.Registry, RegistryHive.CurrentUser, RegistryView.Registry64, desktopKey, "MenuShowDelay"),
            new BackupTargetSpec(BackupDomain.Registry, RegistryHive.LocalMachine, RegistryView.Registry64, systemPolicyKey, "EnableSmartScreen"),
            new BackupTargetSpec(BackupDomain.Service, TargetName: "DiagTrack"),
            new BackupTargetSpec(BackupDomain.ScheduledTask, TargetName: @"\Microsoft\Windows\CEIP\Consolidator"),
            new BackupTargetSpec(BackupDomain.Dns, InterfaceIndex: 10),
            new BackupTargetSpec(BackupDomain.Power, TargetName: "Scheme"),
            new BackupTargetSpec(BackupDomain.Power, TargetName: "Hibernate"),
            new BackupTargetSpec(BackupDomain.Power, TargetName: "DynamicTick")
        ]);
        scope.BackupService.SaveSession(session);

        // Mutate registry and service state
        scope.Registry.SetValue(RegistryHive.LocalMachine, RegistryView.Registry64, teleKey, "AllowTelemetry", 0, RegistryValueKind.DWord);
        scope.Registry.SetValue(RegistryHive.CurrentUser, RegistryView.Registry64, desktopKey, "MenuShowDelay", "0", RegistryValueKind.String);
        scope.Registry.SetValue(RegistryHive.LocalMachine, RegistryView.Registry64, systemPolicyKey, "EnableSmartScreen", 0, RegistryValueKind.DWord);
        diagQueryState = "STOPPED";
        scope.CommandRunner.ClearCommands();

        // Restore full session
        var restoreRes = scope.BackupService.RestoreSession(session.SessionId);
        Assert.Equal(ExecutionStatus.Success, restoreRes.Status);

        // Assert Registry exact values restored & sibling preserved
        Assert.Equal(3, scope.Registry.ReadValue(RegistryHive.LocalMachine, RegistryView.Registry64, teleKey, "AllowTelemetry")?.Value);
        Assert.Equal("400", scope.Registry.ReadValue(RegistryHive.CurrentUser, RegistryView.Registry64, desktopKey, "MenuShowDelay")?.Value);
        Assert.Null(scope.Registry.ReadValue(RegistryHive.LocalMachine, RegistryView.Registry64, systemPolicyKey, "EnableSmartScreen"));
        Assert.Equal(1, scope.Registry.ReadValue(RegistryHive.LocalMachine, RegistryView.Registry64, systemPolicyKey, "KeepSibling")?.Value);

        // Assert Service restored to demand + started
        Assert.Contains(scope.CommandRunner.Commands, c => c.Request.FileName == "sc.exe" && c.Request.Arguments.Contains("config \"DiagTrack\" start= demand"));
        Assert.Contains(scope.CommandRunner.Commands, c => c.Request.FileName == "sc.exe" && c.Request.Arguments.Contains("start \"DiagTrack\""));

        // Assert ScheduledTask re-enabled
        Assert.Contains(scope.CommandRunner.Commands, c => c.Request.FileName == "schtasks.exe" && c.Request.Arguments.Contains("/Change /TN \"\\Microsoft\\Windows\\CEIP\\Consolidator\" /Enable"));

        // Assert DNS restored to original servers
        Assert.Contains(scope.CommandRunner.Commands, c =>
            c.DecodedPowerShellScript.Contains("Set-DnsClientServerAddress -InterfaceIndex 10 -ServerAddresses @('192.168.1.1','192.168.1.2')"));

        // Assert Power restored (Scheme, Hibernate, DynamicTick)
        Assert.Contains(scope.CommandRunner.Commands, c => c.Request.FileName == "powercfg.exe" && c.Request.Arguments.Contains("/setactive 381b4222-f694-41f0-9685-ff5bb260df2e"));
        Assert.Contains(scope.CommandRunner.Commands, c => c.Request.FileName == "powercfg.exe" && c.Request.Arguments.Contains("/hibernate on"));
        Assert.Contains(scope.CommandRunner.Commands, c => c.Request.FileName == "bcdedit.exe" && c.Request.Arguments.Contains("/set disabledynamictick no"));
    }

    [Fact]
    public void R2_5_RestoreDnsBackup_RestoresDhcpAdapterViaResetServerAddresses()
    {
        using var scope = new TestWorkspaceScope();
        var session = scope.BackupService.CreateSession("Dns");
        scope.BackupService.RecordDnsBackup(session,
        [
            new DnsAdapterBackup { InterfaceIndex = 7, AdapterName = "Wi-Fi", WasDhcp = true, OriginalServers = [] }
        ]);
        scope.BackupService.SaveSession(session);

        var res = scope.BackupService.RestoreDnsBackup();

        Assert.Equal(ExecutionStatus.Success, res.Status);
        Assert.Contains(scope.CommandRunner.Commands, c =>
            c.DecodedPowerShellScript.Contains("Set-DnsClientServerAddress -InterfaceIndex 7 -ResetServerAddresses"));
    }

    [Fact]
    public async Task R2_6_RegistryUndo_WindowsUpdateAU_And_SiufRules_PreservesPreExistingSiblings_BothBackupAndFallback()
    {
        using var scope = new TestWorkspaceScope();
        const string wuAuKey = @"SOFTWARE\Policies\Microsoft\Windows\WindowsUpdate\AU";
        const string wuAuSubKey = @"SOFTWARE\Policies\Microsoft\Windows\WindowsUpdate\AU\CustomSchedule";
        const string siufKey = @"Software\Microsoft\Siuf\Rules";

        // Pre-existing sibling values and subkeys that WinTechOptimizer did NOT create
        scope.Registry.SetValue(RegistryHive.LocalMachine, RegistryView.Registry64, wuAuKey, "ScheduledInstallDay", 4, RegistryValueKind.DWord);
        scope.Registry.SetValue(RegistryHive.LocalMachine, RegistryView.Registry64, wuAuSubKey, "CustomFlag", "keep", RegistryValueKind.String);
        scope.Registry.SetValue(RegistryHive.CurrentUser, RegistryView.Registry64, siufKey, "PreExistingSiuf", 99, RegistryValueKind.DWord);

        var vm = scope.CreateViewModel();
        var wuTweak = vm.AllTweaks.First(t => t.Id == "sec_disable_auto_update");
        var siufTweak = vm.AllTweaks.First(t => t.Id == "tele_feedback_siuf");

        // 1) Backup-backed apply + revert via ViewModel
        wuTweak.IsSelected = true;
        siufTweak.IsSelected = true;
        scope.Dialogs.ConfirmResult = true;
        var applyStatus = await vm.ApplySelectedTweaksAsync();
        Assert.Equal(ExecutionStatus.Success, applyStatus);

        await vm.RevertSelectedTweaksAsync();

        Assert.Null(scope.Registry.ReadValue(RegistryHive.LocalMachine, RegistryView.Registry64, wuAuKey, "NoAutoUpdate"));
        Assert.Null(scope.Registry.ReadValue(RegistryHive.LocalMachine, RegistryView.Registry64, wuAuKey, "AUOptions"));
        Assert.Equal(4, scope.Registry.ReadValue(RegistryHive.LocalMachine, RegistryView.Registry64, wuAuKey, "ScheduledInstallDay")?.Value);
        Assert.Equal("keep", scope.Registry.ReadValue(RegistryHive.LocalMachine, RegistryView.Registry64, wuAuSubKey, "CustomFlag")?.Value);

        Assert.Null(scope.Registry.ReadValue(RegistryHive.CurrentUser, RegistryView.Registry64, siufKey, "NumberOfSIUFInPeriod"));
        Assert.Null(scope.Registry.ReadValue(RegistryHive.CurrentUser, RegistryView.Registry64, siufKey, "PeriodInNanoSeconds"));
        Assert.Equal(99, scope.Registry.ReadValue(RegistryHive.CurrentUser, RegistryView.Registry64, siufKey, "PreExistingSiuf")?.Value);

        // 2) Fallback RevertWithResult (no backup session) also preserves siblings
        wuTweak.ApplyAction();
        siufTweak.ApplyAction();
        var wuFallback = wuTweak.RevertWithResult!(new TweakExecutionContext());
        var siufFallback = siufTweak.RevertWithResult!(new TweakExecutionContext());

        Assert.Equal(ExecutionStatus.Success, wuFallback.Status);
        Assert.Equal(ExecutionStatus.Success, siufFallback.Status);
        Assert.Equal(4, scope.Registry.ReadValue(RegistryHive.LocalMachine, RegistryView.Registry64, wuAuKey, "ScheduledInstallDay")?.Value);
        Assert.Equal("keep", scope.Registry.ReadValue(RegistryHive.LocalMachine, RegistryView.Registry64, wuAuSubKey, "CustomFlag")?.Value);
        Assert.Equal(99, scope.Registry.ReadValue(RegistryHive.CurrentUser, RegistryView.Registry64, siufKey, "PreExistingSiuf")?.Value);
    }

    [Fact]
    public void R2_6_FallbackRevertActions_BehaveAccurately_ForStartSuggestions_SmartScreen_Mmcss_Ntfs_UltimatePower()
    {
        using var scope = new TestWorkspaceScope();
        var catalog = TweakCatalogService.BuildCatalog().ToDictionary(t => t.Id);

        // 1. tele_start_suggestions reverts ALL 5 values
        const string cdm = @"Software\Microsoft\Windows\CurrentVersion\ContentDeliveryManager";
        catalog["tele_start_suggestions"].ApplyAction();
        var startRevert = catalog["tele_start_suggestions"].RevertWithResult!(new TweakExecutionContext());
        Assert.Equal(ExecutionStatus.Success, startRevert.Status);
        Assert.Equal(1, scope.Registry.ReadValue(RegistryHive.CurrentUser, RegistryView.Registry64, cdm, "SubscribedContent-338388Enabled")?.Value);
        Assert.Equal(1, scope.Registry.ReadValue(RegistryHive.CurrentUser, RegistryView.Registry64, cdm, "SubscribedContent-338389Enabled")?.Value);
        Assert.Equal(1, scope.Registry.ReadValue(RegistryHive.CurrentUser, RegistryView.Registry64, cdm, "SubscribedContent-353698Enabled")?.Value);
        Assert.Equal(1, scope.Registry.ReadValue(RegistryHive.CurrentUser, RegistryView.Registry64, cdm, "SystemPaneSuggestionsEnabled")?.Value);
        Assert.Equal(1, scope.Registry.ReadValue(RegistryHive.CurrentUser, RegistryView.Registry64, cdm, "SilentInstalledAppsEnabled")?.Value);

        // 2. sec_disable_smartscreen reverts BOTH keys
        catalog["sec_disable_smartscreen"].ApplyAction();
        var ssRevert = catalog["sec_disable_smartscreen"].RevertWithResult!(new TweakExecutionContext());
        Assert.Equal(ExecutionStatus.Success, ssRevert.Status);
        Assert.Null(scope.Registry.ReadValue(RegistryHive.LocalMachine, RegistryView.Registry64, @"SOFTWARE\Policies\Microsoft\Windows\System", "EnableSmartScreen"));
        Assert.Null(scope.Registry.ReadValue(RegistryHive.CurrentUser, RegistryView.Registry64, @"SOFTWARE\Microsoft\Windows\CurrentVersion\Explorer", "SmartScreenEnabled"));
        Assert.Null(scope.Registry.ReadValue(RegistryHive.LocalMachine, RegistryView.Registry64, @"SOFTWARE\Microsoft\Windows\CurrentVersion\Explorer", "SmartScreenEnabled"));

        // 3. gpu_priority_mmcss restores GPU Priority = 2 (NOT 8), Priority = 2, Scheduling Category = "Medium", deletes SFIO Priority
        const string mmcss = @"SOFTWARE\Microsoft\Windows NT\CurrentVersion\Multimedia\SystemProfile\Tasks\Games";
        catalog["gpu_priority_mmcss"].ApplyAction();
        var mmcssRevert = catalog["gpu_priority_mmcss"].RevertWithResult!(new TweakExecutionContext());
        Assert.Equal(ExecutionStatus.Success, mmcssRevert.Status);
        Assert.Equal(2, scope.Registry.ReadValue(RegistryHive.LocalMachine, RegistryView.Registry64, mmcss, "GPU Priority")?.Value);
        Assert.Equal(2, scope.Registry.ReadValue(RegistryHive.LocalMachine, RegistryView.Registry64, mmcss, "Priority")?.Value);
        Assert.Equal("Medium", scope.Registry.ReadValue(RegistryHive.LocalMachine, RegistryView.Registry64, mmcss, "Scheduling Category")?.Value);
        Assert.Null(scope.Registry.ReadValue(RegistryHive.LocalMachine, RegistryView.Registry64, mmcss, "SFIO Priority"));

        // 4. perf_ntfs_last_access queries original state (e.g. 3) and restores 3 (not hardcoded 0)
        scope.CommandRunner.AddHandler(cmd =>
        {
            if (cmd.Request.FileName.Contains("fsutil", StringComparison.OrdinalIgnoreCase) &&
                cmd.Request.Arguments.Contains("query", StringComparison.OrdinalIgnoreCase))
            {
                return new ProcessExecutionResult(0, "DisableLastAccess = 3  (System Managed, Disabled)", string.Empty, false, false, false, TimeSpan.FromMilliseconds(5));
            }
            return null;
        });
        catalog["perf_ntfs_last_access"].ApplyAction();
        scope.CommandRunner.ClearCommands();
        catalog["perf_ntfs_last_access"].RevertAction();
        Assert.Contains(scope.CommandRunner.Commands, c =>
            c.Request.FileName.Contains("fsutil", StringComparison.OrdinalIgnoreCase) &&
            c.Request.Arguments.Contains("behavior set disablelastaccess 3", StringComparison.OrdinalIgnoreCase));

        // 5. perf_ultimate_power uses GUID e9a42b02-d5df-448d-aa00-03f14749eb61 / duplicated GUID (not English-only text)
        const string dupGuid = "11111111-2222-3333-4444-555555555555";
        string activePowerOutput = "Power Scheme GUID: 381b4222-f694-41f0-9685-ff5bb260df2e  (Cân bằng)";
        scope.CommandRunner.AddHandler(cmd =>
        {
            if (!cmd.Request.FileName.Contains("powercfg", StringComparison.OrdinalIgnoreCase)) return null;
            if (cmd.Request.Arguments.Contains("/list", StringComparison.OrdinalIgnoreCase))
                return new ProcessExecutionResult(0, "Power Scheme GUID: 381b4222-f694-41f0-9685-ff5bb260df2e", string.Empty, false, false, false, TimeSpan.FromMilliseconds(5));
            if (cmd.Request.Arguments.Contains("/duplicatescheme", StringComparison.OrdinalIgnoreCase))
                return new ProcessExecutionResult(0, $"Power Scheme GUID: {dupGuid}  (Hiệu năng tối đa)", string.Empty, false, false, false, TimeSpan.FromMilliseconds(5));
            if (cmd.Request.Arguments.Contains($"/setactive {dupGuid}", StringComparison.OrdinalIgnoreCase))
            {
                activePowerOutput = $"Power Scheme GUID: {dupGuid}  (Hiệu năng tối đa)";
                return new ProcessExecutionResult(0, string.Empty, string.Empty, false, false, false, TimeSpan.FromMilliseconds(5));
            }
            if (cmd.Request.Arguments.Contains("/getactivescheme", StringComparison.OrdinalIgnoreCase))
                return new ProcessExecutionResult(0, activePowerOutput, string.Empty, false, false, false, TimeSpan.FromMilliseconds(5));
            return null;
        });

        var powerApply = catalog["perf_ultimate_power"].ApplyWithResult!(new TweakExecutionContext());
        Assert.Equal(ExecutionStatus.Success, powerApply.Status);
        Assert.True(catalog["perf_ultimate_power"].CheckIsApplied());
        Assert.Contains(scope.CommandRunner.Commands, c =>
            c.Request.Arguments.Contains("/duplicatescheme e9a42b02-d5df-448d-aa00-03f14749eb61", StringComparison.OrdinalIgnoreCase));

        scope.CommandRunner.ClearCommands();
        catalog["perf_ultimate_power"].RevertAction();
        Assert.Contains(scope.CommandRunner.Commands, c =>
            c.Request.Arguments.Contains("/setactive 381b4222-f694-41f0-9685-ff5bb260df2e", StringComparison.OrdinalIgnoreCase));
    }

    [Fact]
    public void R2_5_BackupService_DynamicTickIsolation_NeverDeletesForNonDynamicTickPowerTweaks()
    {
        using var scope = new TestWorkspaceScope();

        // Simulate powercfg /getactivescheme failing (so OriginalActiveSchemeGuid is null) and HibernateEnabled absent in registry
        scope.CommandRunner.AddHandler(cmd =>
        {
            if (cmd.Request.FileName.Equals("powercfg.exe", StringComparison.OrdinalIgnoreCase) &&
                cmd.Request.Arguments.Contains("/getactivescheme", StringComparison.OrdinalIgnoreCase))
            {
                return new ProcessExecutionResult(1, string.Empty, "error", false, false, false, TimeSpan.FromMilliseconds(5));
            }
            if (cmd.Request.FileName.Equals("bcdedit.exe", StringComparison.OrdinalIgnoreCase) &&
                cmd.Request.Arguments.Contains("/enum", StringComparison.OrdinalIgnoreCase))
            {
                return new ProcessExecutionResult(0, "identifier {current}\ndescription Windows 11", string.Empty, false, false, false, TimeSpan.FromMilliseconds(5));
            }
            return null;
        });

        var session = scope.BackupService.CreateSession("Batch");
        scope.BackupService.CapturePreChangeSnapshot(session, "perf_ultimate_power", [new BackupTargetSpec(BackupDomain.Power, TargetName: "Scheme")]);
        scope.BackupService.CapturePreChangeSnapshot(session, "perf_disable_hibernation", [new BackupTargetSpec(BackupDomain.Power, TargetName: "Hibernate")]);
        scope.BackupService.SaveSession(session);

        scope.CommandRunner.ClearCommands();
        var resUlt = scope.BackupService.RestoreTweakBackup("perf_ultimate_power");
        var resHib = scope.BackupService.RestoreTweakBackup("perf_disable_hibernation");
        Assert.Equal(ExecutionStatus.Success, resUlt.Status);
        Assert.Equal(ExecutionStatus.Success, resHib.Status);
        Assert.DoesNotContain(scope.CommandRunner.Commands, c =>
            c.Request.FileName.Equals("bcdedit.exe", StringComparison.OrdinalIgnoreCase) &&
            c.Request.Arguments.Contains("/deletevalue disabledynamictick", StringComparison.OrdinalIgnoreCase));

        // Now capture & restore a DynamicTick target where disabledynamictick was absent -> SHOULD deletevalue
        var dtSession = scope.BackupService.CreateSession("SingleToggle");
        scope.BackupService.CapturePreChangeSnapshot(dtSession, "gpu_disable_dynamictick", [new BackupTargetSpec(BackupDomain.Power, TargetName: "DynamicTick")]);
        scope.BackupService.SaveSession(dtSession);

        scope.CommandRunner.ClearCommands();
        var resDt = scope.BackupService.RestoreTweakBackup("gpu_disable_dynamictick");
        Assert.Equal(ExecutionStatus.Success, resDt.Status);
        Assert.Contains(scope.CommandRunner.Commands, c =>
            c.Request.FileName.Equals("bcdedit.exe", StringComparison.OrdinalIgnoreCase) &&
            c.Request.Arguments.Contains("/deletevalue disabledynamictick", StringComparison.OrdinalIgnoreCase));
    }

    [Fact]
    public async Task R2_6_PerfNtfsLastAccess_BackupTargetsPersistAcrossRestart_AndFreshBackupServiceRestoresSavedValue()
    {
        using var scope = new TestWorkspaceScope();
        const string fsKey = @"SYSTEM\CurrentControlSet\Control\FileSystem";
        const int originalRegVal = unchecked((int)0x80000002); // 2 = System Managed, Enabled (or 2/3)
        scope.Registry.SetValue(RegistryHive.LocalMachine, RegistryView.Registry64, fsKey, "NtfsDisableLastAccessUpdate", originalRegVal, RegistryValueKind.DWord);

        scope.CommandRunner.AddHandler(cmd =>
        {
            if (cmd.Request.FileName.Contains("fsutil", StringComparison.OrdinalIgnoreCase) &&
                cmd.Request.Arguments.Contains("query", StringComparison.OrdinalIgnoreCase))
            {
                return new ProcessExecutionResult(0, "DisableLastAccess = 2  (System Managed, Enabled)", string.Empty, false, false, false, TimeSpan.FromMilliseconds(5));
            }
            if (cmd.Request.FileName.Contains("fsutil", StringComparison.OrdinalIgnoreCase) &&
                cmd.Request.Arguments.Contains("set disablelastaccess 1", StringComparison.OrdinalIgnoreCase))
            {
                scope.Registry.SetValue(RegistryHive.LocalMachine, RegistryView.Registry64, fsKey, "NtfsDisableLastAccessUpdate", unchecked((int)0x80000001), RegistryValueKind.DWord);
                return new ProcessExecutionResult(0, string.Empty, string.Empty, false, false, false, TimeSpan.FromMilliseconds(5));
            }
            return null;
        });

        var vm1 = scope.CreateViewModel();
        var ntfs = vm1.AllTweaks.First(t => t.Id == "perf_ntfs_last_access");
        Assert.Contains(ntfs.BackupTargets, b =>
            b.Domain == BackupDomain.Registry &&
            b.Hive == RegistryHive.LocalMachine &&
            string.Equals(b.SubKey, fsKey, StringComparison.OrdinalIgnoreCase) &&
            string.Equals(b.ValueName, "NtfsDisableLastAccessUpdate", StringComparison.OrdinalIgnoreCase));

        var applyRes = await vm1.ToggleSingleTweakAsync(ntfs, apply: true);
        Assert.Equal(ExecutionStatus.Success, applyRes.Status);
        Assert.Equal(unchecked((int)0x80000001), scope.Registry.ReadValue(RegistryHive.LocalMachine, RegistryView.Registry64, fsKey, "NtfsDisableLastAccessUpdate")?.Value);

        // Simulate app restart with a fresh BackupService instance reading only snapshot.json from disk
        var freshBackup = new BackupService(scope.Registry, scope.CommandRunner, scope.Environment, scope.BackupsRoot);
        var vm2 = scope.CreateViewModel(backupOverride: freshBackup);
        var ntfsAfterRestart = vm2.AllTweaks.First(t => t.Id == "perf_ntfs_last_access");

        scope.CommandRunner.ClearCommands();
        var revertRes = await vm2.ToggleSingleTweakAsync(ntfsAfterRestart, apply: false);
        Assert.Equal(ExecutionStatus.Success, revertRes.Status);
        Assert.Equal(originalRegVal, scope.Registry.ReadValue(RegistryHive.LocalMachine, RegistryView.Registry64, fsKey, "NtfsDisableLastAccessUpdate")?.Value);
        Assert.Contains(scope.CommandRunner.Commands, c =>
            c.Request.FileName.Contains("fsutil", StringComparison.OrdinalIgnoreCase) &&
            c.Request.Arguments.Contains("behavior set disablelastaccess 2", StringComparison.OrdinalIgnoreCase));
    }

    private sealed class OrderingSpyBackupService(IBackupService inner, Func<object?> readCurrentValue) : IBackupService
    {
        public bool CaptureCalled { get; private set; }
        public object? RegistryValueAtCaptureTime { get; private set; }

        public BackupSession CreateSession(string trigger) => inner.CreateSession(trigger);

        public TweakBackupEntry CapturePreChangeSnapshot(BackupSession session, string tweakId, IEnumerable<BackupTargetSpec> targets)
        {
            CaptureCalled = true;
            RegistryValueAtCaptureTime = readCurrentValue();
            return inner.CapturePreChangeSnapshot(session, tweakId, targets);
        }

        public void RecordDnsBackup(BackupSession session, IReadOnlyList<DnsAdapterBackup> adapters) => inner.RecordDnsBackup(session, adapters);
        public void SaveSession(BackupSession session) => inner.SaveSession(session);
        public OperationResult RestoreTweakBackup(string tweakId) => inner.RestoreTweakBackup(tweakId);
        public OperationResult RestoreDnsBackup(string? sessionId = null) => inner.RestoreDnsBackup(sessionId);
        public OperationResult RestoreSession(string sessionId) => inner.RestoreSession(sessionId);
        public IReadOnlyList<DnsAdapterBackup> GetLatestDnsBackup() => inner.GetLatestDnsBackup();
        public OperationResult CreateManualBackup(bool includeRestorePoint = true) => inner.CreateManualBackup(includeRestorePoint);
    }
}
