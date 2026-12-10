using System.Collections.ObjectModel;
using System.ComponentModel;
using System.Runtime.CompilerServices;
using System.Windows;
using Microsoft.Win32;
using WinTechOptimizer.Models;
using WinTechOptimizer.Services;

namespace WinTechOptimizer.ViewModels;

public sealed class MainViewModel : INotifyPropertyChanged
{
    private SystemDashboardInfo _dashboard = new();
    private DiagnosticsReport _diagnostics = new();
    private bool _isBusy;
    private string _statusText = "Sẵn sàng";
    private string _searchQuery = string.Empty;
    private string _taskSearchQuery = string.Empty;
    private string _serviceSearchQuery = string.Empty;
    private TweakCategory? _selectedCategory;
    private int _appliedCount;
    private int _totalTweaksCount;
    private string _logOutput = string.Empty;
    private bool _cleanupResetBase = true;
    private bool _cleanupCompactOs;
    private double _estimatedCleanupMb;
    private int _cleanupProgressPercent;
    private string _cleanupProgressText = string.Empty;
    private string _cleanupLiveLog = string.Empty;
    private string _unattendPreview = string.Empty;

    public Loc L => Loc.Instance;
    public UnattendOptions Unattend { get; } = new();

    public ObservableCollection<TweakItem> AllTweaks { get; } = [];
    public ObservableCollection<TweakItem> FilteredTweaks { get; } = [];
    public ObservableCollection<AppInstallItem> InstallItems { get; } = [];
    public ObservableCollection<AppxPackageItem> AppxPackages { get; } = [];
    public ObservableCollection<StartupEntryItem> StartupEntries { get; } = [];
    public ObservableCollection<ScheduledTaskItem> AllScheduledTasks { get; } = [];
    public ObservableCollection<ScheduledTaskItem> FilteredScheduledTasks { get; } = [];
    public ObservableCollection<WindowsServiceItem> AllServices { get; } = [];
    public ObservableCollection<WindowsServiceItem> FilteredServices { get; } = [];
    public ObservableCollection<CleanupTargetItem> CleanupTargets { get; } = [];

    public SystemDashboardInfo Dashboard { get => _dashboard; set { _dashboard = value; OnPropertyChanged(); } }
    public DiagnosticsReport Diagnostics { get => _diagnostics; set { _diagnostics = value; OnPropertyChanged(); OnPropertyChanged(nameof(HasDriverIssues)); } }
    public bool HasDriverIssues => Diagnostics.MissingDriverCount > 0;

    public bool IsBusy { get => _isBusy; set { _isBusy = value; OnPropertyChanged(); } }
    public string StatusText { get => _statusText; set { _statusText = value; OnPropertyChanged(); } }
    public string SearchQuery { get => _searchQuery; set { _searchQuery = value; OnPropertyChanged(); ApplyFilter(); } }
    public string TaskSearchQuery { get => _taskSearchQuery; set { _taskSearchQuery = value; OnPropertyChanged(); ApplyTaskFilter(); } }
    public string ServiceSearchQuery { get => _serviceSearchQuery; set { _serviceSearchQuery = value; OnPropertyChanged(); ApplyServiceFilter(); } }
    public TweakCategory? SelectedCategory { get => _selectedCategory; set { _selectedCategory = value; OnPropertyChanged(); ApplyFilter(); } }
    public int AppliedCount { get => _appliedCount; set { _appliedCount = value; OnPropertyChanged(); } }
    public int TotalTweaksCount { get => _totalTweaksCount; set { _totalTweaksCount = value; OnPropertyChanged(); } }
    public string LogOutput { get => _logOutput; set { _logOutput = value; OnPropertyChanged(); } }
    public bool CleanupResetBase { get => _cleanupResetBase; set { _cleanupResetBase = value; OnPropertyChanged(); } }
    public bool CleanupCompactOs { get => _cleanupCompactOs; set { _cleanupCompactOs = value; OnPropertyChanged(); } }
    public double EstimatedCleanupMb { get => _estimatedCleanupMb; set { _estimatedCleanupMb = value; OnPropertyChanged(); OnPropertyChanged(nameof(EstimatedCleanupText)); } }
    public string EstimatedCleanupText => EstimatedCleanupMb >= 1024 ? $"{Math.Round(EstimatedCleanupMb / 1024.0, 2)} GB" : $"{Math.Round(EstimatedCleanupMb, 1)} MB";
    public int CleanupProgressPercent { get => _cleanupProgressPercent; set { _cleanupProgressPercent = value; OnPropertyChanged(); } }
    public string CleanupProgressText { get => _cleanupProgressText; set { _cleanupProgressText = value; OnPropertyChanged(); } }
    public string CleanupLiveLog { get => _cleanupLiveLog; set { _cleanupLiveLog = value; OnPropertyChanged(); } }
    public string UnattendPreview { get => _unattendPreview; set { _unattendPreview = value; OnPropertyChanged(); } }

