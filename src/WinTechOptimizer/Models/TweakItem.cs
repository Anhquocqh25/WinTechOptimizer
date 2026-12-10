using System.ComponentModel;
using System.Runtime.CompilerServices;

namespace WinTechOptimizer.Models;

public enum TweakCategory
{
    Bloatware,
    TelemetryAndAds,
    ServicesAndTasks,
    ExplorerAndUI,
    PerformanceAndNetwork,
    UpdateAndSecurity
}

public enum TweakRisk
{
    Safe,
    Moderate,
    Advanced
}

public enum PresetProfile
{
    OfficeSafe,
    GamingPerformance,
    MaximumLite
}

public sealed class TweakItem : INotifyPropertyChanged
{
    private bool _isApplied;
    private bool _isSelected;
    private string _statusMessage = string.Empty;
    private ExecutionStatus _lastStatus = ExecutionStatus.Success;
    private CompatibilityResult _compatibility = CompatibilityResult.Ok();
    private bool _isWatchedSoftwareRunning;

    private readonly Action? _applyAction;
    private readonly Action? _revertAction;

    public required string Id { get; init; }
    public required TweakCategory Category { get; init; }
    public required TweakRisk Risk { get; init; }
    public required string TitleVi { get; init; }
    public required string TitleEn { get; init; }
    public required string DescriptionVi { get; init; }
    public required string DescriptionEn { get; init; }

    public string DisplayTitle => Services.Loc.Instance.IsVietnamese ? TitleVi : TitleEn;
    public string DisplayDescription => Services.Loc.Instance.IsVietnamese ? DescriptionVi : DescriptionEn;
    public string? WarningVi { get; init; }
    public string? WarningEn { get; init; }
    public bool HasWarning => !string.IsNullOrWhiteSpace(WarningVi) || Risk == TweakRisk.Advanced;
    public string DisplayWarning => Services.Loc.Instance.IsVietnamese
        ? (WarningVi ?? "Cảnh báo: Can thiệp sâu vào hệ thống/bảo mật, hãy cân nhắc kỹ trước khi bật.")
        : (WarningEn ?? "Warning: Deep system/security change. Review carefully before enabling.");

    public PresetProfile[] Presets { get; init; } = [];

    public IReadOnlyList<BackupTargetSpec> BackupTargets { get; init; } = [];
    public Func<SystemCapabilities, CompatibilityResult>? CheckCompatibility { get; init; }
    public Func<TweakExecutionContext, OperationResult>? ApplyWithResult { get; init; }
    public Func<TweakExecutionContext, OperationResult>? RevertWithResult { get; init; }
    public TweakImpactFlags ImpactFlags { get; init; } = TweakImpactFlags.None;
    public string[] WatchedProcessNames { get; init; } = [];
    public bool RequiresReboot { get; init; }

    public Func<bool> CheckIsApplied { get; init; } = static () => false;

    public Action ApplyAction
    {
        get => _applyAction ?? (ApplyWithResult is not null
            ? () => ApplyWithResult(new TweakExecutionContext())
            : static () => { });
        init => _applyAction = value;
    }

    public Action RevertAction
    {
        get => _revertAction ?? (RevertWithResult is not null
            ? () => RevertWithResult(new TweakExecutionContext())
            : static () => { });
        init => _revertAction = value;
    }

    public bool IsApplied
    {
        get => _isApplied;
        set { _isApplied = value; OnPropertyChanged(); }
    }

    public bool IsSelected
    {
        get => _isSelected;
        set { _isSelected = value; OnPropertyChanged(); }
    }

    public string StatusMessage
    {
        get => _statusMessage;
        set { _statusMessage = value; OnPropertyChanged(); }
    }

    public ExecutionStatus LastStatus
    {
        get => _lastStatus;
        set { _lastStatus = value; OnPropertyChanged(); }
    }

    public CompatibilityResult Compatibility
    {
        get => _compatibility;
        set
        {
            _compatibility = value;
            OnPropertyChanged();
            OnPropertyChanged(nameof(IsCompatible));
            OnPropertyChanged(nameof(HasCompatibilityNotice));
            OnPropertyChanged(nameof(DisplayCompatibilityReason));
        }
    }

    public bool IsWatchedSoftwareRunning
    {
        get => _isWatchedSoftwareRunning;
        set
        {
            _isWatchedSoftwareRunning = value;
            OnPropertyChanged();
            OnPropertyChanged(nameof(AffectsRunningSoftware));
        }
    }

    public bool AffectsSync => ImpactFlags.HasFlag(TweakImpactFlags.AffectsSync);
    public bool AffectsSearch => ImpactFlags.HasFlag(TweakImpactFlags.AffectsSearch);
    public bool AffectsRunningSoftware => ImpactFlags.HasFlag(TweakImpactFlags.AffectsRunningSoftware) || IsWatchedSoftwareRunning;
    public bool IsCompatible => Compatibility.Status != CompatibilityStatus.Unsupported;
    public bool HasCompatibilityNotice => Compatibility.Status != CompatibilityStatus.Supported && !string.IsNullOrWhiteSpace(Compatibility.DisplayReason);
    public string DisplayCompatibilityReason => Compatibility.DisplayReason;

    public void NotifyLanguageChanged()
    {
        OnPropertyChanged(nameof(DisplayTitle));
        OnPropertyChanged(nameof(DisplayDescription));
        OnPropertyChanged(nameof(DisplayWarning));
        OnPropertyChanged(nameof(Compatibility));
        OnPropertyChanged(nameof(DisplayCompatibilityReason));
        OnPropertyChanged(nameof(HasCompatibilityNotice));
    }

    public void RefreshState()
    {
        try
        {
            IsApplied = CheckIsApplied();
        }
        catch
        {
            IsApplied = false;
        }
    }

    public event PropertyChangedEventHandler? PropertyChanged;
    private void OnPropertyChanged([CallerMemberName] string? name = null) =>
        PropertyChanged?.Invoke(this, new PropertyChangedEventArgs(name));
}
