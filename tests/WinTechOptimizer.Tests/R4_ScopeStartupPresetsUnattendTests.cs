using System.IO;
using Microsoft.Win32;
using WinTechOptimizer.Models;
using WinTechOptimizer.Services;
using WinTechOptimizer.Tests.Fakes;
using WinTechOptimizer.ViewModels;
using Xunit;

namespace WinTechOptimizer.Tests;

[Collection("SerialSystemHelper")]
public sealed class R4_ScopeStartupPresetsUnattendTests
{
    [Fact]
    public async Task R4_11_ScopedDns_AppxScope_And_AutoSetupPreRunSelection()
    {
        using var scope = new TestWorkspaceScope();

        scope.CommandRunner.AddHandler(cmd =>
        {
            if (cmd.DecodedPowerShellScript.Contains("Get-NetAdapter", StringComparison.OrdinalIgnoreCase))
            {
                return new ProcessExecutionResult(0,
                    "[{\"InterfaceIndex\":5,\"Name\":\"Ethernet\",\"InterfaceDescription\":\"Intel I225\",\"Status\":\"Up\",\"IsVirtual\":false,\"CurrentDnsServers\":[\"192.168.1.1\"],\"WasDhcp\":false}," +
                    "{\"InterfaceIndex\":9,\"Name\":\"VPN Tunnel\",\"InterfaceDescription\":\"WireGuard Tunnel\",\"Status\":\"Up\",\"IsVirtual\":true,\"CurrentDnsServers\":[\"10.0.0.1\"],\"WasDhcp\":false}]",
                    string.Empty, false, false, false, TimeSpan.FromMilliseconds(5));
            }
            if (cmd.DecodedPowerShellScript.Contains("Get-AppxPackage", StringComparison.OrdinalIgnoreCase) &&
                cmd.DecodedPowerShellScript.Contains("if (", StringComparison.OrdinalIgnoreCase))
            {
                return new ProcessExecutionResult(0, "0", string.Empty, false, false, false, TimeSpan.FromMilliseconds(5));
            }
            return null;
        });

        // 1. DnsService updates ONLY selected InterfaceIndex (5), never virtual adapter 9
        var dnsService = new DnsService(scope.CommandRunner, scope.BackupService);
        var dnsRes = dnsService.SetAdaptersDns([5], "1.1.1.1", "1.0.0.1", "Cloudflare", scope.BackupService);
        Assert.Equal(ExecutionStatus.Success, dnsRes.Status);
        var setDnsCmd = Assert.Single(scope.CommandRunner.Commands, c =>
            c.DecodedPowerShellScript.Contains("Set-DnsClientServerAddress", StringComparison.OrdinalIgnoreCase));
        Assert.Contains("$indices = @(5)", setDnsCmd.DecodedPowerShellScript);
        Assert.DoesNotContain("9", setDnsCmd.DecodedPowerShellScript);
        var latestDnsBackup = scope.BackupService.GetLatestDnsBackup();
        Assert.Single(latestDnsBackup);
        Assert.Equal(5, latestDnsBackup[0].InterfaceIndex);

        // 2. AppxScannerService honors CurrentUserOnly vs AllUsersAndProvisioned & escapes single quotes
        scope.CommandRunner.ClearCommands();
        var appxSvc = new AppxScannerService(scope.CommandRunner);
        var pkg = new AppxPackageItem { Name = "Contoso.O'Brien", PackageFullName = "Contoso.O'Brien_1.0_x64", Version = "1.0", SafetyLevel = "Safe" };

        appxSvc.Remove(pkg, AppxRemovalScope.CurrentUserOnly);
        var cuRemove = scope.CommandRunner.Commands.First(c => c.DecodedPowerShellScript.Contains("Remove-AppxPackage", StringComparison.OrdinalIgnoreCase));
        Assert.Contains("Contoso.O''Brien_1.0_x64", cuRemove.DecodedPowerShellScript);
        Assert.DoesNotContain("-AllUsers", cuRemove.DecodedPowerShellScript);
        Assert.DoesNotContain("Remove-AppxProvisionedPackage", cuRemove.DecodedPowerShellScript);

        scope.CommandRunner.ClearCommands();
        appxSvc.Remove(pkg, AppxRemovalScope.AllUsersAndProvisioned);
        var allRemove = scope.CommandRunner.Commands.First(c => c.DecodedPowerShellScript.Contains("Remove-AppxProvisionedPackage", StringComparison.OrdinalIgnoreCase));
        Assert.Contains("-AllUsers", allRemove.DecodedPowerShellScript);
        Assert.Contains("Remove-AppxProvisionedPackage -Online", allRemove.DecodedPowerShellScript);

        // 3. bloat_* tweaks honor TweakExecutionContext.AppxScope & RunAutoSetupAsync captures choices upfront
        scope.CommandRunner.ClearCommands();
        scope.Dialogs.AutoSetupResult = new AutoSetupConfigResult(
            Confirmed: true,
            ApplyDns: true,
            DnsPresetTag: "GG",
            SelectedAdapterIndices: [5],
            AppxScope: AppxRemovalScope.AllUsersAndProvisioned,
            RunCleanup: false,
            IncludeWindowsOld: false,
            IncludeResetBase: false);

        var vm = scope.CreateViewModel();
        await vm.RunAutoSetupAsync(PresetProfile.GamingPerformance);

        Assert.Equal(AppxRemovalScope.AllUsersAndProvisioned, vm.SelectedAppxScope);
        Assert.Contains(scope.CommandRunner.Commands, c =>
            c.DecodedPowerShellScript.Contains("Remove-AppxProvisionedPackage", StringComparison.OrdinalIgnoreCase));
        Assert.Contains(scope.CommandRunner.Commands, c =>
            c.DecodedPowerShellScript.Contains("Set-DnsClientServerAddress", StringComparison.OrdinalIgnoreCase) &&
            c.DecodedPowerShellScript.Contains("'8.8.8.8','8.8.4.4'"));
    }