    public MainViewModel()
    {
        foreach (var item in TweakCatalogService.BuildCatalog())
            AllTweaks.Add(item);

        TotalTweaksCount = AllTweaks.Count;
        ApplyFilter();
        ReloadInstallerCatalog();
        RefreshUnattendPreview();
    }

    public void RefreshLanguage()
    {
        L.IsVietnamese = !L.IsVietnamese;
        foreach (var t in AllTweaks) t.NotifyLanguageChanged();
    }

    public void RefreshUnattendPreview()
    {
        UnattendPreview = UnattendGeneratorService.GenerateXml(Unattend);
    }

    public void AppendLog(string msg)
    {
        var line = $"[{DateTime.Now:HH:mm:ss}] {msg}";
        Application.Current.Dispatcher.Invoke(() =>
        {
            LogOutput = string.IsNullOrEmpty(LogOutput) ? line : $"{line}\n{LogOutput}";
        });
    }

    public async Task InitializeAsync()
    {
        IsBusy = true;
        StatusText = L.T($"Đang quét phần cứng, chẩn đoán & {TotalTweaksCount} tinh chỉnh...", $"Scanning hardware, diagnostics & {TotalTweaksCount} tweaks...");
        await Task.Run(() =>
        {
            var info = SystemInfoService.Collect();
            var diag = DiagnosticsService.RunDiagnostics();
            foreach (var t in AllTweaks) t.RefreshState();
            Application.Current.Dispatcher.Invoke(() =>
            {
                Dashboard = info;
                Diagnostics = diag;
                AppliedCount = AllTweaks.Count(t => t.IsApplied);
            });
        });
        AppendLog($"Loaded {AllTweaks.Count} tweaks ({AppliedCount} applied). Drivers with issues: {Diagnostics.MissingDriverCount}.");
        StatusText = L.T("Sẵn sàng", "Ready");
        IsBusy = false;
    }

    public void ApplyFilter()
    {
        FilteredTweaks.Clear();
        var q = SearchQuery.Trim();
        foreach (var item in AllTweaks)
        {
            if (SelectedCategory.HasValue && item.Category != SelectedCategory.Value) continue;
            if (!string.IsNullOrEmpty(q))
            {
                var match = item.TitleVi.Contains(q, StringComparison.OrdinalIgnoreCase) ||
                            item.TitleEn.Contains(q, StringComparison.OrdinalIgnoreCase) ||
                            item.DescriptionVi.Contains(q, StringComparison.OrdinalIgnoreCase) ||
                            item.Id.Contains(q, StringComparison.OrdinalIgnoreCase);
                if (!match) continue;
            }
            FilteredTweaks.Add(item);
        }
    }

    public void ApplyTaskFilter()
    {
        FilteredScheduledTasks.Clear();
        var q = TaskSearchQuery.Trim();
        foreach (var t in AllScheduledTasks)
        {
            if (!string.IsNullOrEmpty(q) &&
                !t.TaskName.Contains(q, StringComparison.OrdinalIgnoreCase) &&
                !t.TaskPath.Contains(q, StringComparison.OrdinalIgnoreCase))
                continue;
            FilteredScheduledTasks.Add(t);
        }
    }

