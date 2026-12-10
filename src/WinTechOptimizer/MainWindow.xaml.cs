using System.Windows;
using System.Windows.Controls;
using WinTechOptimizer.Models;
using WinTechOptimizer.Services;
using WinTechOptimizer.ViewModels;
using WinTechOptimizer.Views;

namespace WinTechOptimizer;

public partial class MainWindow : Window
{
    public MainViewModel VM { get; } = new();

    public MainWindow()
    {
        InitializeComponent();
        DataContext = VM;
        Loaded += async (_, _) => await VM.InitializeAsync();
    }

    private async void Nav_Click(object sender, RoutedEventArgs e)
    {
        if (sender is not Button btn || btn.Tag is not string tag) return;
        PanelDashboard.Visibility = tag == "0" ? Visibility.Visible : Visibility.Collapsed;
        PanelTweaks.Visibility = tag == "1" ? Visibility.Visible : Visibility.Collapsed;
        PanelInstaller.Visibility = tag == "2" ? Visibility.Visible : Visibility.Collapsed;
        PanelCleanup.Visibility = tag == "3" ? Visibility.Visible : Visibility.Collapsed;
        PanelTools.Visibility = tag == "4" ? Visibility.Visible : Visibility.Collapsed;
        PanelAppx.Visibility = tag == "5" ? Visibility.Visible : Visibility.Collapsed;
        PanelStartup.Visibility = tag == "6" ? Visibility.Visible : Visibility.Collapsed;
        PanelTasks.Visibility = tag == "7" ? Visibility.Visible : Visibility.Collapsed;
        PanelServices.Visibility = tag == "8" ? Visibility.Visible : Visibility.Collapsed;
        PanelUnattend.Visibility = tag == "9" ? Visibility.Visible : Visibility.Collapsed;

        var navButtons = new[] { BtnNavDashboard, BtnNavTweaks, BtnNavAppx, BtnNavStartup, BtnNavTasks, BtnNavServices, BtnNavInstaller, BtnNavCleanup, BtnNavUnattend, BtnNavTools };
        var activeStyle = (Style)FindResource("NavBtnActive");
        var normalStyle = (Style)FindResource("NavBtn");
        foreach (var nav in navButtons)
            nav.Style = ReferenceEquals(nav, btn) ? activeStyle : normalStyle;

        if (tag == "1") VM.RefreshWatchedSoftwareStatus();
        else if (tag == "4" && VM.NetworkAdapters.Count == 0) await VM.RefreshNetworkAdaptersAsync();
        else if (tag == "5" && VM.AppxPackages.Count == 0) await VM.ScanAppxAsync();
        else if (tag == "6" && VM.StartupEntries.Count == 0) await VM.ScanStartupAsync();
        else if (tag == "7" && VM.AllScheduledTasks.Count == 0) await VM.ScanScheduledTasksAsync();
        else if (tag == "8" && VM.AllServices.Count == 0) await VM.ScanServicesAsync();
        else if (tag == "3" && VM.CleanupTargets.Count == 0) await VM.ScanCleanupAsync();
    }

    private async void RefreshDashboard_Click(object sender, RoutedEventArgs e) => await VM.InitializeAsync();

    private async void AutoSetup_Click(object sender, RoutedEventArgs e)
    {
        if (sender is not Button { Tag: string tag }) return;
        var preset = tag == "Gaming" ? PresetProfile.GamingPerformance : PresetProfile.OfficeSafe;
        await VM.RunAutoSetupAsync(preset);
    }

    private void CatFilter_Click(object sender, RoutedEventArgs e)
    {
        if (sender is not Button btn || btn.Tag is not string tag) return;
        VM.SelectedCategory = tag == "All" ? null : Enum.Parse<TweakCategory>(tag);
    }

    private void Preset_Click(object sender, RoutedEventArgs e)
    {
        if (sender is not Button btn || btn.Tag is not string tag) return;
        PresetProfile? preset = tag switch
        {
            "Office" => PresetProfile.OfficeSafe,
            "Gaming" => PresetProfile.GamingPerformance,
            "Max" => PresetProfile.MaximumLite,
            _ => null
        };
        VM.SelectedCustomPreset = null;
        VM.SelectPreset(preset);
    }

    private void CustomPreset_SelectionChanged(object sender, SelectionChangedEventArgs e)
    {
        if (VM.SelectedCustomPreset is { } preset)
            VM.ApplyCustomPreset(preset);
    }

    private void SaveCustomPreset_Click(object sender, RoutedEventArgs e)
    {
        int count = VM.AllTweaks.Count(t => t.IsSelected);
        var dlg = new PresetEditorDialog("Custom Preset", count) { Owner = this };
        if (dlg.ShowDialog() == true)
            VM.SaveCustomPreset(dlg.PresetName);
    }

    private void UpdateCustomPreset_Click(object sender, RoutedEventArgs e)
    {
        if (VM.SelectedCustomPreset is not { } preset) return;
        int count = VM.AllTweaks.Count(t => t.IsSelected);
        var dlg = new PresetEditorDialog(preset.Name, count) { Owner = this };
        if (dlg.ShowDialog() == true)
            VM.UpdateCustomPreset(preset, dlg.PresetName);
    }

    private void DeleteCustomPreset_Click(object sender, RoutedEventArgs e)
    {
        if (VM.SelectedCustomPreset is { } preset)
            VM.DeleteCustomPreset(preset);
    }

    private async void ApplySelected_Click(object sender, RoutedEventArgs e) => await VM.ApplySelectedTweaksAsync();
    private async void RevertSelected_Click(object sender, RoutedEventArgs e) => await VM.RevertSelectedTweaksAsync();

