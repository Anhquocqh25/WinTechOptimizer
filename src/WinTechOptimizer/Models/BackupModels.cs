using Microsoft.Win32;

namespace WinTechOptimizer.Models;

public enum BackupDomain
{
    Registry,
    Service,
    ScheduledTask,
    Dns,
    Power
}

public sealed record BackupTargetSpec(
    BackupDomain Domain,
    RegistryHive Hive = RegistryHive.LocalMachine,
    RegistryView View = RegistryView.Registry64,
    string SubKey = "",
    string ValueName = "",
    string TargetName = "",       // ServiceName, TaskFullPath, or Power key ("Scheme" | "Hibernate" | "DynamicTick")
    int InterfaceIndex = 0);

public sealed class RegistryValueBackup
{
    public RegistryHive Hive { get; set; }
    public RegistryView View { get; set; } = RegistryView.Registry64;
    public string SubKey { get; set; } = string.Empty;
    public string ValueName { get; set; } = string.Empty;
    public bool KeyExistedBefore { get; set; }
    public bool ExistedBefore { get; set; }
    public RegistryValueKind OriginalKind { get; set; } = RegistryValueKind.DWord;
    public string? OriginalValueJson { get; set; }   // serialized int / string / byte[] (Base64)
}

public sealed class ServiceBackup
{
    public string ServiceName { get; set; } = string.Empty;
    public bool ExistedBefore { get; set; }
    public int? OriginalStartValue { get; set; }     // 2=auto, 3=demand, 4=disabled
    public string OriginalStartType { get; set; } = "Manual";
    public string OriginalStatus { get; set; } = "Stopped";
}

public sealed class ScheduledTaskBackup
{
    public string TaskFullPath { get; set; } = string.Empty;
    public bool ExistedBefore { get; set; }
    public string OriginalState { get; set; } = "Ready";
}

public sealed class DnsAdapterBackup
{
    public int InterfaceIndex { get; set; }
    public string AdapterName { get; set; } = string.Empty;
    public bool WasDhcp { get; set; }
    public string[] OriginalServers { get; set; } = [];
}

public sealed class PowerStateBackup
{
    public string? OriginalActiveSchemeGuid { get; set; }
    public bool? OriginalHibernateEnabled { get; set; }
    public string? OriginalBcdDynamicTick { get; set; } // "Yes", "No", or null (not set)
}

public sealed class TweakBackupEntry
{
    public string TweakId { get; set; } = string.Empty;
    public DateTime CapturedAtUtc { get; set; } = DateTime.UtcNow;
    public bool IsReverted { get; set; }
    public List<RegistryValueBackup> RegistryValues { get; set; } = [];
    public List<ServiceBackup> Services { get; set; } = [];
    public List<ScheduledTaskBackup> ScheduledTasks { get; set; } = [];
    public List<DnsAdapterBackup> DnsAdapters { get; set; } = [];
    public PowerStateBackup? PowerState { get; set; }
}

public sealed class BackupSession
{
    public string SessionId { get; set; } = string.Empty;
    public DateTime CreatedAtUtc { get; set; } = DateTime.UtcNow;
    public string Trigger { get; set; } = "Batch"; // "SingleToggle" | "Batch" | "AutoSetup" | "Manual" | "Cli" | "Dns" | "Service" | "Task"
    public string SystemDriveLetter { get; set; } = "C";
    public List<TweakBackupEntry> Entries { get; set; } = [];
}