    public void ApplyServiceFilter()
    {
        FilteredServices.Clear();
        var q = ServiceSearchQuery.Trim();
        foreach (var s in AllServices)
        {
            if (!string.IsNullOrEmpty(q) &&
                !s.DisplayName.Contains(q, StringComparison.OrdinalIgnoreCase) &&
                !s.Name.Contains(q, StringComparison.OrdinalIgnoreCase))
                continue;
            FilteredServices.Add(s);
        }
    }

    public void SelectPreset(PresetProfile? preset)
    {
        foreach (var t in AllTweaks)
            t.IsSelected = preset.HasValue && t.Presets.Contains(preset.Value);
        AppendLog(preset.HasValue ? $"Selected preset: {preset.Value}" : "Cleared tweak selection.");
    }

    public async Task RunAutoSetupAsync(PresetProfile preset)
    {
        SelectPreset(preset);
        await ApplySelectedTweaksAsync();
        await ScanCleanupAsync();
        await RunDeepCleanupAsync();
        MessageBox.Show(L.T("Đã hoàn tất 1-Click Auto-Setup chuẩn kỹ thuật viên!", "1-Click Auto-Setup completed!"), "WinTech Optimizer", MessageBoxButton.OK, MessageBoxImage.Information);
    }

    public async Task ApplySelectedTweaksAsync()
    {
        var targets = AllTweaks.Where(t => t.IsSelected).ToList();
        if (targets.Count == 0)
        {
            MessageBox.Show(L.T("Vui lòng chọn ít nhất 1 tinh chỉnh.", "Please select at least 1 tweak."), "WinTech Optimizer", MessageBoxButton.OK, MessageBoxImage.Information);
            return;
        }

        var risky = targets.Where(t => t.Risk == TweakRisk.Advanced || t.HasWarning).ToList();
        if (risky.Count > 0)
        {
            var names = string.Join("\n• ", risky.Select(r => r.DisplayTitle));
            var confirm = MessageBox.Show(
                L.T($"Bạn đang chọn {risky.Count} mục can thiệp sâu/bảo mật:\n• {names}\n\nBạn có chắc chắn muốn áp dụng các thay đổi này không?",
                    $"You selected {risky.Count} high-impact/security tweaks:\n• {names}\n\nAre you sure you want to apply them?"),
                L.T("Cảnh báo can thiệp sâu", "High-Impact Warning"),
                MessageBoxButton.YesNo,
                MessageBoxImage.Warning);
            if (confirm != MessageBoxResult.Yes) return;
        }

        IsBusy = true;
        StatusText = L.T("Đang tạo Backup Registry & Restore Point...", "Creating Registry backup & Restore Point...");
        await Task.Run(() =>
        {
            var (_, msg) = BackupService.CreateBackupBeforeOptimize();
            AppendLog(msg);

            int done = 0;
            foreach (var t in targets)
            {
                done++;
                Application.Current.Dispatcher.Invoke(() =>
                    StatusText = L.T($"Đang áp dụng ({done}/{targets.Count}): {t.DisplayTitle}", $"Applying ({done}/{targets.Count}): {t.DisplayTitle}"));
                try { t.ApplyAction(); t.RefreshState(); AppendLog($"[APPLIED] {t.Id}"); }
                catch (Exception ex) { AppendLog($"[ERROR] {t.Id}: {ex.Message}"); }
            }
        });

        AppliedCount = AllTweaks.Count(t => t.IsApplied);
        StatusText = L.T($"Hoàn tất áp dụng {targets.Count} tinh chỉnh!", $"Finished applying {targets.Count} tweaks!");
        IsBusy = false;
    }

    public async Task RevertSelectedTweaksAsync()
    {
        var targets = AllTweaks.Where(t => t.IsSelected).ToList();
        if (targets.Count == 0) return;

        IsBusy = true;
        await Task.Run(() =>
        {
            int done = 0;
            foreach (var t in targets)
            {
                done++;
                Application.Current.Dispatcher.Invoke(() =>
                    StatusText = L.T($"Đang hoàn tác ({done}/{targets.Count}): {t.DisplayTitle}", $"Reverting ({done}/{targets.Count}): {t.DisplayTitle}"));
                try { t.RevertAction(); t.RefreshState(); AppendLog($"[REVERTED] {t.Id}"); }
                catch (Exception ex) { AppendLog($"[ERROR] {t.Id}: {ex.Message}"); }
            }
        });

        AppliedCount = AllTweaks.Count(t => t.IsApplied);
        StatusText = L.T("Hoàn tất hoàn tác!", "Revert completed!");
        IsBusy = false;
    }

