using Microsoft.Win32;
using WinTechOptimizer.Models;

namespace WinTechOptimizer.Services;

public interface IRegistryAccessor
{
    bool KeyExists(RegistryHive hive, RegistryView view, string subKey);
    RegistryValueSnapshot? ReadValue(RegistryHive hive, RegistryView view, string subKey, string valueName);
    IReadOnlyList<string> GetValueNames(RegistryHive hive, RegistryView view, string subKey);
    IReadOnlyList<string> GetSubKeyNames(RegistryHive hive, RegistryView view, string subKey);
    void CreateKey(RegistryHive hive, RegistryView view, string subKey);
    void SetValue(RegistryHive hive, RegistryView view, string subKey, string valueName, object value, RegistryValueKind kind);
    void DeleteValue(RegistryHive hive, RegistryView view, string subKey, string valueName);
    bool DeleteKeyIfEmpty(RegistryHive hive, RegistryView view, string subKey);
}

public sealed record RegistryValueSnapshot(
    bool Exists,
    RegistryValueKind Kind,
    object? Value);

public interface ICommandRunner
{
    ProcessExecutionResult Run(ProcessRunRequest request);
    Task<ProcessExecutionResult> RunAsync(
        ProcessRunRequest request,
        IProgress<ProcessProgressUpdate>? progress = null,
        CancellationToken cancellationToken = default);
}

public interface ISystemEnvironment
{
    string GetWindowsDirectory();
    string GetSystemDriveLetter();
    IReadOnlyList<WindowsInstallationInfo> DetectWindowsInstallations();
    DriveSpaceSnapshot? GetDriveSpace(string driveLetter);
    string GetTempPath();
    string GetLocalAppDataFolder();
    string GetStartupFolder(bool allUsers);
    string GetAppBaseDirectory();
    IReadOnlyList<string> GetRunningProcessNames();
    SystemCapabilities GetSystemCapabilities();
}

public sealed record DriveSpaceSnapshot(string DriveLetter, long TotalBytes, long AvailableFreeBytes);

public interface IBackupService
{
    BackupSession CreateSession(string trigger);
    TweakBackupEntry CapturePreChangeSnapshot(
        BackupSession session,
        string tweakId,
        IEnumerable<BackupTargetSpec> targets);
    void RecordDnsBackup(BackupSession session, IReadOnlyList<DnsAdapterBackup> adapters);
    void SaveSession(BackupSession session);
    OperationResult RestoreTweakBackup(string tweakId);
    OperationResult RestoreDnsBackup(string? sessionId = null);
    OperationResult RestoreSession(string sessionId);
    IReadOnlyList<DnsAdapterBackup> GetLatestDnsBackup();
    OperationResult CreateManualBackup(bool includeRestorePoint = true);
}

public interface IDialogService
{
    bool Confirm(string title, string message, bool isWarning = true);
    void ShowInfo(string title, string message, bool isWarning = false);
    AutoSetupConfigResult? ShowAutoSetupDialog(AutoSetupConfigContext context);
    bool ConfirmCleanupScope(CleanupScopePreview preview);
    string? ShowSaveFileDialog(string filter, string defaultFileName);
    string? ShowOpenFileDialog(string filter);
}

public interface IAppDispatcher
{
    void Invoke(Action action);
}
