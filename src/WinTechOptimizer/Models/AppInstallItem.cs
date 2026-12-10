using System.ComponentModel;
using System.Runtime.CompilerServices;

namespace WinTechOptimizer.Models;

public enum InstallSourceType
{
    LocalFile,
    LocalDriverInf,
    Winget,
    DirectUrl
}

public sealed class AppInstallItem : INotifyPropertyChanged
{
    private bool _isSelected;
    private string _status = "Ready";
    private ExecutionStatus _lastStatus = ExecutionStatus.Success;
    private string _statusMessage = string.Empty;

    public required string Id { get; init; }
    public required string Name { get; init; }
    public required string Category { get; init; }
    public required InstallSourceType SourceType { get; init; }
    public string? LocalPath { get; init; }
    public string? WingetId { get; init; }
    public string? DownloadUrl { get; init; }
    public string SilentArgs { get; init; } = string.Empty;
    public bool HasKnownSilentArgs { get; init; } = true;
    public string DescriptionVi { get; init; } = string.Empty;
    public string DescriptionEn { get; init; } = string.Empty;

    public bool IsSelected
    {
        get => _isSelected;
        set { _isSelected = value; OnPropertyChanged(); }
    }

    public string Status
    {
        get => _status;
        set { _status = value; OnPropertyChanged(); }
    }

    public ExecutionStatus LastStatus
    {
        get => _lastStatus;
        set { _lastStatus = value; OnPropertyChanged(); }
    }

    public string StatusMessage
    {
        get => _statusMessage;
        set { _statusMessage = value; OnPropertyChanged(); }
    }

    public event PropertyChangedEventHandler? PropertyChanged;
    private void OnPropertyChanged([CallerMemberName] string? name = null) =>
        PropertyChanged?.Invoke(this, new PropertyChangedEventArgs(name));
}