    public async Task ToggleSingleTweakAsync(TweakItem item, bool apply)
    {
        if (apply && (item.Risk == TweakRisk.Advanced || item.HasWarning))
        {
            var confirm = MessageBox.Show(
                $"{item.DisplayTitle}\n\n{item.DisplayWarning}\n\n{L.T("Bạn có chắc muốn bật tinh chỉnh này?", "Are you sure you want to apply this tweak?")}",
                L.T("Cảnh báo can thiệp sâu", "High-Impact Warning"),
                MessageBoxButton.YesNo,
                MessageBoxImage.Warning);
            if (confirm != MessageBoxResult.Yes)
            {
                item.RefreshState();
                return;
            }
        }

        IsBusy = true;
        StatusText = apply ? item.DisplayTitle : $"Revert: {item.DisplayTitle}";
        await Task.Run(() =>
        {
            try
            {
                if (apply) item.ApplyAction(); else item.RevertAction();
                item.RefreshState();
                AppendLog($"{(apply ? "[APPLIED]" : "[REVERTED]")} {item.Id}");
            }
            catch (Exception ex)
            {
                item.RefreshState();
                AppendLog($"[ERROR] {item.Id}: {ex.Message}");
            }
        });
        AppliedCount = AllTweaks.Count(t => t.IsApplied);
        StatusText = L.T("Sẵn sàng", "Ready");
        IsBusy = false;
    }

    // --- AppX ---
    public async Task ScanAppxAsync()
    {
        IsBusy = true;
        StatusText = L.T("Đang quét các gói AppX/UWP...", "Scanning AppX packages...");
        var list = await Task.Run(AppxScannerService.ScanInstalledApps);
        AppxPackages.Clear();
        foreach (var item in list) AppxPackages.Add(item);
        AppendLog($"Scanned {AppxPackages.Count} removable AppX packages.");
        StatusText = L.T("Sẵn sàng", "Ready");
        IsBusy = false;
    }

    public void SelectSafeAppx()
    {
        foreach (var a in AppxPackages) a.IsSelected = a.SafetyLevel == "Safe";
    }

    public async Task RemoveSelectedAppxAsync()
    {
        var targets = AppxPackages.Where(a => a.IsSelected).ToList();
        if (targets.Count == 0) return;
        IsBusy = true;
        await Task.Run(() =>
        {
            int i = 0;
            foreach (var app in targets)
            {
                i++;
                Application.Current.Dispatcher.Invoke(() => StatusText = L.T($"Đang gỡ ({i}/{targets.Count}): {app.Name}", $"Removing ({i}/{targets.Count}): {app.Name}"));
                AppxScannerService.RemovePackage(app);
                AppendLog($"[REMOVED APPX] {app.Name}");
            }
        });
        await ScanAppxAsync();
    }

    // --- Startup ---
    public async Task ScanStartupAsync()
    {
        IsBusy = true;
        StatusText = L.T("Đang quét Startup...", "Scanning Startup...");
        var list = await Task.Run(StartupManagerService.ScanStartupEntries);
        StartupEntries.Clear();
        foreach (var item in list) StartupEntries.Add(item);
        AppendLog($"Found {StartupEntries.Count} startup entries.");
        StatusText = L.T("Sẵn sàng", "Ready");
        IsBusy = false;
    }

    public void ToggleStartupItem(StartupEntryItem item, bool enable)
    {
        StartupManagerService.SetEnabled(item, enable);
        AppendLog($"[STARTUP] {item.Name} -> {(item.IsEnabled ? "Enabled" : "Disabled")}");
    }