    [Fact]
    public void R4_12_StartupFolderUpdatesPathAndReEnables_And_32Bit64BitViewsAreIsolated()
    {
        using var scope = new TestWorkspaceScope();

        // 1. Folder item disable updates FilePath & Command and immediately re-enables
        var lnkPath = Path.Combine(scope.Environment.UserStartupFolder, "MyHelper.lnk");
        File.WriteAllText(lnkPath, "shortcut");

        var startupSvc = new StartupManagerService(scope.Registry, scope.Environment);
        var entries = startupSvc.Scan();
        var folderItem = Assert.Single(entries, e => e.Name == "MyHelper");
        Assert.True(folderItem.IsEnabled);

        var disableRes = startupSvc.ToggleEnabled(folderItem, false);
        Assert.Equal(ExecutionStatus.Success, disableRes.Status);
        Assert.False(folderItem.IsEnabled);
        Assert.Equal(lnkPath + ".disabled", folderItem.FilePath);
        Assert.Equal(lnkPath + ".disabled", folderItem.Command);
        Assert.True(File.Exists(lnkPath + ".disabled"));

        // Immediate re-enable without re-scanning
        var enableRes = startupSvc.ToggleEnabled(folderItem, true);
        Assert.Equal(ExecutionStatus.Success, enableRes.Status);
        Assert.True(folderItem.IsEnabled);
        Assert.Equal(lnkPath, folderItem.FilePath);
        Assert.Equal(lnkPath, folderItem.Command);
        Assert.True(File.Exists(lnkPath));

        // 2. 32-bit vs 64-bit Startup registry views isolated even with identical entry names
        const string runKey = @"SOFTWARE\Microsoft\Windows\CurrentVersion\Run";
        scope.Registry.SetValue(RegistryHive.LocalMachine, RegistryView.Registry64, runKey, "SameAgent", @"C:\Program Files\App\agent64.exe", RegistryValueKind.String);
        scope.Registry.SetValue(RegistryHive.LocalMachine, RegistryView.Registry32, runKey, "SameAgent", @"C:\Program Files (x86)\App\agent32.exe", RegistryValueKind.String);

        var regEntries = startupSvc.Scan().Where(e => e.Name == "SameAgent").ToList();
        Assert.Equal(2, regEntries.Count);
        var entry64 = Assert.Single(regEntries, e => e.RegistryView == RegistryView.Registry64);
        var entry32 = Assert.Single(regEntries, e => e.RegistryView == RegistryView.Registry32);

        // Disable ONLY 32-bit entry
        startupSvc.ToggleEnabled(entry32, false);
        Assert.NotNull(scope.Registry.ReadValue(RegistryHive.LocalMachine, RegistryView.Registry64, @"Software\Microsoft\Windows\CurrentVersion\Explorer\StartupApproved\Run32", "SameAgent"));
        Assert.Null(scope.Registry.ReadValue(RegistryHive.LocalMachine, RegistryView.Registry64, @"Software\Microsoft\Windows\CurrentVersion\Explorer\StartupApproved\Run", "SameAgent"));

        var rescan = startupSvc.Scan().Where(e => e.Name == "SameAgent").ToList();
        Assert.True(rescan.Single(e => e.RegistryView == RegistryView.Registry64).IsEnabled);
        Assert.False(rescan.Single(e => e.RegistryView == RegistryView.Registry32).IsEnabled);

        // Disable 64-bit, re-enable 32-bit -> remain independent
        startupSvc.ToggleEnabled(entry64, false);
        startupSvc.ToggleEnabled(entry32, true);
        var rescan2 = startupSvc.Scan().Where(e => e.Name == "SameAgent").ToList();
        Assert.False(rescan2.Single(e => e.RegistryView == RegistryView.Registry64).IsEnabled);
        Assert.True(rescan2.Single(e => e.RegistryView == RegistryView.Registry32).IsEnabled);
    }

