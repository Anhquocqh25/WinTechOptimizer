using System.Collections.ObjectModel;
using System.ComponentModel;
using System.Runtime.CompilerServices;
using WinTechOptimizer.Models;
using WinTechOptimizer.Services;

namespace WinTechOptimizer.ViewModels;

public sealed class SelectableNetworkAdapter : INotifyPropertyChanged
{
    private bool _isSelected;

    public NetworkAdapterInfo Adapter { get; }
    public int InterfaceIndex => Adapter.InterfaceIndex;
    public string Name => Adapter.Name;
    public string InterfaceDescription => Adapter.InterfaceDescription;
    public string Status => Adapter.Status;
    public bool IsVirtual => Adapter.IsVirtual;
    public string DnsSummary => Adapter.CurrentDnsServers.Length > 0
        ? string.Join(", ", Adapter.CurrentDnsServers)
        : "DHCP";
    public string DisplayLabel => $"{Adapter.Name}{(Adapter.IsVirtual ? " [Virtual]" : "")} ({Adapter.Status}) — DNS: {DnsSummary}";

    public bool IsSelected
    {
        get => _isSelected;
        set { _isSelected = value; OnPropertyChanged(); }
    }

    public SelectableNetworkAdapter(NetworkAdapterInfo adapter, bool isSelected)
    {
        Adapter = adapter;
        _isSelected = isSelected;
    }

    public event PropertyChangedEventHandler? PropertyChanged;
    private void OnPropertyChanged([CallerMemberName] string? name = null) =>
        PropertyChanged?.Invoke(this, new PropertyChangedEventArgs(name));
}

public sealed class MainViewModel : INotifyPropertyChanged
{
    private readonly IRegistryAccessor _registry;
    private readonly ICommandRunner _commandRunner;
    private readonly ISystemEnvironment _environment;
    private readonly IBackupService _backupService;
    private readonly IDialogService _dialogService;
    private readonly IAppDispatcher _dispatcher;
    private readonly string? _customPresetsPath;

    private readonly DiskCleanupService _diskCleanupService;
    private readonly DnsService _dnsService;
    private readonly AppxScannerService _appxService;
    private readonly StartupManagerService _startupService;
    private readonly InstallerService _installerService;
    private readonly QuickToolsService _quickToolsService;
    private readonly ServicesManagerService _servicesManager;
    private readonly ScheduledTasksService _scheduledTasksManager;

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
    private bool _cleanupResetBase = false;
    private bool _cleanupCompactOs;
    private double _estimatedCleanupMb;
    private int _cleanupProgressPercent;
    private string _cleanupProgressText = string.Empty;
    private string _cleanupLiveLog = string.Empty;
    private string _unattendPreview = string.Empty;
    private AppxRemovalScope _selectedAppxScope = AppxRemovalScope.CurrentUserOnly;
    private CustomPreset? _selectedCustomPreset;

    public Loc L => Loc.Instance;
    public UnattendOptions Unattend { get; } = new();
    public string WindowTitle => VersionService.GetWindowTitle();
    public string AppVersionDisplay => VersionService.GetVersionDisplay();
    public string AppVersionBadgeText => $"{VersionService.GetVersionDisplay()} • {L.ChangelogButton}";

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
    public ObservableCollection<SelectableNetworkAdapter> NetworkAdapters { get; } = [];
    public ObservableCollection<CustomPreset> CustomPresets { get; } = [];

    public SystemDashboardInfo Dashboard { get => _dashboard; set { _dashboard = value; OnPropertyChanged(); } }
    public DiagnosticsReport Diagnostics { get => _diagnostics; set { _diagnostics = value; OnPropertyChanged(); OnPropertyChanged(nameof(HasDriverIssues)); } }
    public bool HasDriverIssues => Diagnostics.MissingDriverCount > 0;

    public bool IsBusy
    {
        get => _isBusy;
        set
        {
            if (_isBusy == value) return;
            _isBusy = value;
            OnPropertyChanged();
            OnPropertyChanged(nameof(IsNotBusy));
        }
    }
    public bool IsNotBusy => !IsBusy;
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

    public AppxRemovalScope SelectedAppxScope
    {
        get => _selectedAppxScope;
        set { _selectedAppxScope = value; OnPropertyChanged(); }
    }

    public CustomPreset? SelectedCustomPreset
    {
        get => _selectedCustomPreset;
        set { _selectedCustomPreset = value; OnPropertyChanged(); }
    }

    public MainViewModel()
        : this(
            registry: null,
            commandRunner: null,
            environment: null,
            backupService: null,
            dialogService: null,
            dispatcher: null,
            customPresetsPath: null,
            autoLoadData: true)
    {
    }

    public MainViewModel(
        IRegistryAccessor? registry = null,
        ICommandRunner? commandRunner = null,
        ISystemEnvironment? environment = null,
        IBackupService? backupService = null,
        IDialogService? dialogService = null,
        IAppDispatcher? dispatcher = null,
        string? customPresetsPath = null,
        bool autoLoadData = true)
    {
        _registry = registry ?? SystemCommandHelper.Registry;
        _commandRunner = commandRunner ?? SystemCommandHelper.CommandRunner;
        _environment = environment ?? SystemCommandHelper.Environment;
        _backupService = backupService ?? SystemCommandHelper.Backup ?? BackupService.Instance;
        _dialogService = dialogService ?? new WpfDialogService();
        _dispatcher = dispatcher ?? new WpfDispatcher();
        _customPresetsPath = customPresetsPath;

        if (registry is not null) SystemCommandHelper.Registry = registry;
        if (commandRunner is not null) SystemCommandHelper.CommandRunner = commandRunner;
        if (environment is not null) SystemCommandHelper.Environment = environment;
        if (backupService is not null) SystemCommandHelper.Backup = backupService;

        _diskCleanupService = new DiskCleanupService(_commandRunner, _environment);
        _dnsService = new DnsService(_commandRunner, _backupService);
        _appxService = new AppxScannerService(_commandRunner);
        _startupService = new StartupManagerService(_registry, _environment);
        _installerService = new InstallerService(_commandRunner, _environment);
        _quickToolsService = new QuickToolsService(_commandRunner);
        _servicesManager = new ServicesManagerService(_registry, _commandRunner, _backupService);
        _scheduledTasksManager = new ScheduledTasksService(_commandRunner, _backupService);

        var drive = _environment.GetSystemDriveLetter();
        _dashboard = new SystemDashboardInfo
        {
            SystemDriveLetter = string.IsNullOrWhiteSpace(drive) ? "C" : drive
        };

        foreach (var item in TweakCatalogService.BuildCatalog())
            AllTweaks.Add(item);

        TotalTweaksCount = AllTweaks.Count;
        ApplyFilter();
        LoadCustomPresets();
        RefreshUnattendPreview();

        if (autoLoadData)
            ReloadInstallerCatalog();
    }

