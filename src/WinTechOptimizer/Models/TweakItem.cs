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

    public void NotifyLanguageChanged()
    {
        OnPropertyChanged(nameof(DisplayTitle));
        OnPropertyChanged(nameof(DisplayDescription));
        OnPropertyChanged(nameof(DisplayWarning));
    }
    public PresetProfile[] Presets { get; init; } = [];

    public required Func<bool> CheckIsApplied { get; init; }
    public required Action ApplyAction { get; init; }
    public required Action RevertAction { get; init; }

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