    [Fact]
    public void R4_13_OfficeSafePresetTonedDown_CustomPresetsCrud_AndImpactFlagsAccurate()
    {
        using var scope = new TestWorkspaceScope();
        scope.Environment.RunningProcessNames = ["OneDrive"];
        var vm = scope.CreateViewModel();

        // 1. OfficeSafe excludes aggressive/disruptive tweaks
        vm.SelectPreset(PresetProfile.OfficeSafe);
        string[] mustNotAutoSelectInOffice =
        [
            "bloat_onedrive", "bloat_cortana", "bloat_bing_apps", "bloat_3d_clipchamp",
            "bloat_officehub_solitaire", "tele_bing_search", "ui_show_hidden",
            "ui_disable_recent_docs", "ui_taskbar_clean", "perf_auto_end_tasks"
        ];
        foreach (var id in mustNotAutoSelectInOffice)
        {
            var item = vm.AllTweaks.First(t => t.Id == id);
            Assert.False(item.IsSelected, $"OfficeSafe must not auto-select '{id}'");
        }

        // GamingPerformance also excludes OneDrive
        vm.SelectPreset(PresetProfile.GamingPerformance);
        Assert.False(vm.AllTweaks.First(t => t.Id == "bloat_onedrive").IsSelected);

        // 2. Custom Presets CRUD (Save -> Update -> Apply -> Delete)
        vm.SelectPreset(null);
        vm.AllTweaks.First(t => t.Id == "ui_show_extensions").IsSelected = true;
        vm.AllTweaks.First(t => t.Id == "perf_menu_delay").IsSelected = true;

        var saved = vm.SaveCustomPreset("My Tech Preset");
        Assert.Single(vm.CustomPresets);
        Assert.Equal(2, saved.TweakIds.Count);

        vm.AllTweaks.First(t => t.Id == "ui_launch_thispc").IsSelected = true;
        var updated = vm.UpdateCustomPreset(saved, "My Tech Preset v2");
        Assert.Equal("My Tech Preset v2", updated.Name);
        Assert.Equal(3, updated.TweakIds.Count);

        vm.SelectPreset(null);
        vm.ApplyCustomPreset(updated);
        Assert.True(vm.AllTweaks.First(t => t.Id == "ui_show_extensions").IsSelected);
        Assert.True(vm.AllTweaks.First(t => t.Id == "perf_menu_delay").IsSelected);
        Assert.True(vm.AllTweaks.First(t => t.Id == "ui_launch_thispc").IsSelected);

        var reloaded = ProfileService.LoadCustomPresets(scope.CustomPresetsPath);
        Assert.Single(reloaded);
        Assert.Equal("My Tech Preset v2", reloaded[0].Name);

        Assert.True(vm.DeleteCustomPreset(updated));
        Assert.Empty(vm.CustomPresets);

        // 3. ImpactFlags & IsWatchedSoftwareRunning
        vm.RefreshWatchedSoftwareStatus();
        var oneDrive = vm.AllTweaks.First(t => t.Id == "bloat_onedrive");
        var bingSearch = vm.AllTweaks.First(t => t.Id == "tele_bing_search");
        var wSearch = vm.AllTweaks.First(t => t.Id == "svc_wsearch");

        Assert.True(oneDrive.AffectsSync);
        Assert.True(oneDrive.AffectsRunningSoftware);
        Assert.True(oneDrive.IsWatchedSoftwareRunning);
        Assert.True(bingSearch.AffectsSearch);
        Assert.True(wSearch.AffectsSearch);
    }

