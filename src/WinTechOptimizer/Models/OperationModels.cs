using Microsoft.Win32;

namespace WinTechOptimizer.Models;

public enum ExecutionStatus
{
    Success,
    Failed,
    Skipped,
    RebootRequired,
    Cancelled
}

public sealed record OperationResult(
    ExecutionStatus Status,
    string Message,
    int ExitCode = 0,
    bool WasLongRunning = false,
    string? Details = null)
{
    public bool IsSuccessOrReboot => Status is ExecutionStatus.Success or ExecutionStatus.RebootRequired;
}

public sealed record ProcessRunRequest(
    string FileName,
    string Arguments = "",
    int? TimeoutMs = 120_000,               // null = NEVER force-kill on timeout (R1)
    int LongRunningThresholdMs = 15_000,   // emit "đang chạy lâu" after this elapsed time
    int HeartbeatIntervalMs = 3_000,
    bool UseShellExecute = false,
    bool CreateNoWindow = true,
    string? WorkingDirectory = null);

public sealed record ProcessProgressUpdate(
    TimeSpan Elapsed,
    bool IsLongRunning,
    string Message,
    string? OutputLine = null);

public sealed record ProcessExecutionResult(
    int ExitCode,
    string Output,
    string Error,
    bool TimedOut,
    bool Cancelled,
    bool WasLongRunning,
    TimeSpan Duration)
{
    public ExecutionStatus ToExecutionStatus() => Cancelled
        ? ExecutionStatus.Cancelled
        : TimedOut
            ? ExecutionStatus.Failed
            : ExitCode switch
            {
                0 => ExecutionStatus.Success,
                3010 or 1641 => ExecutionStatus.RebootRequired,
                _ => ExecutionStatus.Failed
            };
}

public enum CompatibilityStatus
{
    Supported,
    Warning,
    Unsupported
}

public sealed record CompatibilityResult(
    CompatibilityStatus Status,
    string ReasonVi,
    string ReasonEn)
{
    public string DisplayReason => Services.Loc.Instance.IsVietnamese ? ReasonVi : ReasonEn;
    public static CompatibilityResult Ok() => new(CompatibilityStatus.Supported, string.Empty, string.Empty);
}

public sealed record WindowsInstallationInfo(
    string DriveLetter,        // e.g. "C" or "D"
    string WindowsDirectory,   // e.g. "D:\Windows"
    bool IsCurrentOs);

public sealed record SystemCapabilities(
    int OsBuildNumber,
    bool IsWindows11,
    string SystemDriveLetter,
    string WindowsDirectory,
    IReadOnlyList<WindowsInstallationInfo> Installations,
    IReadOnlyList<string> GpuNames,
    bool HasNvidiaGpu,
    bool HasAmdGpu,
    bool HasIntelGpu,
    bool HasBasicDisplayOnly,
    double? WddmVersion,
    bool SupportsHags,
    bool SupportsMpo,
    bool IsVirtualMachine,
    bool IsDefenderTamperProtected,
    IReadOnlySet<string> ExistingServices);

public sealed record NetworkAdapterInfo(
    int InterfaceIndex,
    string Name,
    string InterfaceDescription,
    string Status,             // "Up", "Disconnected", etc.
    bool IsVirtual,
    string[] CurrentDnsServers);

public enum AppxRemovalScope
{
    CurrentUserOnly,
    AllUsersAndProvisioned
}

[Flags]
public enum TweakImpactFlags
{
    None = 0,
    AffectsSync = 1 << 0,
    AffectsSearch = 1 << 1,
    AffectsRunningSoftware = 1 << 2
}

public sealed class TweakExecutionContext
{
    public AppxRemovalScope AppxScope { get; set; } = AppxRemovalScope.CurrentUserOnly;
    public IReadOnlyList<int> SelectedDnsAdapterIndices { get; set; } = [];
}

public sealed record AutoSetupConfigContext(
    PresetProfile Preset,
    IReadOnlyList<TweakItem> SelectedTweaks,
    IReadOnlyList<NetworkAdapterInfo> AvailableAdapters,
    string SystemDriveLetter,
    bool HasHighImpactTweaks);

public sealed record AutoSetupConfigResult(
    bool Confirmed,
    bool ApplyDns,
    string DnsPresetTag,                      // "CF", "GG", "AG", "DHCP", or ""
    IReadOnlyList<int> SelectedAdapterIndices,
    AppxRemovalScope AppxScope,
    bool RunCleanup,
    bool IncludeWindowsOld,
    bool IncludeResetBase);

public sealed record CleanupTargetPreviewItem(
    string Id,
    string Title,
    IReadOnlyList<string> ResolvedPaths,
    double EstimatedMb,
    bool IsDestructive);

public sealed record CleanupScopePreview(
    string SystemDriveLetter,
    IReadOnlyList<WindowsInstallationInfo> Installations,
    IReadOnlyList<CleanupTargetPreviewItem> Targets,
    bool IncludeResetBase,
    bool IncludeCompactOs,
    double TotalEstimatedMb,
    bool RequiresExplicitOptIn,
    IReadOnlyList<string> Warnings);