    private async void ToggleSwitchTweak_Click(object sender, RoutedEventArgs e)
    {
        if (sender is CheckBox { Tag: TweakItem item })
        {
            if (VM.IsBusy)
            {
                item.RefreshState();
                return;
            }
            await VM.ToggleSingleTweakAsync(item, !item.IsApplied);
        }
    }

    private async void ScanAppx_Click(object sender, RoutedEventArgs e) => await VM.ScanAppxAsync();
    private void SelectSafeAppx_Click(object sender, RoutedEventArgs e) => VM.SelectSafeAppx();
    private async void RemoveAppx_Click(object sender, RoutedEventArgs e) => await VM.RemoveSelectedAppxAsync();

    private async void ScanStartup_Click(object sender, RoutedEventArgs e) => await VM.ScanStartupAsync();
    private void ToggleStartup_Click(object sender, RoutedEventArgs e)
    {
        if (sender is CheckBox { Tag: StartupEntryItem item })
            VM.ToggleStartupItem(item, !item.IsEnabled);
    }

    private async void ScanTasks_Click(object sender, RoutedEventArgs e) => await VM.ScanScheduledTasksAsync();
    private async void ToggleTask_Click(object sender, RoutedEventArgs e)
    {
        if (sender is Button { Tag: ScheduledTaskItem task })
            await VM.ToggleScheduledTaskAsync(task);
    }

    private async void ScanServices_Click(object sender, RoutedEventArgs e) => await VM.ScanServicesAsync();
    private async void SvcToggleRun_Click(object sender, RoutedEventArgs e)
    {
        if (sender is Button { Tag: WindowsServiceItem svc })
            await VM.ToggleServiceRunningAsync(svc);
    }
    private async void SvcSetType_Click(object sender, RoutedEventArgs e)
    {
        if (sender is Button { Tag: string startType, CommandParameter: WindowsServiceItem svc })
            await VM.SetServiceStartTypeAsync(svc, startType);
    }

    private void RescanUsb_Click(object sender, RoutedEventArgs e)
    {
        VM.ReloadInstallerCatalog();
        VM.AppendLog("Rescanned Apps/ and Drivers/ folders.");
    }

    private async void InstallSelected_Click(object sender, RoutedEventArgs e) => await VM.InstallSelectedAppsAsync();
    private async void InstallNetDrivers_Click(object sender, RoutedEventArgs e) => await VM.InstallOfflineNetworkDriversAsync();
    private async void ScanCleanup_Click(object sender, RoutedEventArgs e) => await VM.ScanCleanupAsync();
    private async void RunCleanup_Click(object sender, RoutedEventArgs e) => await VM.RunDeepCleanupAsync();

    private void UnattendOption_Click(object sender, RoutedEventArgs e) => VM.RefreshUnattendPreview();
    private void UnattendText_Changed(object sender, TextChangedEventArgs e) => VM.RefreshUnattendPreview();
    private void UnattendPassword_Changed(object sender, RoutedEventArgs e)
    {
        if (sender is PasswordBox pb)
        {
            VM.Unattend.LocalPassword = pb.Password;
            VM.RefreshUnattendPreview();
        }
    }

    private void ExportUnattend_Click(object sender, RoutedEventArgs e) => VM.ExportUnattend();

    private async void RefreshAdapters_Click(object sender, RoutedEventArgs e) => await VM.RefreshNetworkAdaptersAsync();

    private async void SetDns_Click(object sender, RoutedEventArgs e)
    {
        if (sender is Button { Tag: string tag })
            await VM.SetDnsForSelectedAdaptersAsync(tag);
    }

    private async void RestoreDns_Click(object sender, RoutedEventArgs e) => await VM.RestoreOriginalDnsAsync();
    private async void ToolSfc_Click(object sender, RoutedEventArgs e) => await VM.RunSfcScanAsync();
    private async void ToolDism_Click(object sender, RoutedEventArgs e) => await VM.RunDismRestoreHealthAsync();
    private async void ToolBackup_Click(object sender, RoutedEventArgs e) => await VM.RunManualBackupAsync();

    private async void ToolNetReset_Click(object sender, RoutedEventArgs e) => await VM.RunNetResetAsync();

    private void LaunchTool_Click(object sender, RoutedEventArgs e)
    {
        if (sender is Button { Tag: string cmd })
            QuickToolsService.LaunchTool(cmd);
    }

    private void OpenChangelog_Click(object sender, RoutedEventArgs e)
    {
        var win = new ChangelogWindow { Owner = this };
        win.ShowDialog();
    }

    private void ExportBtn_Click(object sender, RoutedEventArgs e) => VM.ExportConfig();
    private void ImportBtn_Click(object sender, RoutedEventArgs e) => VM.ImportConfig();
    private void RestartExplorerBtn_Click(object sender, RoutedEventArgs e) => SystemCommandHelper.RestartExplorer();
    private void LangBtn_Click(object sender, RoutedEventArgs e) => VM.RefreshLanguage();

    private void ThemeBtn_Click(object sender, RoutedEventArgs e)
    {
        var nextDark = !ThemeService.IsDark;
        ThemeService.ApplyTheme(nextDark);
        BtnTheme.Content = nextDark ? "☀" : "🌙";
    }

    private void ToggleLogs_Click(object sender, RoutedEventArgs e)
    {
        LogDrawer.Visibility = LogDrawer.Visibility == Visibility.Visible ? Visibility.Collapsed : Visibility.Visible;
    }
}
