using System.ComponentModel;
using System.Runtime.CompilerServices;
using Microsoft.Win32;

namespace WinTechOptimizer.Models;

public sealed class AppxPackageItem : INotifyPropertyChanged
{
    private bool _isSelected;
    public required string Name { get; init; }
    public required string PackageFullName { get; init; }
    public required string Version { get; init; }
    public required string SafetyLevel { get; init; } // "Safe" or "Caution"
    public AppxRemovalScope ScannedScope { get; init; } = AppxRemovalScope.CurrentUserOnly;

    public bool IsSelected
    {
        get => _isSelected;
        set { _isSelected = value; OnPropertyChanged(); }
    }

    public event PropertyChangedEventHandler? PropertyChanged;
    private void OnPropertyChanged([CallerMemberName] string? name = null) =>
        PropertyChanged?.Invoke(this, new PropertyChangedEventArgs(name));
}

public sealed class StartupEntryItem : INotifyPropertyChanged
{
    private bool _isEnabled;
    private string _command = string.Empty;
    private string? _filePath;

    public required string Name { get; init; }

    public required string Command
    {
        get => _command;
        set { _command = value; OnPropertyChanged(); }
    }

    public required string Location { get; init; }
    public RegistryHive? Hive { get; init; }
    public string? SubKey { get; init; }
    public RegistryView RegistryView { get; init; } = RegistryView.Registry64;
    public string StartupApprovedSubKey { get; init; } = @"Software\Microsoft\Windows\CurrentVersion\Explorer\StartupApproved\Run";

    public string? FilePath
    {
        get => _filePath;
        set { _filePath = value; OnPropertyChanged(); }
    }

    public bool IsEnabled
    {
        get => _isEnabled;
        set { _isEnabled = value; OnPropertyChanged(); }
    }

    public event PropertyChangedEventHandler? PropertyChanged;
    private void OnPropertyChanged([CallerMemberName] string? name = null) =>
        PropertyChanged?.Invoke(this, new PropertyChangedEventArgs(name));
}

public sealed class ScheduledTaskItem : INotifyPropertyChanged
{
    private string _state = "Ready";
    public required string TaskName { get; init; }
    public required string TaskPath { get; init; }
    public string FullPath => $"{TaskPath}{TaskName}";

    public string State
    {
        get => _state;
        set { _state = value; OnPropertyChanged(); }
    }

    public event PropertyChangedEventHandler? PropertyChanged;
    private void OnPropertyChanged([CallerMemberName] string? name = null) =>
        PropertyChanged?.Invoke(this, new PropertyChangedEventArgs(name));
}

public sealed class CleanupTargetItem : INotifyPropertyChanged
{
    private bool _isSelected = true;
    private double _sizeMb;
    private IReadOnlyList<string> _resolvedPaths = [];

    public required string Id { get; init; }
    public required string TitleVi { get; init; }
    public required string TitleEn { get; init; }
    public required string DescriptionVi { get; init; }
    public bool IsDestructive { get; init; }

    public IReadOnlyList<string> ResolvedPaths
    {
        get => _resolvedPaths;
        set { _resolvedPaths = value; OnPropertyChanged(); }
    }

    public bool IsSelected
    {
        get => _isSelected;
        set { _isSelected = value; OnPropertyChanged(); }
    }

    public double SizeMb
    {
        get => _sizeMb;
        set { _sizeMb = value; OnPropertyChanged(); OnPropertyChanged(nameof(SizeFormatted)); }
    }

    public string SizeFormatted => SizeMb >= 1024 ? $"{Math.Round(SizeMb / 1024.0, 2)} GB" : $"{Math.Round(SizeMb, 1)} MB";

    public event PropertyChangedEventHandler? PropertyChanged;
    private void OnPropertyChanged([CallerMemberName] string? name = null) =>
        PropertyChanged?.Invoke(this, new PropertyChangedEventArgs(name));
}