    // --- Scheduled Tasks ---
    public async Task ScanScheduledTasksAsync()
    {
        IsBusy = true;
        StatusText = L.T("Đang quét Scheduled Tasks...", "Scanning Scheduled Tasks...");
        var list = await Task.Run(ScheduledTasksService.ScanTasks);
        AllScheduledTasks.Clear();
        foreach (var item in list) AllScheduledTasks.Add(item);
        ApplyTaskFilter();
        AppendLog($"Loaded {AllScheduledTasks.Count} scheduled tasks.");
        StatusText = L.T("Sẵn sàng", "Ready");
        IsBusy = false;
    }

    public async Task ToggleScheduledTaskAsync(ScheduledTaskItem task)
    {
        var enable = task.State.Equals("Disabled", StringComparison.OrdinalIgnoreCase);
        IsBusy = true;
        await Task.Run(() => ScheduledTasksService.SetTaskEnabled(task, enable));
        AppendLog($"[TASK] {task.FullPath} -> {task.State}");
        IsBusy = false;
    }

    // --- Services Manager ---
    public async Task ScanServicesAsync()
    {
        IsBusy = true;
        StatusText = L.T("Đang quét Windows Services...", "Scanning Windows Services...");
        var list = await Task.Run(ServicesManagerService.ScanServices);
        AllServices.Clear();
        foreach (var s in list) AllServices.Add(s);
        ApplyServiceFilter();
        AppendLog($"Loaded {AllServices.Count} Windows services.");
        StatusText = L.T("Sẵn sàng", "Ready");
        IsBusy = false;
    }

    public async Task SetServiceStartTypeAsync(WindowsServiceItem svc, string startType)
    {
        IsBusy = true;
        await Task.Run(() => ServicesManagerService.SetServiceStartType(svc, startType));
        AppendLog($"[SERVICE] {svc.Name} -> {startType}");
        IsBusy = false;
    }

    public async Task ToggleServiceRunningAsync(WindowsServiceItem svc)
    {
        IsBusy = true;
        await Task.Run(() => ServicesManagerService.ToggleStartStop(svc));
        AppendLog($"[SERVICE] {svc.Name} -> {svc.Status}");
        IsBusy = false;
    }

    // --- Installer ---
    public void ReloadInstallerCatalog()
    {
        InstallItems.Clear();
        foreach (var local in InstallerService.ScanLocalFolder()) InstallItems.Add(local);
        foreach (var online in InstallerService.BuildOnlineCatalog()) InstallItems.Add(online);
    }

    public async Task InstallSelectedAppsAsync()
    {
        var targets = InstallItems.Where(a => a.IsSelected).ToList();
        if (targets.Count == 0)
        {
            MessageBox.Show(L.T("Chưa chọn phần mềm/driver nào.", "No apps or drivers selected."), "WinTech Optimizer", MessageBoxButton.OK, MessageBoxImage.Information);
            return;
        }

        IsBusy = true;
        await Task.Run(() =>
        {
            int i = 0;
            foreach (var app in targets)
            {
                i++;
                app.Status = "Installing...";
                Application.Current.Dispatcher.Invoke(() =>
                    StatusText = L.T($"Đang cài đặt ({i}/{targets.Count}): {app.Name}", $"Installing ({i}/{targets.Count}): {app.Name}"));
                var (ok, msg) = InstallerService.InstallItem(app);
                app.Status = ok ? "Installed" : "Failed";
                AppendLog($"[{(ok ? "OK" : "FAIL")}] {app.Name}: {msg}");
            }
        });
        StatusText = L.T("Hoàn tất cài đặt phần mềm!", "Installation finished!");
        IsBusy = false;
    }

    public async Task InstallOfflineNetworkDriversAsync()
    {
        IsBusy = true;
        StatusText = L.T("Đang cài đặt Driver Mạng Offline (LAN + Wi-Fi)...", "Installing Offline Network Drivers (LAN + Wi-Fi)...");
        var (ok, msg) = await Task.Run(InstallerService.InstallOfflineNetworkDrivers);
        AppendLog($"[NET DRIVER] {msg}");
        StatusText = msg;
        IsBusy = false;
        MessageBox.Show(msg, "Network Driver Offline", MessageBoxButton.OK, ok ? MessageBoxImage.Information : MessageBoxImage.Warning);
    }