    public void RefreshLanguage()
    {
        L.IsVietnamese = !L.IsVietnamese;
        foreach (var t in AllTweaks) t.NotifyLanguageChanged();
        OnPropertyChanged(nameof(AppVersionBadgeText));
    }

    public void RefreshUnattendPreview()
    {
        UnattendPreview = UnattendGeneratorService.GenerateXml(Unattend);
    }

    public void AppendLog(string msg)
    {
        var line = $"[{DateTime.Now:HH:mm:ss}] {msg}";
        _dispatcher.Invoke(() =>
        {
            LogOutput = string.IsNullOrEmpty(LogOutput) ? line : $"{line}\n{LogOutput}";
        });
    }

    public async Task InitializeAsync()
    {
        if (IsBusy) return;
        IsBusy = true;
        StatusText = L.T(
            $"Đang quét phần cứng, chẩn đoán & {TotalTweaksCount} tinh chỉnh...",
            $"Scanning hardware, diagnostics & {TotalTweaksCount} tweaks...");

        try
        {
            await Task.Run(() =>
            {
                var info = SystemInfoService.Collect();
                var diag = DiagnosticsService.RunDiagnostics();
                var caps = _environment.GetSystemCapabilities();
                var running = _environment.GetRunningProcessNames();
                FeatureCompatibilityService.RefreshCatalogCompatibility(AllTweaks, caps, running);

                foreach (var t in AllTweaks)
                    t.RefreshState();

                var adapters = _dnsService.GetAdapters();

                _dispatcher.Invoke(() =>
                {
                    Dashboard = info;
                    Diagnostics = diag;
                    AppliedCount = AllTweaks.Count(t => t.IsApplied);
                    PopulateNetworkAdapters(adapters);
                });
            }).ConfigureAwait(false);

            AppendLog($"Loaded {AllTweaks.Count} tweaks ({AppliedCount} applied). OS Drive: {Dashboard.SystemDriveLetter}:\\ | Drivers with issues: {Diagnostics.MissingDriverCount}.");
            StatusText = L.T("Sẵn sàng", "Ready");
        }
        finally
        {
            _dispatcher.Invoke(() => IsBusy = false);
        }
    }

    public void RefreshCompatibilityAndWatchedSoftware()
    {
        var caps = _environment.GetSystemCapabilities();
        var running = _environment.GetRunningProcessNames();
        FeatureCompatibilityService.RefreshCatalogCompatibility(AllTweaks, caps, running);
    }