    [Fact]
    public void R4_14_UnattendGenerator_SafePreview_PasswordValidation_AndDecoupledOptions()
    {
        using var scope = new TestWorkspaceScope();
        var vm = scope.CreateViewModel();

        // Startup preview never throws even though LocalPassword == "" and AllowEmptyPassword == false
        Assert.False(string.IsNullOrWhiteSpace(vm.UnattendPreview));
        Assert.False(vm.Unattend.AllowEmptyPassword);
        Assert.False(vm.Unattend.EnableAutoLogon);

        // ValidateOptions & SaveToFile & ExportUnattend reject blank password unless AllowEmptyPassword == true
        var outPath = Path.Combine(scope.TempRoot, "autounattend.xml");
        var (validDefault, _) = UnattendGeneratorService.ValidateOptions(vm.Unattend);
        Assert.False(validDefault);
        Assert.Throws<InvalidOperationException>(() => UnattendGeneratorService.SaveToFile(outPath, vm.Unattend));
        Assert.False(vm.ExportUnattend(outPath));
        Assert.False(File.Exists(outPath));

        // Explicit AllowEmptyPassword == true succeeds
        vm.Unattend.AllowEmptyPassword = true;
        var (validEmpty, _) = UnattendGeneratorService.ValidateOptions(vm.Unattend);
        Assert.True(validEmpty);
        Assert.True(vm.ExportUnattend(outPath));
        Assert.True(File.Exists(outPath));
        var emptyXml = File.ReadAllText(outPath);
        Assert.Contains("<Password><Value></Value><PlainText>true</PlainText></Password>", emptyXml);

        // Non-empty password with AllowEmptyPassword == false succeeds
        vm.Unattend.AllowEmptyPassword = false;
        vm.Unattend.LocalPassword = "Tech@2026";
        Assert.True(UnattendGeneratorService.ValidateOptions(vm.Unattend).IsValid);
        var withPassXml = UnattendGeneratorService.GenerateXml(vm.Unattend);
        Assert.Contains("<Value>Tech@2026</Value>", withPassXml);

        // EnableAutoLogon and DisableBitLockerAutoEncrypt are decoupled
        vm.Unattend.EnableAutoLogon = false;
        vm.Unattend.DisableBitLockerAutoEncrypt = false;
        var decoupledXml = UnattendGeneratorService.GenerateXml(vm.Unattend);
        Assert.Contains("<LocalAccount", decoupledXml);
        Assert.DoesNotContain("<AutoLogon>", decoupledXml);
        Assert.DoesNotContain("PreventDeviceEncryption", decoupledXml);

        vm.Unattend.EnableAutoLogon = true;
        var autoLogonXml = UnattendGeneratorService.GenerateXml(vm.Unattend);
        Assert.Contains("<AutoLogon>", autoLogonXml);
        Assert.DoesNotContain("PreventDeviceEncryption", autoLogonXml);

        vm.Unattend.CreateLocalUser = false;
        Assert.False(UnattendGeneratorService.ValidateOptions(vm.Unattend).IsValid);
    }