    // --- Disk Cleanup ---
    public async Task ScanCleanupAsync()
    {
        IsBusy = true;
        StatusText = L.T("Đang quét ước lượng dung lượng rác...", "Scanning junk & cache sizes...");
        var list = await Task.Run(DiskCleanupService.ScanCleanupTargets);
        CleanupTargets.Clear();
        foreach (var t in list) CleanupTargets.Add(t);
        EstimatedCleanupMb = CleanupTargets.Where(c => c.IsSelected).Sum(c => c.SizeMb);
        StatusText = L.T("Quét hoàn tất", "Scan complete");
        IsBusy = false;
    }

    public async Task RunDeepCleanupAsync()
    {
        if (CleanupCompactOs)
        {
            var confirm = MessageBox.Show(
                L.T("CompactOS sẽ nén các file hệ thống Windows để tiết kiệm 2-4 GB, quá trình chạy mất vài phút. Bạn có muốn tiếp tục?",
                    "CompactOS compresses Windows system files to save 2-4 GB and takes several minutes. Continue?"),
                "CompactOS",
                MessageBoxButton.YesNo,
                MessageBoxImage.Warning);
            if (confirm != MessageBoxResult.Yes) return;
        }

        if (CleanupTargets.Count == 0) await ScanCleanupAsync();
        IsBusy = true;
        CleanupProgressPercent = 0;
        CleanupProgressText = L.T("Đang khởi tạo tiến trình dọn dẹp...", "Initializing cleanup...");
        CleanupLiveLog = string.Empty;
        StatusText = CleanupProgressText;

        var (freed, report) = await Task.Run(() =>
            DiskCleanupService.RunSelectedCleanup(CleanupTargets, CleanupResetBase, CleanupCompactOs, (pct, msg) =>
            {
                Application.Current.Dispatcher.Invoke(() =>
                {
                    CleanupProgressPercent = pct;
                    CleanupProgressText = msg;
                    StatusText = msg;
                    CleanupLiveLog = string.IsNullOrEmpty(CleanupLiveLog) ? msg : $"{CleanupLiveLog}\n{msg}";
                });
            }));

        AppendLog($"Cleanup finished. Freed ~{freed} MB.\n{report}");
        Dashboard = await Task.Run(SystemInfoService.Collect);
        await ScanCleanupAsync();
        StatusText = L.T($"Đã giải phóng thêm ~{freed} MB trên ổ C!", $"Freed ~{freed} MB on C:!");
        IsBusy = false;
    }

    // --- Export / Import ---
    public void ExportConfig()
    {
        var dlg = new SaveFileDialog { Filter = "JSON Profile (*.json)|*.json", FileName = $"WinTechProfile_{DateTime.Now:yyyyMMdd}.json" };
        if (dlg.ShowDialog() == true)
        {
            ProfileService.ExportProfile(dlg.FileName, "Custom", AllTweaks, InstallItems);
            AppendLog($"Exported profile to {dlg.FileName}");
        }
    }

    public void ImportConfig()
    {
        var dlg = new OpenFileDialog { Filter = "JSON Profile (*.json)|*.json" };
        if (dlg.ShowDialog() != true) return;
        var profile = ProfileService.ImportProfile(dlg.FileName);
        if (profile is null) return;

        foreach (var t in AllTweaks) t.IsSelected = profile.EnabledTweakIds.Contains(t.Id);
        foreach (var a in InstallItems) a.IsSelected = profile.SelectedAppIds.Contains(a.Id);
        AppendLog($"Imported profile '{profile.ProfileName}' ({profile.EnabledTweakIds.Count} tweaks, {profile.SelectedAppIds.Count} apps).");
    }

    public event PropertyChangedEventHandler? PropertyChanged;
    private void OnPropertyChanged([CallerMemberName] string? name = null) =>
        PropertyChanged?.Invoke(this, new PropertyChangedEventArgs(name));
}