    public void RefreshWatchedSoftwareStatus()
    {
        var running = new HashSet<string>(_environment.GetRunningProcessNames(), StringComparer.OrdinalIgnoreCase);
        foreach (var t in AllTweaks)
        {
            t.IsWatchedSoftwareRunning = t.WatchedProcessNames.Length > 0 &&
                                         t.WatchedProcessNames.Any(p => running.Contains(p));
        }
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
                            item.DescriptionEn.Contains(q, StringComparison.OrdinalIgnoreCase) ||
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

    // --- Custom Presets CRUD ---
    public void LoadCustomPresets()
    {
        var loaded = ProfileService.LoadCustomPresets(_customPresetsPath);
        _dispatcher.Invoke(() =>
        {
            CustomPresets.Clear();
            foreach (var p in loaded) CustomPresets.Add(p);
        });
    }

    public CustomPreset SaveCustomPreset(string name)
    {
        var ids = AllTweaks.Where(t => t.IsSelected).Select(t => t.Id).ToList();
        var saved = ProfileService.SaveCustomPreset(name, ids, existingId: null, customPresetsPath: _customPresetsPath);
        LoadCustomPresets();
        SelectedCustomPreset = CustomPresets.FirstOrDefault(p => p.Id == saved.Id);
        AppendLog($"Saved custom preset '{saved.Name}' ({saved.TweakIds.Count} tweaks).");
        return saved;
    }

    public CustomPreset UpdateCustomPreset(CustomPreset preset, string? newName = null)
    {
        ArgumentNullException.ThrowIfNull(preset);
        var ids = AllTweaks.Where(t => t.IsSelected).Select(t => t.Id).ToList();
        var updated = ProfileService.SaveCustomPreset(newName ?? preset.Name, ids, existingId: preset.Id, customPresetsPath: _customPresetsPath);
        LoadCustomPresets();
        SelectedCustomPreset = CustomPresets.FirstOrDefault(p => p.Id == updated.Id);
        AppendLog($"Updated custom preset '{updated.Name}' ({updated.TweakIds.Count} tweaks).");
        return updated;
    }

    public bool DeleteCustomPreset(CustomPreset preset)
    {
        ArgumentNullException.ThrowIfNull(preset);
        var ok = ProfileService.DeleteCustomPreset(preset.Id, _customPresetsPath);
        if (ok)
        {
            LoadCustomPresets();
            if (SelectedCustomPreset?.Id == preset.Id) SelectedCustomPreset = null;
            AppendLog($"Deleted custom preset '{preset.Name}'.");
        }
        return ok;
    }

    public void ApplyCustomPreset(CustomPreset preset)
    {
        ArgumentNullException.ThrowIfNull(preset);
        var set = new HashSet<string>(preset.TweakIds, StringComparer.OrdinalIgnoreCase);
        foreach (var t in AllTweaks)
            t.IsSelected = set.Contains(t.Id);
        AppendLog($"Applied custom preset '{preset.Name}' ({preset.TweakIds.Count} tweaks selected).");
    }

    // --- Auto-Setup & Tweaks ---
    public async Task RunAutoSetupAsync(PresetProfile preset)
    {
        if (IsBusy) return;

        RefreshCompatibilityAndWatchedSoftware();
        if (NetworkAdapters.Count == 0)
            await RefreshNetworkAdaptersAsync();

        var presetTweaks = AllTweaks.Where(t => t.Presets.Contains(preset)).ToList();
        var caps = _environment.GetSystemCapabilities();
        var context = new AutoSetupConfigContext(
            Preset: preset,
            SelectedTweaks: presetTweaks,
            AvailableAdapters: NetworkAdapters.Select(a => a.Adapter).ToList(),
            SystemDriveLetter: caps.SystemDriveLetter,
            HasHighImpactTweaks: presetTweaks.Any(t => t.Risk == TweakRisk.Advanced || t.HasWarning));

        var config = _dialogService.ShowAutoSetupDialog(context);
        if (config is null || !config.Confirmed)
        {
            var cancelledMsg = L.T("Đã hủy Auto-Setup", "Auto-Setup cancelled");
            AppendLog(cancelledMsg);
            StatusText = cancelledMsg;
            return;
        }

        SelectedAppxScope = config.AppxScope;
        SelectPreset(preset);

        ExecutionStatus applyStatus = ExecutionStatus.Success;
        OperationResult? dnsResult = null;
        ExecutionStatus cleanupStatus = ExecutionStatus.Success;

        IsBusy = true;
        try
        {
            applyStatus = await ApplySelectedTweaksCoreAsync(manageBusy: false);
            if (applyStatus == ExecutionStatus.Cancelled)
            {
                var cancelledMsg = L.T("Đã hủy Auto-Setup", "Auto-Setup cancelled");
                AppendLog(cancelledMsg);
                StatusText = cancelledMsg;
                return;
            }

            if (config.ApplyDns && config.SelectedAdapterIndices.Count > 0 && !string.IsNullOrWhiteSpace(config.DnsPresetTag))
            {
                dnsResult = await SetDnsForAdaptersCoreAsync(config.DnsPresetTag, config.SelectedAdapterIndices, manageBusy: false);
            }

            if (config.RunCleanup)
            {
                await ScanCleanupCoreAsync(manageBusy: false);
                var winOldTarget = CleanupTargets.FirstOrDefault(c => c.Id == "windows_old");
                if (winOldTarget is not null)
                    winOldTarget.IsSelected = config.IncludeWindowsOld;

                CleanupResetBase = config.IncludeResetBase;
                CleanupCompactOs = false;
                cleanupStatus = await RunDeepCleanupCoreAsync(
                    preConfirmedOptIn: config.IncludeWindowsOld || config.IncludeResetBase,
                    manageBusy: false);
            }
        }
        finally
        {
            _dispatcher.Invoke(() => IsBusy = false);
        }

        bool anyFailed = applyStatus == ExecutionStatus.Failed ||
                         dnsResult?.Status == ExecutionStatus.Failed ||
                         cleanupStatus == ExecutionStatus.Failed;
        bool anyReboot = applyStatus == ExecutionStatus.RebootRequired ||
                         dnsResult?.Status == ExecutionStatus.RebootRequired ||
                         cleanupStatus == ExecutionStatus.RebootRequired;

        if (anyFailed)
        {
            _dialogService.ShowInfo(
                "WinTech Optimizer",
                L.T("Auto-Setup hoàn tất nhưng có một số lỗi (vui lòng kiểm tra Logs).",
                    "Auto-Setup finished with some errors (please check Logs)."),
                isWarning: true);
        }
        else if (anyReboot)
        {
            _dialogService.ShowInfo(
                "WinTech Optimizer",
                L.T("Đã hoàn tất Auto-Setup! Cần khởi động lại máy để áp dụng đầy đủ thay đổi.",
                    "Auto-Setup completed! Please reboot to finish applying all changes."));
        }
        else
        {
            _dialogService.ShowInfo(
                "WinTech Optimizer",
                L.T("Đã hoàn tất 1-Click Auto-Setup chuẩn kỹ thuật viên!", "1-Click Auto-Setup completed!"));
        }
    }

    public async Task<ExecutionStatus> ApplySelectedTweaksAsync()
    {
        if (IsBusy) return ExecutionStatus.Skipped;
        return await ApplySelectedTweaksCoreAsync(manageBusy: true);
    }

    private async Task<ExecutionStatus> ApplySelectedTweaksCoreAsync(bool manageBusy)
    {
        var targets = AllTweaks.Where(t => t.IsSelected).ToList();
        if (targets.Count == 0)
        {
            _dialogService.ShowInfo(
                "WinTech Optimizer",
                L.T("Vui lòng chọn ít nhất 1 tinh chỉnh.", "Please select at least 1 tweak."));
            return ExecutionStatus.Skipped;
        }

        RefreshCompatibilityAndWatchedSoftware();

        var risky = targets
            .Where(t => t.IsCompatible && (t.Risk == TweakRisk.Advanced || t.HasWarning))
            .ToList();
        if (risky.Count > 0)
        {
            var names = string.Join("\n• ", risky.Select(r => r.DisplayTitle));
            var confirm = _dialogService.Confirm(
                L.T("Cảnh báo can thiệp sâu", "High-Impact Warning"),
                L.T($"Bạn đang chọn {risky.Count} mục can thiệp sâu/bảo mật:\n• {names}\n\nBạn có chắc chắn muốn áp dụng các thay đổi này không?",
                    $"You selected {risky.Count} high-impact/security tweaks:\n• {names}\n\nAre you sure you want to apply them?"),
                isWarning: true);
            if (!confirm)
            {
                StatusText = L.T("Đã hủy áp dụng tinh chỉnh", "Tweak apply cancelled");
                AppendLog("Cancelled applying tweaks.");
                return ExecutionStatus.Cancelled;
            }
        }

        if (manageBusy) IsBusy = true;
        StatusText = L.T("Đang chụp Backup 5 miền trước khi áp dụng...", "Capturing 5-domain pre-change backup...");

        int applied = 0, skipped = 0, failed = 0, rebootRequired = 0;
        var ctx = BuildExecutionContext();

        try
        {
            await Task.Run(() =>
            {
                var session = _backupService.CreateSession("Batch");

                int done = 0;
                foreach (var t in targets)
                {
                    done++;
                    _dispatcher.Invoke(() =>
                        StatusText = L.T($"Đang áp dụng ({done}/{targets.Count}): {t.DisplayTitle}", $"Applying ({done}/{targets.Count}): {t.DisplayTitle}"));

                    if (t.Compatibility.Status == CompatibilityStatus.Unsupported)
                    {
                        t.LastStatus = ExecutionStatus.Skipped;
                        t.StatusMessage = t.Compatibility.DisplayReason;
                        skipped++;
                        AppendLog($"[SKIPPED] {t.Id}: {t.Compatibility.DisplayReason}");
                        continue;
                    }

                    try
                    {
                        if (t.BackupTargets.Count > 0)
                            _backupService.CapturePreChangeSnapshot(session, t.Id, t.BackupTargets);

                        var res = ExecuteApply(t, ctx);
                        t.LastStatus = res.Status;
                        t.StatusMessage = res.Message;
                        t.RefreshState();

                        if (res.Status == ExecutionStatus.RebootRequired)
                        {
                            rebootRequired++;
                            applied++;
                            AppendLog($"[REBOOT REQUIRED] {t.Id}: {res.Message}");
                        }
                        else if (res.Status == ExecutionStatus.Success)
                        {
                            applied++;
                            AppendLog($"[APPLIED] {t.Id}");
                        }
                        else if (res.Status == ExecutionStatus.Skipped)
                        {
                            skipped++;
                            AppendLog($"[SKIPPED] {t.Id}: {res.Message}");
                        }
                        else
                        {
                            failed++;
                            AppendLog($"[FAILED] {t.Id}: {res.Message}");
                        }
                    }
                    catch (Exception ex)
                    {
                        failed++;
                        t.LastStatus = ExecutionStatus.Failed;
                        t.StatusMessage = ex.Message;
                        t.RefreshState();
                        AppendLog($"[ERROR] {t.Id}: {ex.Message}");
                    }
                }

                _backupService.SaveSession(session);
            }).ConfigureAwait(false);
        }
        finally
        {
            _dispatcher.Invoke(() =>
            {
                AppliedCount = AllTweaks.Count(t => t.IsApplied);
                StatusText = failed > 0
                    ? L.T($"Áp dụng xong ({applied} thành công, {failed} lỗi, {skipped} bỏ qua).", $"Finished ({applied} applied, {failed} failed, {skipped} skipped).")
                    : rebootRequired > 0
                        ? L.T($"Hoàn tất {applied} tinh chỉnh (cần khởi động lại).", $"Applied {applied} tweaks (reboot required).")
                        : L.T($"Hoàn tất áp dụng {applied} tinh chỉnh!", $"Finished applying {applied} tweaks!");
                if (manageBusy) IsBusy = false;
            });
        }

        if (failed > 0) return ExecutionStatus.Failed;
        if (rebootRequired > 0) return ExecutionStatus.RebootRequired;
        if (applied == 0 && skipped > 0) return ExecutionStatus.Skipped;
        return ExecutionStatus.Success;
    }

    public async Task RevertSelectedTweaksAsync()
    {
        if (IsBusy) return;
        var targets = AllTweaks.Where(t => t.IsSelected).ToList();
        if (targets.Count == 0) return;

        IsBusy = true;
        var ctx = BuildExecutionContext();
        int failed = 0, rebootRequired = 0;

        try
        {
            await Task.Run(() =>
            {
                int done = 0;
                foreach (var t in targets)
                {
                    done++;
                    _dispatcher.Invoke(() =>
                        StatusText = L.T($"Đang hoàn tác ({done}/{targets.Count}): {t.DisplayTitle}", $"Reverting ({done}/{targets.Count}): {t.DisplayTitle}"));
                    try
                    {
                        var res = ExecuteRevert(t, ctx);
                        t.LastStatus = res.Status;
                        t.StatusMessage = res.Message;
                        t.RefreshState();

                        if (res.Status == ExecutionStatus.RebootRequired) rebootRequired++;
                        else if (res.Status == ExecutionStatus.Failed) failed++;

                        AppendLog($"[{(res.IsSuccessOrReboot ? "REVERTED" : res.Status.ToString().ToUpperInvariant())}] {t.Id}: {res.Message}");
                    }
                    catch (Exception ex)
                    {
                        failed++;
                        t.LastStatus = ExecutionStatus.Failed;
                        t.StatusMessage = ex.Message;
                        AppendLog($"[ERROR] {t.Id}: {ex.Message}");
                    }
                }
            }).ConfigureAwait(false);
        }
        finally
        {
            _dispatcher.Invoke(() =>
            {
                AppliedCount = AllTweaks.Count(t => t.IsApplied);
                StatusText = failed > 0
                    ? L.T("Hoàn tác xong (có một số lỗi).", "Revert finished with errors.")
                    : rebootRequired > 0
                        ? L.T("Hoàn tác xong (cần khởi động lại).", "Revert completed (reboot required).")
                        : L.T("Hoàn tất hoàn tác!", "Revert completed!");
                IsBusy = false;
            });
        }
    }

    public async Task<OperationResult> ToggleSingleTweakAsync(TweakItem item, bool apply)
    {
        ArgumentNullException.ThrowIfNull(item);

        if (IsBusy)
        {
            item.RefreshState();
            return new OperationResult(ExecutionStatus.Skipped, "Another operation is currently in progress.");
        }

        if (apply)
        {
            var caps = _environment.GetSystemCapabilities();
            item.Compatibility = FeatureCompatibilityService.Evaluate(item, caps);

            if (item.Compatibility.Status == CompatibilityStatus.Unsupported)
            {
                item.LastStatus = ExecutionStatus.Skipped;
                item.StatusMessage = item.Compatibility.DisplayReason;
                item.RefreshState();
                _dialogService.ShowInfo(
                    L.T("Không tương thích", "Unsupported Feature"),
                    item.Compatibility.DisplayReason,
                    isWarning: true);
                AppendLog($"[BLOCKED] {item.Id}: {item.Compatibility.DisplayReason}");
                return new OperationResult(ExecutionStatus.Skipped, item.Compatibility.DisplayReason);
            }

            if (item.Risk == TweakRisk.Advanced || item.HasWarning || item.Compatibility.Status == CompatibilityStatus.Warning)
            {
                var warnText = item.Compatibility.Status == CompatibilityStatus.Warning
                    ? $"{item.Compatibility.DisplayReason}\n\n{item.DisplayWarning}"
                    : item.DisplayWarning;

                var confirm = _dialogService.Confirm(
                    L.T("Cảnh báo can thiệp sâu", "High-Impact Warning"),
                    $"{item.DisplayTitle}\n\n{warnText}\n\n{L.T("Bạn có chắc muốn bật tinh chỉnh này?", "Are you sure you want to apply this tweak?")}",
                    isWarning: true);
                if (!confirm)
                {
                    item.RefreshState();
                    return new OperationResult(ExecutionStatus.Cancelled, "Cancelled.");
                }
            }
        }

        IsBusy = true;
        StatusText = apply ? item.DisplayTitle : $"Revert: {item.DisplayTitle}";
        var ctx = BuildExecutionContext();
        OperationResult result = new(ExecutionStatus.Success, string.Empty);

        try
        {
            await Task.Run(() =>
            {
                try
                {
                    if (apply)
                    {
                        var session = _backupService.CreateSession("SingleToggle");
                        if (item.BackupTargets.Count > 0)
                            _backupService.CapturePreChangeSnapshot(session, item.Id, item.BackupTargets);
                        _backupService.SaveSession(session);

                        result = ExecuteApply(item, ctx);
                    }
                    else
                    {
                        result = ExecuteRevert(item, ctx);
                    }

                    item.LastStatus = result.Status;
                    item.StatusMessage = result.Message;
                    item.RefreshState();
                    AppendLog($"[{(apply ? (result.IsSuccessOrReboot ? "APPLIED" : "FAILED") : (result.IsSuccessOrReboot ? "REVERTED" : "FAILED"))}] {item.Id}: {result.Message}");
                }
                catch (Exception ex)
                {
                    item.RefreshState();
                    item.LastStatus = ExecutionStatus.Failed;
                    item.StatusMessage = ex.Message;
                    result = new OperationResult(ExecutionStatus.Failed, ex.Message, -1);
                    AppendLog($"[ERROR] {item.Id}: {ex.Message}");
                }
            }).ConfigureAwait(false);
        }
        finally
        {
            _dispatcher.Invoke(() =>
            {
                AppliedCount = AllTweaks.Count(t => t.IsApplied);
                StatusText = result.IsSuccessOrReboot
                    ? L.T("Sẵn sàng", "Ready")
                    : result.Message;
                IsBusy = false;
            });
        }

        return result;
    }

    private OperationResult ExecuteApply(TweakItem item, TweakExecutionContext ctx)
    {
        if (item.ApplyWithResult is not null)
            return item.ApplyWithResult(ctx);

        item.ApplyAction();
        item.RefreshState();
        return new OperationResult(
            item.IsApplied
                ? (item.RequiresReboot ? ExecutionStatus.RebootRequired : ExecutionStatus.Success)
                : ExecutionStatus.Failed,
            item.IsApplied ? "Applied." : "Post-action verification failed.");
    }

    private OperationResult ExecuteRevert(TweakItem item, TweakExecutionContext ctx)
    {
        if (item.BackupTargets.Count > 0)
        {
            var restoreRes = _backupService.RestoreTweakBackup(item.Id);
            if (restoreRes.Status != ExecutionStatus.Skipped)
            {
                if (item.Id == "perf_ntfs_last_access" && restoreRes.IsSuccessOrReboot && item.RevertWithResult is not null)
                    return item.RevertWithResult(ctx);
                if (item.RequiresReboot && restoreRes.Status == ExecutionStatus.Success)
                    return new OperationResult(ExecutionStatus.RebootRequired, restoreRes.Message, 3010, restoreRes.WasLongRunning);
                return restoreRes;
            }
        }

        if (item.RevertWithResult is not null)
            return item.RevertWithResult(ctx);

        item.RevertAction();
        return new OperationResult(
            item.RequiresReboot ? ExecutionStatus.RebootRequired : ExecutionStatus.Success,
            "Reverted.");
    }

    private TweakExecutionContext BuildExecutionContext() => new()
    {
        AppxScope = SelectedAppxScope,
        SelectedDnsAdapterIndices = NetworkAdapters.Where(a => a.IsSelected).Select(a => a.InterfaceIndex).ToList()
    };

    // --- AppX ---
    public async Task ScanAppxAsync()
    {
        if (IsBusy) return;
        await ScanAppxCoreAsync(manageBusy: true);
    }

    private async Task ScanAppxCoreAsync(bool manageBusy)
    {
        if (manageBusy) IsBusy = true;
        StatusText = L.T("Đang quét các gói AppX/UWP...", "Scanning AppX packages...");
        var scope = SelectedAppxScope;
        try
        {
            var list = await Task.Run(() => _appxService.Scan(scope)).ConfigureAwait(false);
            _dispatcher.Invoke(() =>
            {
                AppxPackages.Clear();
                foreach (var item in list) AppxPackages.Add(item);
                AppendLog($"Scanned {AppxPackages.Count} removable AppX packages ({scope}).");
                StatusText = L.T("Sẵn sàng", "Ready");
            });
        }
        finally
        {
            if (manageBusy)
                _dispatcher.Invoke(() => IsBusy = false);
        }
    }

    public void SelectSafeAppx()
    {
        foreach (var a in AppxPackages) a.IsSelected = a.SafetyLevel == "Safe";
    }

    public async Task RemoveSelectedAppxAsync()
    {
        if (IsBusy) return;
        var targets = AppxPackages.Where(a => a.IsSelected).ToList();
        if (targets.Count == 0) return;

        IsBusy = true;
        var scope = SelectedAppxScope;
        try
        {
            await Task.Run(() =>
            {
                int i = 0;
                foreach (var app in targets)
                {
                    i++;
                    _dispatcher.Invoke(() => StatusText = L.T($"Đang gỡ ({i}/{targets.Count}): {app.Name}", $"Removing ({i}/{targets.Count}): {app.Name}"));
                    var res = _appxService.Remove(app, scope);
                    AppendLog($"[{(res.IsSuccessOrReboot ? "REMOVED APPX" : "APPX FAILED")}] {app.Name} ({scope}): {res.Message}");
                }
            }).ConfigureAwait(false);
            await ScanAppxCoreAsync(manageBusy: false);
        }
        finally
        {
            _dispatcher.Invoke(() => IsBusy = false);
        }
    }

    // --- Startup ---
    public async Task ScanStartupAsync()
    {
        if (IsBusy) return;
        IsBusy = true;
        StatusText = L.T("Đang quét Startup...", "Scanning Startup...");
        try
        {
            var list = await Task.Run(() => _startupService.Scan()).ConfigureAwait(false);
            _dispatcher.Invoke(() =>
            {
                StartupEntries.Clear();
                foreach (var item in list) StartupEntries.Add(item);
                AppendLog($"Found {StartupEntries.Count} startup entries.");
                StatusText = L.T("Sẵn sàng", "Ready");
            });
        }
        finally
        {
            _dispatcher.Invoke(() => IsBusy = false);
        }
    }

    public OperationResult ToggleStartupItem(StartupEntryItem item, bool enable)
    {
        try
        {
            var res = _startupService.ToggleEnabled(item, enable);
            AppendLog($"[STARTUP] {item.Name} -> {(item.IsEnabled ? "Enabled" : "Disabled")} ({res.Status})");
            if (!res.IsSuccessOrReboot)
            {
                item.IsEnabled = item.IsEnabled; // Force OneWay-bound CheckBox to snap back to true state
                StatusText = res.Message;
                _dialogService.ShowInfo("Startup", res.Message, isWarning: true);
            }
            else
            {
                StatusText = L.T("Sẵn sàng", "Ready");
            }
            return res;
        }
        catch (Exception ex)
        {
            item.IsEnabled = item.IsEnabled;
            var errRes = new OperationResult(ExecutionStatus.Failed, ex.Message, -1);
            AppendLog($"[STARTUP ERROR] {item.Name}: {ex.Message}");
            StatusText = ex.Message;
            _dialogService.ShowInfo("Startup", ex.Message, isWarning: true);
            return errRes;
        }
    }

    // --- Scheduled Tasks ---
    public async Task ScanScheduledTasksAsync()
    {
        if (IsBusy) return;
        IsBusy = true;
        StatusText = L.T("Đang quét Scheduled Tasks...", "Scanning Scheduled Tasks...");
        try
        {
            var list = await Task.Run(() => _scheduledTasksManager.ScanAllTasks()).ConfigureAwait(false);
            _dispatcher.Invoke(() =>
            {
                AllScheduledTasks.Clear();
                foreach (var item in list) AllScheduledTasks.Add(item);
                ApplyTaskFilter();
                AppendLog($"Loaded {AllScheduledTasks.Count} scheduled tasks.");
                StatusText = L.T("Sẵn sàng", "Ready");
            });
        }
        finally
        {
            _dispatcher.Invoke(() => IsBusy = false);
        }
    }

    public async Task ToggleScheduledTaskAsync(ScheduledTaskItem task)
    {
        if (IsBusy) return;
        var enable = task.State.Equals("Disabled", StringComparison.OrdinalIgnoreCase);
        IsBusy = true;
        try
        {
            var res = await Task.Run(() => _scheduledTasksManager.SetEnabled(task, enable)).ConfigureAwait(false);
            _dispatcher.Invoke(() =>
            {
                AppendLog($"[TASK] {task.FullPath} -> {task.State} ({res.Status})");
                StatusText = res.IsSuccessOrReboot ? L.T("Sẵn sàng", "Ready") : res.Message;
            });
        }
        finally
        {
            _dispatcher.Invoke(() => IsBusy = false);
        }
    }

    // --- Services Manager ---
    public async Task ScanServicesAsync()
    {
        if (IsBusy) return;
        IsBusy = true;
        StatusText = L.T("Đang quét Windows Services...", "Scanning Windows Services...");
        try
        {
            var list = await Task.Run(() => _servicesManager.ScanAllServices()).ConfigureAwait(false);
            _dispatcher.Invoke(() =>
            {
                AllServices.Clear();
                foreach (var s in list) AllServices.Add(s);
                ApplyServiceFilter();
                AppendLog($"Loaded {AllServices.Count} Windows services.");
                StatusText = L.T("Sẵn sàng", "Ready");
            });
        }
        finally
        {
            _dispatcher.Invoke(() => IsBusy = false);
        }
    }

    public async Task SetServiceStartTypeAsync(WindowsServiceItem svc, string startType)
    {
        if (IsBusy) return;
        IsBusy = true;
        try
        {
            var res = await Task.Run(() => _servicesManager.SetStartType(svc, startType)).ConfigureAwait(false);
            _dispatcher.Invoke(() =>
            {
                AppendLog($"[SERVICE] {svc.Name} -> {svc.StartType} ({res.Status}: {res.Message})");
                StatusText = res.IsSuccessOrReboot ? L.T("Sẵn sàng", "Ready") : res.Message;
            });
        }
        finally
        {
            _dispatcher.Invoke(() => IsBusy = false);
        }
    }

    public async Task ToggleServiceRunningAsync(WindowsServiceItem svc)
    {
        if (IsBusy) return;
        IsBusy = true;
        try
        {
            var res = await Task.Run(() => _servicesManager.ToggleRunningState(svc)).ConfigureAwait(false);
            _dispatcher.Invoke(() =>
            {
                AppendLog($"[SERVICE] {svc.Name} -> {svc.Status} ({res.Status}: {res.Message})");
                StatusText = res.IsSuccessOrReboot ? L.T("Sẵn sàng", "Ready") : res.Message;
            });
        }
        finally
        {
            _dispatcher.Invoke(() => IsBusy = false);
        }
    }

    // --- Installer ---
    public void ReloadInstallerCatalog()
    {
        InstallItems.Clear();
        foreach (var local in _installerService.ScanLocal()) InstallItems.Add(local);
        foreach (var online in InstallerService.BuildOnlineCatalog()) InstallItems.Add(online);
    }

    public async Task InstallSelectedAppsAsync()
    {
        if (IsBusy) return;
        var targets = InstallItems.Where(a => a.IsSelected).ToList();
        if (targets.Count == 0)
        {
            _dialogService.ShowInfo(
                "WinTech Optimizer",
                L.T("Chưa chọn phần mềm/driver nào.", "No apps or drivers selected."));
            return;
        }

        IsBusy = true;
        var progress = new SyncProgress<ProcessProgressUpdate>(u =>
        {
            if (u.IsLongRunning)
                _dispatcher.Invoke(() => StatusText = u.Message);
        });

        try
        {
            await Task.Run(async () =>
            {
                int i = 0;
                foreach (var app in targets)
                {
                    i++;
                    _dispatcher.Invoke(() =>
                    {
                        app.Status = "Installing...";
                        StatusText = L.T($"Đang cài đặt ({i}/{targets.Count}): {app.Name}", $"Installing ({i}/{targets.Count}): {app.Name}");
                    });

                    var res = await _installerService.InstallItemInternalAsync(app, progress, unattendedCliMode: false).ConfigureAwait(false);
                    AppendLog($"[{res.Status.ToString().ToUpperInvariant()}] {app.Name}: {res.Message}");
                }
            }).ConfigureAwait(false);
            _dispatcher.Invoke(() => StatusText = L.T("Hoàn tất cài đặt phần mềm!", "Installation finished!"));
        }
        finally
        {
            _dispatcher.Invoke(() => IsBusy = false);
        }
    }

    public async Task InstallOfflineNetworkDriversAsync()
    {
        if (IsBusy) return;
        IsBusy = true;
        StatusText = L.T("Đang cài đặt Driver Mạng Offline (LAN + Wi-Fi)...", "Installing Offline Network Drivers (LAN + Wi-Fi)...");
        var progress = new SyncProgress<ProcessProgressUpdate>(u =>
        {
            if (u.IsLongRunning)
                _dispatcher.Invoke(() => StatusText = u.Message);
        });

        try
        {
            var res = await _installerService.InstallOfflineNetworkDriversInternalAsync(progress, unattendedCliMode: false).ConfigureAwait(false);

            _dispatcher.Invoke(() =>
            {
                AppendLog($"[NET DRIVER - {res.Status}] {res.Message}");
                StatusText = res.Message;
                IsBusy = false;
                _dialogService.ShowInfo("Network Driver Offline", res.Message, isWarning: !res.IsSuccessOrReboot);
            });
        }
        finally
        {
            _dispatcher.Invoke(() => IsBusy = false);
        }
    }

    // --- Disk Cleanup ---
    private void OnCleanupTargetPropertyChanged(object? sender, PropertyChangedEventArgs e)
    {
        if (e.PropertyName is nameof(CleanupTargetItem.IsSelected) or nameof(CleanupTargetItem.SizeMb) or null)
            RecalculateEstimatedCleanupMb();
    }

    private void RecalculateEstimatedCleanupMb() =>
        EstimatedCleanupMb = CleanupTargets.Where(c => c.IsSelected).Sum(c => c.SizeMb);

    public async Task ScanCleanupAsync()
    {
        if (IsBusy) return;
        await ScanCleanupCoreAsync(manageBusy: true);
    }

    private async Task ScanCleanupCoreAsync(bool manageBusy)
    {
        if (manageBusy) IsBusy = true;
        StatusText = L.T("Đang quét ước lượng dung lượng rác...", "Scanning junk & cache sizes...");
        try
        {
            var list = await Task.Run(() => _diskCleanupService.ScanTargets()).ConfigureAwait(false);
            _dispatcher.Invoke(() =>
            {
                foreach (var old in CleanupTargets)
                    old.PropertyChanged -= OnCleanupTargetPropertyChanged;
                CleanupTargets.Clear();
                foreach (var t in list)
                {
                    t.PropertyChanged += OnCleanupTargetPropertyChanged;
                    CleanupTargets.Add(t);
                }
                RecalculateEstimatedCleanupMb();
                StatusText = L.T("Quét hoàn tất", "Scan complete");
            });
        }
        finally
        {
            if (manageBusy)
                _dispatcher.Invoke(() => IsBusy = false);
        }
    }

    public async Task RunDeepCleanupAsync(bool preConfirmedOptIn = false)
    {
        if (IsBusy) return;
        await RunDeepCleanupCoreAsync(preConfirmedOptIn, manageBusy: true);
    }

    private async Task<ExecutionStatus> RunDeepCleanupCoreAsync(bool preConfirmedOptIn, bool manageBusy)
    {
        if (CleanupTargets.Count == 0)
            await ScanCleanupCoreAsync(manageBusy: false);

        var preview = _diskCleanupService.BuildPreview(CleanupTargets, CleanupResetBase, CleanupCompactOs);

        if (preview.RequiresExplicitOptIn && !preConfirmedOptIn)
        {
            if (!_dialogService.ConfirmCleanupScope(preview))
            {
                AppendLog("Cleanup cancelled by user.");
                StatusText = L.T("Đã hủy dọn dẹp", "Cleanup cancelled");
                return ExecutionStatus.Cancelled;
            }
        }

        if (manageBusy) IsBusy = true;
        CleanupProgressPercent = 0;
        CleanupProgressText = L.T("Đang khởi tạo tiến trình dọn dẹp...", "Initializing cleanup...");
        CleanupLiveLog = string.Empty;
        StatusText = CleanupProgressText;

        var progress = new SyncProgress<ProcessProgressUpdate>(update =>
        {
            _dispatcher.Invoke(() =>
            {
                if (!string.IsNullOrWhiteSpace(update.Message))
                {
                    CleanupProgressText = update.Message;
                    StatusText = update.Message;
                    if (update.IsLongRunning)
                        AppendLog(update.Message);
                }
            });
        });

        try
        {
            var (freed, report, result) = await _diskCleanupService.RunCleanupAsync(
                CleanupTargets,
                CleanupResetBase,
                CleanupCompactOs,
                confirmDestructiveOptIn: preview.RequiresExplicitOptIn,
                progress: progress,
                onProgress: (pct, msg) =>
                {
                    _dispatcher.Invoke(() =>
                    {
                        CleanupProgressPercent = pct;
                        CleanupProgressText = msg;
                        StatusText = msg;
                        CleanupLiveLog = string.IsNullOrEmpty(CleanupLiveLog) ? msg : $"{CleanupLiveLog}\n{msg}";
                    });
                }).ConfigureAwait(false);

            AppendLog($"Cleanup finished ({result.Status}) on {preview.SystemDriveLetter}:\\. Freed ~{freed} MB.\n{report}");
            var refreshedDashboard = await Task.Run(SystemInfoService.Collect).ConfigureAwait(false);
            _dispatcher.Invoke(() => Dashboard = refreshedDashboard);
            await ScanCleanupCoreAsync(manageBusy: false);

            _dispatcher.Invoke(() =>
            {
                var drive = preview.SystemDriveLetter;
                StatusText = result.Status switch
                {
                    ExecutionStatus.RebootRequired => L.T($"Hoàn tất (~{freed} MB trên ổ {drive}:), cần khởi động lại!", $"Finished (~{freed} MB freed on {drive}:), reboot required!"),
                    ExecutionStatus.Failed => L.T($"Dọn dẹp có lỗi trên ổ {drive}: (xem Logs)", $"Cleanup completed with errors on {drive}: (see Logs)"),
                    ExecutionStatus.Skipped => L.T("Đã bỏ qua dọn dẹp.", "Cleanup skipped."),
                    _ => L.T($"Đã giải phóng thêm ~{freed} MB trên ổ {drive}:!", $"Freed ~{freed} MB on {drive}:!")
                };
            });

            return result.Status;
        }
        finally
        {
            if (manageBusy)
                _dispatcher.Invoke(() => IsBusy = false);
        }
    }

    // --- DNS & Tech Tools ---
    public async Task RefreshNetworkAdaptersAsync()
    {
        var adapters = await Task.Run(() => _dnsService.GetAdapters()).ConfigureAwait(false);
        _dispatcher.Invoke(() => PopulateNetworkAdapters(adapters));
    }

    private void PopulateNetworkAdapters(IReadOnlyList<NetworkAdapterInfo> adapters)
    {
        NetworkAdapters.Clear();
        bool hasPhysicalUp = adapters.Any(a => string.Equals(a.Status, "Up", StringComparison.OrdinalIgnoreCase) && !a.IsVirtual);
        foreach (var a in adapters)
        {
            bool select = hasPhysicalUp
                ? string.Equals(a.Status, "Up", StringComparison.OrdinalIgnoreCase) && !a.IsVirtual
                : string.Equals(a.Status, "Up", StringComparison.OrdinalIgnoreCase);
            NetworkAdapters.Add(new SelectableNetworkAdapter(a, select));
        }
    }

    public Task<OperationResult> ApplyDnsPresetAsync(string tag) =>
        SetDnsForSelectedAdaptersAsync(tag);

    public Task<OperationResult> SetDnsForSelectedAdaptersAsync(string tag)
    {
        var indices = NetworkAdapters.Where(a => a.IsSelected).Select(a => a.InterfaceIndex).ToList();
        return SetDnsForAdaptersAsync(tag, indices);
    }

    public async Task<OperationResult> SetDnsForAdaptersAsync(string tag, IReadOnlyList<int> interfaceIndices)
    {
        if (IsBusy)
            return new OperationResult(ExecutionStatus.Skipped, "Another operation is currently in progress.");
        return await SetDnsForAdaptersCoreAsync(tag, interfaceIndices, manageBusy: true);
    }

    private async Task<OperationResult> SetDnsForAdaptersCoreAsync(string tag, IReadOnlyList<int> interfaceIndices, bool manageBusy)
    {
        if (interfaceIndices.Count == 0)
        {
            var skipRes = new OperationResult(
                ExecutionStatus.Skipped,
                L.T("Chưa chọn card mạng nào để đổi DNS.", "No network adapters selected for DNS change."));
            _dialogService.ShowInfo("DNS", skipRes.Message, isWarning: true);
            return skipRes;
        }

        var (p, s, label) = tag switch
        {
            "CF" => ("1.1.1.1", "1.0.0.1", "Cloudflare"),
            "GG" => ("8.8.8.8", "8.8.4.4", "Google"),
            "AG" => ("94.140.14.14", "94.140.15.15", "AdGuard"),
            _ => ("", "", "DHCP Default")
        };

        if (manageBusy) IsBusy = true;
        try
        {
            var res = await Task.Run(() => _dnsService.SetAdaptersDns(interfaceIndices, p, s, label, _backupService)).ConfigureAwait(false);
            await RefreshNetworkAdaptersAsync();
            _dispatcher.Invoke(() =>
            {
                AppendLog($"[DNS - {res.Status}] {res.Message}");
                StatusText = res.Message;
            });
            return res;
        }
        finally
        {
            if (manageBusy)
                _dispatcher.Invoke(() => IsBusy = false);
        }
    }

    public async Task<OperationResult> RestoreOriginalDnsAsync()
    {
        if (IsBusy)
            return new OperationResult(ExecutionStatus.Skipped, "Another operation is currently in progress.");

        IsBusy = true;
        try
        {
            var res = await Task.Run(() => _dnsService.RestoreDns(_backupService)).ConfigureAwait(false);
            await RefreshNetworkAdaptersAsync();
            _dispatcher.Invoke(() =>
            {
                AppendLog($"[DNS RESTORE - {res.Status}] {res.Message}");
                StatusText = res.Message;
                _dialogService.ShowInfo("DNS Restore", res.Message, isWarning: res.Status == ExecutionStatus.Failed);
            });
            return res;
        }
        finally
        {
            _dispatcher.Invoke(() => IsBusy = false);
        }
    }

    public async Task<OperationResult> RunSfcScanAsync()
    {
        if (IsBusy)
            return new OperationResult(ExecutionStatus.Skipped, "Another operation is currently in progress.");

        IsBusy = true;
        StatusText = L.T("Đang chạy SFC /SCANNOW...", "Running SFC /SCANNOW...");
        var progress = new SyncProgress<ProcessProgressUpdate>(u =>
        {
            _dispatcher.Invoke(() =>
            {
                StatusText = u.Message;
                if (u.IsLongRunning) AppendLog($"[SFC] {u.Message}");
            });
        });

        try
        {
            var res = await _quickToolsService.ExecuteSfcScanAsync(progress).ConfigureAwait(false);
            _dispatcher.Invoke(() =>
            {
                AppendLog($"[SFC - {res.Status}] exit {res.ExitCode}: {res.Details ?? res.Message}");
                StatusText = res.Message;
            });
            return res;
        }
        finally
        {
            _dispatcher.Invoke(() => IsBusy = false);
        }
    }

    public async Task<OperationResult> RunDismRestoreHealthAsync()
    {
        if (IsBusy)
            return new OperationResult(ExecutionStatus.Skipped, "Another operation is currently in progress.");

        IsBusy = true;
        StatusText = L.T("Đang chạy DISM /RestoreHealth...", "Running DISM /RestoreHealth...");
        var progress = new SyncProgress<ProcessProgressUpdate>(u =>
        {
            _dispatcher.Invoke(() =>
            {
                StatusText = u.Message;
                if (u.IsLongRunning) AppendLog($"[DISM] {u.Message}");
            });
        });

        try
        {
            var res = await _quickToolsService.ExecuteDismRestoreHealthAsync(progress).ConfigureAwait(false);
            _dispatcher.Invoke(() =>
            {
                AppendLog($"[DISM - {res.Status}] exit {res.ExitCode}: {res.Details ?? res.Message}");
                StatusText = res.Message;
            });
            return res;
        }
        finally
        {
            _dispatcher.Invoke(() => IsBusy = false);
        }
    }

    public async Task RunNetResetAsync()
    {
        if (IsBusy) return;

        IsBusy = true;
        StatusText = L.T("Đang đặt lại Winsock & IP...", "Resetting network & flushing DNS...");
        try
        {
            var res = await Task.Run(() => _quickToolsService.ExecuteResetNetwork()).ConfigureAwait(false);
            _dispatcher.Invoke(() =>
            {
                AppendLog($"Network Reset: {res}");
                StatusText = L.T("Đã đặt lại mạng hoàn tất.", "Network Reset completed.");
            });
        }
        finally
        {
            _dispatcher.Invoke(() => IsBusy = false);
        }
    }

    public Task<OperationResult> CreateManualBackupAsync() => RunManualBackupAsync();

    public async Task<OperationResult> RunManualBackupAsync()
    {
        if (IsBusy)
            return new OperationResult(ExecutionStatus.Skipped, "Another operation is currently in progress.");

        IsBusy = true;
        StatusText = L.T("Đang tạo Backup Registry & Restore Point...", "Creating Registry backup & Restore Point...");
        try
        {
            var res = await Task.Run(() => _backupService.CreateManualBackup(includeRestorePoint: true)).ConfigureAwait(false);
            _dispatcher.Invoke(() =>
            {
                AppendLog($"[BACKUP - {res.Status}] {res.Message}");
                StatusText = res.Message;
            });
            return res;
        }
        finally
        {
            _dispatcher.Invoke(() => IsBusy = false);
        }
    }

    // --- Unattend Export ---
    public bool ExportUnattend(string? explicitFilePath = null)
    {
        var (isValid, error) = UnattendGeneratorService.ValidateOptions(Unattend);
        if (!isValid)
        {
            _dialogService.ShowInfo(
                L.T("Lỗi cấu hình autounattend.xml", "Unattend Validation Error"),
                error,
                isWarning: true);
            return false;
        }

        var targetPath = explicitFilePath ?? _dialogService.ShowSaveFileDialog(
            "Unattend XML (autounattend.xml)|autounattend.xml",
            "autounattend.xml");

        if (string.IsNullOrWhiteSpace(targetPath))
            return false;

        UnattendGeneratorService.SaveToFile(targetPath, Unattend);
        AppendLog($"Saved autounattend.xml to {targetPath}");
        _dialogService.ShowInfo(
            "WinTech Optimizer",
            L.T("Đã xuất autounattend.xml! Hãy chép file này vào thư mục gốc USB cài Windows.",
                "Exported autounattend.xml! Copy it to your Windows installation USB root."));
        return true;
    }

    // --- Export / Import ---
    public void ExportConfig()
    {
        var path = _dialogService.ShowSaveFileDialog(
            "JSON Profile (*.json)|*.json",
            $"WinTechProfile_{DateTime.Now:yyyyMMdd}.json");
        if (!string.IsNullOrWhiteSpace(path))
        {
            ProfileService.ExportProfile(path, "Custom", AllTweaks, InstallItems);
            AppendLog($"Exported profile to {path}");
        }
    }

    public void ImportConfig()
    {
        var path = _dialogService.ShowOpenFileDialog("JSON Profile (*.json)|*.json");
        if (string.IsNullOrWhiteSpace(path)) return;
        var profile = ProfileService.ImportProfile(path);
        if (profile is null) return;

        foreach (var t in AllTweaks) t.IsSelected = profile.EnabledTweakIds.Contains(t.Id);
        foreach (var a in InstallItems) a.IsSelected = profile.SelectedAppIds.Contains(a.Id);
        AppendLog($"Imported profile '{profile.ProfileName}' ({profile.EnabledTweakIds.Count} tweaks, {profile.SelectedAppIds.Count} apps).");
    }

    public event PropertyChangedEventHandler? PropertyChanged;
    private void OnPropertyChanged([CallerMemberName] string? name = null) =>
        PropertyChanged?.Invoke(this, new PropertyChangedEventArgs(name));

    private sealed class SyncProgress<T>(Action<T> handler) : IProgress<T>
    {
        public void Report(T value) => handler(value);
    }
}