    [Fact]
    public void R4_12_StartupToggleFailure_DoesNotMutateIsEnabled_AndRaisesPropertyChangedForOneWayCheckboxRevert()
    {
        using var scope = new TestWorkspaceScope();
        var throwingRegistry = new ThrowingWriteRegistryAccessor(scope.Registry);
        var startupSvc = new StartupManagerService(throwingRegistry, scope.Environment);

        var entry = new StartupEntryItem
        {
            Name = "ProtectedApp",
            Command = @"C:\Program Files\Protected\app.exe",
            Location = "HKLM Run",
            Hive = RegistryHive.LocalMachine,
            SubKey = @"SOFTWARE\Microsoft\Windows\CurrentVersion\Run",
            RegistryView = RegistryView.Registry64,
            IsEnabled = true
        };

        // Direct service failure keeps IsEnabled unchanged
        var svcRes = startupSvc.ToggleEnabled(entry, enable: false);
        Assert.Equal(ExecutionStatus.Failed, svcRes.Status);
        Assert.True(entry.IsEnabled);

        // MainViewModel.ToggleStartupItem with throwing registry forces PropertyChanged(IsEnabled) so OneWay CheckBox snaps back
        var vm = new MainViewModel(
            registry: throwingRegistry,
            commandRunner: scope.CommandRunner,
            environment: scope.Environment,
            backupService: scope.BackupService,
            dialogService: scope.Dialogs,
            dispatcher: scope.Dispatcher,
            customPresetsPath: scope.CustomPresetsPath,
            autoLoadData: false);

        var raisedProps = new List<string?>();
        entry.PropertyChanged += (_, e) => raisedProps.Add(e.PropertyName);

        var vmRes = vm.ToggleStartupItem(entry, enable: false);
        Assert.Equal(ExecutionStatus.Failed, vmRes.Status);
        Assert.True(entry.IsEnabled);
        Assert.Contains(nameof(StartupEntryItem.IsEnabled), raisedProps);
        Assert.NotEmpty(scope.Dialogs.InfoCalls);
    }

    [Fact]
    public void R4_13_R4_14_UnattendOptionsNotifyPropertyChanged_And_ImportProfileHandlesMalformedJson()
    {
        using var scope = new TestWorkspaceScope();

        // UnattendOptions raises PropertyChanged when CreateLocalUser toggles
        var opt = new UnattendOptions();
        var changed = new List<string?>();
        opt.PropertyChanged += (_, e) => changed.Add(e.PropertyName);

        opt.CreateLocalUser = false;
        Assert.Contains(nameof(UnattendOptions.CreateLocalUser), changed);
        Assert.False(opt.CreateLocalUser);

        // ProfileService.ImportProfile returns null (does not throw) on malformed JSON
        var badJsonPath = Path.Combine(scope.TempRoot, "corrupted_profile.json");
        File.WriteAllText(badJsonPath, "{ \"ProfileName\": \"broken\", invalid json !!!");
        var imported = ProfileService.ImportProfile(badJsonPath);
        Assert.Null(imported);
    }

    private sealed class ThrowingWriteRegistryAccessor(IRegistryAccessor inner) : IRegistryAccessor
    {
        public bool KeyExists(RegistryHive hive, RegistryView view, string subKey) => inner.KeyExists(hive, view, subKey);
        public RegistryValueSnapshot? ReadValue(RegistryHive hive, RegistryView view, string subKey, string valueName) => inner.ReadValue(hive, view, subKey, valueName);
        public IReadOnlyList<string> GetValueNames(RegistryHive hive, RegistryView view, string subKey) => inner.GetValueNames(hive, view, subKey);
        public IReadOnlyList<string> GetSubKeyNames(RegistryHive hive, RegistryView view, string subKey) => inner.GetSubKeyNames(hive, view, subKey);
        public void CreateKey(RegistryHive hive, RegistryView view, string subKey) => throw new UnauthorizedAccessException("Access denied (simulated)");
        public void SetValue(RegistryHive hive, RegistryView view, string subKey, string valueName, object value, RegistryValueKind kind) => throw new UnauthorizedAccessException("Access denied (simulated)");
        public void DeleteValue(RegistryHive hive, RegistryView view, string subKey, string valueName) => throw new UnauthorizedAccessException("Access denied (simulated)");
        public bool DeleteKeyIfEmpty(RegistryHive hive, RegistryView view, string subKey) => throw new UnauthorizedAccessException("Access denied (simulated)");
    }
}
