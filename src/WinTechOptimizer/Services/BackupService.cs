using System.IO;
using System.Text;
using System.Text.Json;
using System.Text.RegularExpressions;
using Microsoft.Win32;
using WinTechOptimizer.Models;

namespace WinTechOptimizer.Services;

public sealed partial class BackupService : IBackupService
{
    private const string DynamicTickAbsentSentinel = "__ABSENT__";
    private static readonly JsonSerializerOptions JsonOpts = new() { WriteIndented = true };
    private static readonly BackupService _instance = new();
    private readonly object _sync = new();

    private readonly Func<IRegistryAccessor> _registryFactory;
    private readonly Func<ICommandRunner> _commandRunnerFactory;
    private readonly Func<ISystemEnvironment> _environmentFactory;
    private readonly string? _backupsRootOverride;

    static BackupService()
    {
        SystemCommandHelper.Backup ??= _instance;
    }

    public static BackupService Instance
    {
        get
        {
            SystemCommandHelper.Backup ??= _instance;
            return _instance;
        }
    }

    private BackupService()
        : this(
            () => SystemCommandHelper.Registry,
            () => SystemCommandHelper.CommandRunner,
            () => SystemCommandHelper.Environment,
            null)
    {
    }

    public BackupService(
        IRegistryAccessor registry,
        ICommandRunner commandRunner,
        ISystemEnvironment environment,
        string? backupsRoot = null)
        : this(() => registry, () => commandRunner, () => environment, backupsRoot)
    {
    }

    private BackupService(
        Func<IRegistryAccessor> registryFactory,
        Func<ICommandRunner> commandRunnerFactory,
        Func<ISystemEnvironment> environmentFactory,
        string? backupsRootOverride)
    {
        _registryFactory = registryFactory;
        _commandRunnerFactory = commandRunnerFactory;
        _environmentFactory = environmentFactory;
        _backupsRootOverride = backupsRootOverride;
    }

    public string GetBackupsRootPath()
    {
        if (!string.IsNullOrWhiteSpace(_backupsRootOverride))
            return _backupsRootOverride;

        var baseDir = _environmentFactory().GetAppBaseDirectory();
        if (string.IsNullOrWhiteSpace(baseDir))
            baseDir = AppContext.BaseDirectory;

        return Path.Combine(baseDir, "Backups");
    }

    public static string GetBackupRoot() => Instance.GetBackupsRootPath();

    public static (bool Success, string Message) CreateBackupBeforeOptimize()
    {
        var result = Instance.CreateManualBackup(includeRestorePoint: true);
        return (result.IsSuccessOrReboot, result.Message);
    }

    public BackupSession CreateSession(string trigger)
    {
        var env = _environmentFactory();
        var driveLetter = env.GetSystemDriveLetter();
        if (string.IsNullOrWhiteSpace(driveLetter))
            driveLetter = "C";

        var sessionId = $"{DateTime.UtcNow:yyyyMMdd_HHmmss_fff}_{Guid.NewGuid().ToString("N")[..6]}";
        return new BackupSession
        {
            SessionId = sessionId,
            CreatedAtUtc = DateTime.UtcNow,
            Trigger = string.IsNullOrWhiteSpace(trigger) ? "Batch" : trigger,
            SystemDriveLetter = driveLetter
        };
    }

    public TweakBackupEntry CapturePreChangeSnapshot(
        BackupSession session,
        string tweakId,
        IEnumerable<BackupTargetSpec> targets)
    {
        ArgumentNullException.ThrowIfNull(session);
        ArgumentNullException.ThrowIfNull(targets);

        var entry = session.Entries.FirstOrDefault(e =>
            string.Equals(e.TweakId, tweakId, StringComparison.OrdinalIgnoreCase) && !e.IsReverted);

        if (entry is null)
        {
            entry = new TweakBackupEntry
            {
                TweakId = tweakId,
                CapturedAtUtc = DateTime.UtcNow
            };
            session.Entries.Add(entry);
        }

        var reg = _registryFactory();
        var runner = _commandRunnerFactory();

        foreach (var target in targets)
        {
            switch (target.Domain)
            {
                case BackupDomain.Registry:
                    CaptureRegistryTarget(reg, entry, target);
                    break;
                case BackupDomain.Service:
                    CaptureServiceTarget(reg, runner, entry, target.TargetName);
                    break;
                case BackupDomain.ScheduledTask:
                    CaptureScheduledTaskTarget(runner, entry, target.TargetName);
                    break;
                case BackupDomain.Dns:
                    CaptureDnsTarget(runner, entry, target.InterfaceIndex);
                    break;
                case BackupDomain.Power:
                    CapturePowerTarget(reg, runner, entry, target.TargetName);
                    break;
            }
        }

        return entry;
    }

    public void RecordDnsBackup(BackupSession session, IReadOnlyList<DnsAdapterBackup> adapters)
    {
        ArgumentNullException.ThrowIfNull(session);
        ArgumentNullException.ThrowIfNull(adapters);

        var entry = session.Entries.FirstOrDefault(e =>
            string.Equals(e.TweakId, "dns", StringComparison.OrdinalIgnoreCase) && !e.IsReverted);

        if (entry is null)
        {
            entry = new TweakBackupEntry
            {
                TweakId = "dns",
                CapturedAtUtc = DateTime.UtcNow
            };
            session.Entries.Add(entry);
        }

        foreach (var adapter in adapters)
        {
            if (entry.DnsAdapters.Any(a => a.InterfaceIndex == adapter.InterfaceIndex))
                continue;

            entry.DnsAdapters.Add(new DnsAdapterBackup
            {
                InterfaceIndex = adapter.InterfaceIndex,
                AdapterName = adapter.AdapterName,
                WasDhcp = adapter.WasDhcp,
                OriginalServers = adapter.OriginalServers.ToArray()
            });
        }
    }

    public void SaveSession(BackupSession session)
    {
        ArgumentNullException.ThrowIfNull(session);

        lock (_sync)
        {
            var sessionDir = Path.Combine(GetBackupsRootPath(), SanitizeSessionId(session.SessionId));
            Directory.CreateDirectory(sessionDir);
            var snapshotPath = Path.Combine(sessionDir, "snapshot.json");
            File.WriteAllText(snapshotPath, JsonSerializer.Serialize(session, JsonOpts));
        }
    }

    public OperationResult RestoreTweakBackup(string tweakId)
    {
        if (string.IsNullOrWhiteSpace(tweakId))
            return new OperationResult(ExecutionStatus.Failed, "Tweak ID cannot be empty.", -1);

        var sessions = LoadAllSessions();
        foreach (var session in sessions)
        {
            var entry = session.Entries.LastOrDefault(e =>
                string.Equals(e.TweakId, tweakId, StringComparison.OrdinalIgnoreCase) && !e.IsReverted);
            if (entry is null) continue;

            var result = RestoreEntry(entry);
            if (result.IsSuccessOrReboot)
            {
                entry.IsReverted = true;
                SaveSession(session);
            }
            return result;
        }

        return new OperationResult(
            ExecutionStatus.Skipped,
            $"No un-reverted backup snapshot found for '{tweakId}'.");
    }

    public IReadOnlyList<DnsAdapterBackup> GetLatestDnsBackup()
    {
        var sessions = LoadAllSessions();

        foreach (var session in sessions)
        {
            var entry = session.Entries.LastOrDefault(e => e.DnsAdapters.Count > 0 && !e.IsReverted);
            if (entry is not null)
                return entry.DnsAdapters.Select(CloneDnsAdapter).ToList();
        }

        foreach (var session in sessions)
        {
            var entry = session.Entries.LastOrDefault(e => e.DnsAdapters.Count > 0);
            if (entry is not null)
                return entry.DnsAdapters.Select(CloneDnsAdapter).ToList();
        }

        return [];
    }

    public OperationResult RestoreDnsBackup(string? sessionId = null)
    {
        var sessions = LoadAllSessions();
        BackupSession? targetSession = null;
        TweakBackupEntry? targetEntry = null;

        if (!string.IsNullOrWhiteSpace(sessionId))
        {
            targetSession = sessions.FirstOrDefault(s =>
                string.Equals(s.SessionId, sessionId, StringComparison.OrdinalIgnoreCase));
            targetEntry = targetSession?.Entries.LastOrDefault(e => e.DnsAdapters.Count > 0);
        }
        else
        {
            foreach (var session in sessions)
            {
                var entry = session.Entries.LastOrDefault(e => e.DnsAdapters.Count > 0 && !e.IsReverted);
                if (entry is not null)
                {
                    targetSession = session;
                    targetEntry = entry;
                    break;
                }
            }

            if (targetEntry is null)
            {
                foreach (var session in sessions)
                {
                    var entry = session.Entries.LastOrDefault(e => e.DnsAdapters.Count > 0);
                    if (entry is not null)
                    {
                        targetSession = session;
                        targetEntry = entry;
                        break;
                    }
                }
            }
        }

        if (targetSession is null || targetEntry is null || targetEntry.DnsAdapters.Count == 0)
        {
            return new OperationResult(
                ExecutionStatus.Skipped,
                "No DNS backup snapshot found to restore.");
        }

        var errors = new List<string>();
        var runner = _commandRunnerFactory();
        foreach (var adapter in targetEntry.DnsAdapters)
        {
            var res = RestoreSingleDnsAdapter(runner, adapter);
            if (!res.IsSuccessOrReboot)
                errors.Add($"{adapter.AdapterName} (#{adapter.InterfaceIndex}): {res.Message}");
        }

        if (errors.Count > 0)
        {
            return new OperationResult(
                ExecutionStatus.Failed,
                $"Failed to restore DNS on some adapters: {string.Join("; ", errors)}",
                -1);
        }

        targetEntry.IsReverted = true;
        SaveSession(targetSession);

        return new OperationResult(
            ExecutionStatus.Success,
            $"Restored original DNS settings for {targetEntry.DnsAdapters.Count} adapter(s).");
    }

    public OperationResult RestoreSession(string sessionId)
    {
        if (string.IsNullOrWhiteSpace(sessionId))
            return new OperationResult(ExecutionStatus.Failed, "Session ID cannot be empty.", -1);

        var session = LoadAllSessions().FirstOrDefault(s =>
            string.Equals(s.SessionId, sessionId, StringComparison.OrdinalIgnoreCase));
        if (session is null)
            return new OperationResult(ExecutionStatus.Failed, $"Backup session '{sessionId}' not found.", -1);

        var unReverted = session.Entries.Where(e => !e.IsReverted).Reverse().ToList();
        if (unReverted.Count == 0)
            return new OperationResult(ExecutionStatus.Skipped, $"Backup session '{sessionId}' has no pending entries to restore.");

        var errors = new List<string>();
        bool rebootRequired = false;
        int restoredCount = 0;

        foreach (var entry in unReverted)
        {
            var res = RestoreEntry(entry);
            if (res.Status == ExecutionStatus.RebootRequired)
                rebootRequired = true;

            if (res.IsSuccessOrReboot)
            {
                entry.IsReverted = true;
                restoredCount++;
            }
            else if (res.Status == ExecutionStatus.Failed)
            {
                errors.Add($"{entry.TweakId}: {res.Message}");
            }
        }

        SaveSession(session);

        if (errors.Count > 0)
        {
            return new OperationResult(
                ExecutionStatus.Failed,
                $"Restored {restoredCount}/{unReverted.Count} entries with errors: {string.Join("; ", errors)}",
                -1);
        }

        return new OperationResult(
            rebootRequired ? ExecutionStatus.RebootRequired : ExecutionStatus.Success,
            $"Restored {restoredCount} backup entry(ies) from session '{sessionId}'.");
    }

    public OperationResult CreateManualBackup(bool includeRestorePoint = true)
    {
        var env = _environmentFactory();
        var reg = _registryFactory();
        var runner = _commandRunnerFactory();

        var driveLetter = env.GetSystemDriveLetter();
        if (string.IsNullOrWhiteSpace(driveLetter))
            driveLetter = "C";
        driveLetter = char.ToUpperInvariant(driveLetter.Trim().TrimEnd('\\', ':')[0]).ToString();

        var session = CreateSession("Manual");
        var backupDir = Path.Combine(GetBackupsRootPath(), SanitizeSessionId(session.SessionId));
        Directory.CreateDirectory(backupDir);

        var exports = new (RegistryHive Hive, string SubKey, string RegPath, string FileName)[]
        {
            (RegistryHive.LocalMachine, @"SOFTWARE\Policies\Microsoft\Windows", @"HKLM\SOFTWARE\Policies\Microsoft\Windows", "Policies_Windows.reg"),
            (RegistryHive.CurrentUser, @"Software\Microsoft\Windows\CurrentVersion\Explorer", @"HKCU\Software\Microsoft\Windows\CurrentVersion\Explorer", "Explorer_HKCU.reg"),
            (RegistryHive.LocalMachine, @"SYSTEM\CurrentControlSet\Control\Session Manager\Power", @"HKLM\SYSTEM\CurrentControlSet\Control\Session Manager\Power", "Power_HKLM.reg")
        };

        var exportErrors = new List<string>();
        int exportedCount = 0;

        foreach (var exp in exports)
        {
            var outFile = Path.Combine(backupDir, exp.FileName);
            var res = runner.Run(new ProcessRunRequest(
                "reg.exe",
                $"export \"{exp.RegPath}\" \"{outFile}\" /y",
                TimeoutMs: 15_000));

            if (res.ExitCode == 0 && !res.TimedOut && !res.Cancelled)
            {
                exportedCount++;
            }
            else if (!reg.KeyExists(exp.Hive, RegistryView.Registry64, exp.SubKey) &&
                     (res.Error.Contains("unable to find", StringComparison.OrdinalIgnoreCase) ||
                      res.Output.Contains("unable to find", StringComparison.OrdinalIgnoreCase)))
            {
                // Optional branch absent on clean OS; do not fail whole backup if missing
            }
            else
            {
                var err = string.IsNullOrWhiteSpace(res.Error) ? res.Output : res.Error;
                exportErrors.Add($"{exp.RegPath} (exit {res.ExitCode}: {err})");
            }
        }

        SaveSession(session);

        if (exportErrors.Count > 0)
        {
            return new OperationResult(
                ExecutionStatus.Failed,
                $"Registry export failed at {backupDir}: {string.Join("; ", exportErrors)}",
                -1,
                Details: backupDir);
        }

        if (!includeRestorePoint)
        {
            return new OperationResult(
                ExecutionStatus.Success,
                $"Registry backup saved at {backupDir} ({exportedCount} branch(es) exported).",
                0,
                Details: backupDir);
        }

        var psScript = $@"
Enable-ComputerRestore -Drive '{driveLetter}:\' -ErrorAction SilentlyContinue
Checkpoint-Computer -Description 'WinTechOptimizer_PreOptimize' -RestorePointType 'MODIFY_SETTINGS' -ErrorAction Stop
";
        var rpRes = RunPowerShell(runner, psScript, timeoutMs: 45_000);
        if (rpRes.ExitCode == 0 && !rpRes.TimedOut && !rpRes.Cancelled)
        {
            return new OperationResult(
                ExecutionStatus.Success,
                $"Backup Registry ({driveLetter}:) & Restore Point created at {backupDir}",
                0,
                rpRes.WasLongRunning,
                Details: backupDir);
        }

        var rpErr = string.IsNullOrWhiteSpace(rpRes.Error) ? rpRes.Output : rpRes.Error;
        return new OperationResult(
            ExecutionStatus.Failed,
            $"Registry backup saved at {backupDir}, but Restore Point failed on {driveLetter}:\\ ({rpErr})",
            rpRes.ExitCode == 0 ? -1 : rpRes.ExitCode,
            rpRes.WasLongRunning,
            Details: backupDir);
    }

    private void CaptureRegistryTarget(IRegistryAccessor reg, TweakBackupEntry entry, BackupTargetSpec target)
    {
        if (string.IsNullOrWhiteSpace(target.SubKey)) return;

        bool alreadyCaptured = entry.RegistryValues.Any(v =>
            v.Hive == target.Hive &&
            v.View == target.View &&
            string.Equals(v.SubKey, target.SubKey, StringComparison.OrdinalIgnoreCase) &&
            string.Equals(v.ValueName, target.ValueName, StringComparison.OrdinalIgnoreCase));
        if (alreadyCaptured) return;

        bool keyExisted = reg.KeyExists(target.Hive, target.View, target.SubKey);
        var snap = keyExisted
            ? reg.ReadValue(target.Hive, target.View, target.SubKey, target.ValueName)
            : null;

        bool existedBefore = snap is { Exists: true };
        var kind = snap?.Kind ?? RegistryValueKind.DWord;

        entry.RegistryValues.Add(new RegistryValueBackup
        {
            Hive = target.Hive,
            View = target.View,
            SubKey = target.SubKey,
            ValueName = target.ValueName,
            KeyExistedBefore = keyExisted,
            ExistedBefore = existedBefore,
            OriginalKind = kind,
            OriginalValueJson = existedBefore ? SerializeRegistryValue(snap!.Value, kind) : null
        });
    }

    private static void CaptureServiceTarget(
        IRegistryAccessor reg,
        ICommandRunner runner,
        TweakBackupEntry entry,
        string serviceName)
    {
        if (string.IsNullOrWhiteSpace(serviceName)) return;
        if (entry.Services.Any(s => string.Equals(s.ServiceName, serviceName, StringComparison.OrdinalIgnoreCase)))
            return;

        var subKey = $@"SYSTEM\CurrentControlSet\Services\{serviceName}";
        bool keyExists = reg.KeyExists(RegistryHive.LocalMachine, RegistryView.Registry64, subKey);
        var startSnap = keyExists
            ? reg.ReadValue(RegistryHive.LocalMachine, RegistryView.Registry64, subKey, "Start")
            : null;

        int? startValue = null;
        if (startSnap is { Exists: true, Value: not null })
        {
            try { startValue = Convert.ToInt32(startSnap.Value); }
            catch { }
        }

        var queryRes = runner.Run(new ProcessRunRequest("sc.exe", $"query \"{serviceName}\"", TimeoutMs: 10_000));
        bool serviceExists = keyExists || (queryRes.ExitCode == 0 && !queryRes.TimedOut && !queryRes.Cancelled);

        if (serviceExists && !startValue.HasValue)
        {
            var qcRes = runner.Run(new ProcessRunRequest("sc.exe", $"qc \"{serviceName}\"", TimeoutMs: 10_000));
            if (qcRes.ExitCode == 0 && !string.IsNullOrWhiteSpace(qcRes.Output))
                startValue = ParseStartValueFromScQc(qcRes.Output);
        }

        string startType = startValue switch
        {
            2 => "Automatic",
            3 => "Manual",
            4 => "Disabled",
            0 or 1 => "Automatic",
            _ => "Manual"
        };

        string status = ParseServiceStatus(queryRes.Output);

        entry.Services.Add(new ServiceBackup
        {
            ServiceName = serviceName,
            ExistedBefore = serviceExists,
            OriginalStartValue = startValue,
            OriginalStartType = startType,
            OriginalStatus = status
        });
    }

    private static void CaptureScheduledTaskTarget(
        ICommandRunner runner,
        TweakBackupEntry entry,
        string taskFullPath)
    {
        if (string.IsNullOrWhiteSpace(taskFullPath)) return;
        if (entry.ScheduledTasks.Any(t => string.Equals(t.TaskFullPath, taskFullPath, StringComparison.OrdinalIgnoreCase)))
            return;

        var queryRes = runner.Run(new ProcessRunRequest(
            "schtasks.exe",
            $"/Query /TN \"{taskFullPath}\" /FO LIST",
            TimeoutMs: 10_000));

        bool existed = queryRes.ExitCode == 0 && !queryRes.TimedOut && !queryRes.Cancelled;
        string state = existed ? ParseScheduledTaskState(queryRes.Output) : "Ready";

        entry.ScheduledTasks.Add(new ScheduledTaskBackup
        {
            TaskFullPath = taskFullPath,
            ExistedBefore = existed,
            OriginalState = state
        });
    }

    private static void CaptureDnsTarget(
        ICommandRunner runner,
        TweakBackupEntry entry,
        int interfaceIndex)
    {
        if (interfaceIndex > 0 && entry.DnsAdapters.Any(a => a.InterfaceIndex == interfaceIndex))
            return;

        var filter = interfaceIndex > 0
            ? $"$_.ifIndex -eq {interfaceIndex}"
            : "$_.Status -eq 'Up'";

        var script = $@"
$adapters = @(Get-NetAdapter | Where-Object {{ {filter} }} | ForEach-Object {{
    $idx = [int]$_.ifIndex
    $guid = $_.InterfaceGuid
    $regPath = ""HKLM:\SYSTEM\CurrentControlSet\Services\Tcpip\Parameters\Interfaces\$guid""
    $ns = (Get-ItemProperty -Path $regPath -Name 'NameServer' -ErrorAction SilentlyContinue).NameServer
    $dns = Get-DnsClientServerAddress -InterfaceIndex $idx -AddressFamily IPv4 -ErrorAction SilentlyContinue
    $servers = if ($dns -and $dns.ServerAddresses) {{ @($dns.ServerAddresses) }} else {{ @() }}
    $wasDhcp = [string]::IsNullOrWhiteSpace($ns)
    [PSCustomObject]@{{
        InterfaceIndex = $idx
        AdapterName = $_.Name
        WasDhcp = [bool]$wasDhcp
        OriginalServers = $servers
    }}
}})
$adapters | ConvertTo-Json -Depth 4 -Compress
";
        var res = RunPowerShell(runner, script, timeoutMs: 15_000);
        if (res.ExitCode != 0 || string.IsNullOrWhiteSpace(res.Output))
            return;

        try
        {
            using var doc = JsonDocument.Parse(res.Output);
            var elements = doc.RootElement.ValueKind == JsonValueKind.Array
                ? doc.RootElement.EnumerateArray().ToList()
                : doc.RootElement.ValueKind == JsonValueKind.Object ? [doc.RootElement] : [];

            foreach (var el in elements)
            {
                if (!el.TryGetProperty("InterfaceIndex", out var idxEl) || !idxEl.TryGetInt32(out int idx))
                    continue;
                if (entry.DnsAdapters.Any(a => a.InterfaceIndex == idx))
                    continue;

                var name = el.TryGetProperty("AdapterName", out var nameEl) ? nameEl.GetString() ?? $"Adapter {idx}" : $"Adapter {idx}";
                var wasDhcp = el.TryGetProperty("WasDhcp", out var dhcpEl) && dhcpEl.ValueKind == JsonValueKind.True;
                var servers = new List<string>();
                if (el.TryGetProperty("OriginalServers", out var srvEl) && srvEl.ValueKind == JsonValueKind.Array)
                {
                    foreach (var s in srvEl.EnumerateArray())
                    {
                        var val = s.GetString();
                        if (!string.IsNullOrWhiteSpace(val))
                            servers.Add(val);
                    }
                }

                entry.DnsAdapters.Add(new DnsAdapterBackup
                {
                    InterfaceIndex = idx,
                    AdapterName = name,
                    WasDhcp = wasDhcp,
                    OriginalServers = servers.ToArray()
                });
            }
        }
        catch
        {
            // Ignore malformed JSON from PowerShell
        }
    }

    private static void CapturePowerTarget(
        IRegistryAccessor reg,
        ICommandRunner runner,
        TweakBackupEntry entry,
        string targetName)
    {
        entry.PowerState ??= new PowerStateBackup();

        bool captureAll = string.IsNullOrWhiteSpace(targetName);

        if (captureAll || targetName.Equals("Scheme", StringComparison.OrdinalIgnoreCase) || targetName.Equals("ActiveScheme", StringComparison.OrdinalIgnoreCase))
        {
            if (string.IsNullOrWhiteSpace(entry.PowerState.OriginalActiveSchemeGuid))
            {
                var res = runner.Run(new ProcessRunRequest("powercfg.exe", "/getactivescheme", TimeoutMs: 10_000));
                if (res.ExitCode == 0 && !string.IsNullOrWhiteSpace(res.Output))
                {
                    var match = GuidRegex().Match(res.Output);
                    if (match.Success)
                        entry.PowerState.OriginalActiveSchemeGuid = match.Value;
                }
            }
        }

        if (captureAll || targetName.Equals("Hibernate", StringComparison.OrdinalIgnoreCase) || targetName.Equals("HibernateEnabled", StringComparison.OrdinalIgnoreCase))
        {
            if (!entry.PowerState.OriginalHibernateEnabled.HasValue)
            {
                var snap = reg.ReadValue(
                    RegistryHive.LocalMachine,
                    RegistryView.Registry64,
                    @"SYSTEM\CurrentControlSet\Control\Power",
                    "HibernateEnabled");
                if (snap is { Exists: true, Value: not null })
                {
                    try { entry.PowerState.OriginalHibernateEnabled = Convert.ToInt32(snap.Value) != 0; }
                    catch { }
                }
            }
        }

        if (captureAll || targetName.Equals("DynamicTick", StringComparison.OrdinalIgnoreCase) || targetName.Equals("BcdDynamicTick", StringComparison.OrdinalIgnoreCase))
        {
            if (entry.PowerState.OriginalBcdDynamicTick is null)
            {
                var res = runner.Run(new ProcessRunRequest("bcdedit.exe", "/enum {current}", TimeoutMs: 10_000));
                if (res.ExitCode == 0 && !string.IsNullOrWhiteSpace(res.Output))
                {
                    entry.PowerState.OriginalBcdDynamicTick = ParseBcdDynamicTick(res.Output) ?? DynamicTickAbsentSentinel;
                }
            }
        }
    }

    private OperationResult RestoreEntry(TweakBackupEntry entry)
    {
        var reg = _registryFactory();
        var runner = _commandRunnerFactory();
        var errors = new List<string>();
        bool rebootRequired = false;

        // 1. Registry: restore values in reverse order, then delete newly-created empty keys ONLY
        for (int i = entry.RegistryValues.Count - 1; i >= 0; i--)
        {
            var v = entry.RegistryValues[i];
            try
            {
                if (v.ExistedBefore)
                {
                    var restoredVal = DeserializeRegistryValue(v.OriginalValueJson, v.OriginalKind);
                    reg.SetValue(v.Hive, v.View, v.SubKey, v.ValueName, restoredVal, v.OriginalKind);
                }
                else
                {
                    reg.DeleteValue(v.Hive, v.View, v.SubKey, v.ValueName);
                }
            }
            catch (Exception ex)
            {
                errors.Add($@"Registry {v.Hive}\{v.SubKey}\{v.ValueName}: {ex.Message}");
            }
        }

        for (int i = entry.RegistryValues.Count - 1; i >= 0; i--)
        {
            var v = entry.RegistryValues[i];
            if (!v.ExistedBefore && !v.KeyExistedBefore)
            {
                try
                {
                    reg.DeleteKeyIfEmpty(v.Hive, v.View, v.SubKey);
                }
                catch
                {
                    // Never fail restore if a shared or non-empty key cannot be pruned
                }
            }
        }

        // 2. Services
        foreach (var svc in entry.Services)
        {
            if (!svc.ExistedBefore) continue;
            var svcRes = RestoreSingleService(runner, svc);
            if (svcRes.Status == ExecutionStatus.RebootRequired) rebootRequired = true;
            if (!svcRes.IsSuccessOrReboot)
                errors.Add($"Service '{svc.ServiceName}': {svcRes.Message}");
        }

        // 3. Scheduled Tasks
        foreach (var task in entry.ScheduledTasks)
        {
            if (!task.ExistedBefore) continue;
            var flag = task.OriginalState.Equals("Disabled", StringComparison.OrdinalIgnoreCase) ? "/Disable" : "/Enable";
            var res = runner.Run(new ProcessRunRequest(
                "schtasks.exe",
                $"/Change /TN \"{task.TaskFullPath}\" {flag}",
                TimeoutMs: 10_000));
            if (res.ExitCode != 0 || res.TimedOut || res.Cancelled)
            {
                var err = string.IsNullOrWhiteSpace(res.Error) ? res.Output : res.Error;
                errors.Add($"Task '{task.TaskFullPath}': {err}");
            }
        }

        // 4. DNS
        foreach (var adapter in entry.DnsAdapters)
        {
            var dnsRes = RestoreSingleDnsAdapter(runner, adapter);
            if (!dnsRes.IsSuccessOrReboot)
                errors.Add($"DNS '{adapter.AdapterName}': {dnsRes.Message}");
        }

        // 5. Power
        if (entry.PowerState is not null)
        {
            var powerRes = RestorePowerState(runner, entry.TweakId, entry.PowerState);
            if (powerRes.Status == ExecutionStatus.RebootRequired) rebootRequired = true;
            if (!powerRes.IsSuccessOrReboot)
                errors.Add($"Power: {powerRes.Message}");
        }

        if (errors.Count > 0)
        {
            return new OperationResult(
                ExecutionStatus.Failed,
                $"Restore failed for '{entry.TweakId}': {string.Join("; ", errors)}",
                -1);
        }

        return new OperationResult(
            rebootRequired ? ExecutionStatus.RebootRequired : ExecutionStatus.Success,
            $"Restored backup for '{entry.TweakId}'.");
    }

    private static OperationResult RestoreSingleService(ICommandRunner runner, ServiceBackup svc)
    {
        var scType = svc.OriginalStartValue switch
        {
            2 => "auto",
            3 => "demand",
            4 => "disabled",
            _ => svc.OriginalStartType.ToLowerInvariant() switch
            {
                "automatic" or "auto" => "auto",
                "disabled" => "disabled",
                _ => "demand"
            }
        };

        var cfgRes = runner.Run(new ProcessRunRequest(
            "sc.exe",
            $"config \"{svc.ServiceName}\" start= {scType}",
            TimeoutMs: 15_000));
        if (cfgRes.TimedOut || cfgRes.Cancelled || (cfgRes.ExitCode != 0 && cfgRes.ExitCode != 3010 && cfgRes.ExitCode != 1641))
        {
            var err = string.IsNullOrWhiteSpace(cfgRes.Error) ? cfgRes.Output : cfgRes.Error;
            return new OperationResult(cfgRes.ToExecutionStatus(), err, cfgRes.ExitCode, cfgRes.WasLongRunning);
        }

        bool rebootRequired = cfgRes.ExitCode is 3010 or 1641;

        var queryRes = runner.Run(new ProcessRunRequest("sc.exe", $"query \"{svc.ServiceName}\"", TimeoutMs: 10_000));
        var currentStatus = ParseServiceStatus(queryRes.Output);

        if (svc.OriginalStatus.Equals("Running", StringComparison.OrdinalIgnoreCase))
        {
            if (!currentStatus.Equals("Running", StringComparison.OrdinalIgnoreCase))
            {
                var startRes = runner.Run(new ProcessRunRequest("sc.exe", $"start \"{svc.ServiceName}\"", TimeoutMs: 15_000));
                if (startRes.ExitCode != 0 && startRes.ExitCode != 1056)
                {
                    var err = string.IsNullOrWhiteSpace(startRes.Error) ? startRes.Output : startRes.Error;
                    return new OperationResult(ExecutionStatus.Failed, err, startRes.ExitCode);
                }
            }
        }
        else if (svc.OriginalStatus.Equals("Stopped", StringComparison.OrdinalIgnoreCase))
        {
            if (currentStatus.Equals("Running", StringComparison.OrdinalIgnoreCase))
            {
                var stopRes = runner.Run(new ProcessRunRequest("sc.exe", $"stop \"{svc.ServiceName}\"", TimeoutMs: 15_000));
                if (stopRes.ExitCode != 0 && stopRes.ExitCode != 1062)
                {
                    var err = string.IsNullOrWhiteSpace(stopRes.Error) ? stopRes.Output : stopRes.Error;
                    return new OperationResult(ExecutionStatus.Failed, err, stopRes.ExitCode);
                }
            }
        }

        return new OperationResult(
            rebootRequired ? ExecutionStatus.RebootRequired : ExecutionStatus.Success,
            $"Restored service '{svc.ServiceName}' ({scType}, {svc.OriginalStatus}).");
    }

    private static OperationResult RestoreSingleDnsAdapter(ICommandRunner runner, DnsAdapterBackup adapter)
    {
        string script;
        if (adapter.WasDhcp || adapter.OriginalServers.Length == 0)
        {
            script = $@"
Set-DnsClientServerAddress -InterfaceIndex {adapter.InterfaceIndex} -ResetServerAddresses -ErrorAction Stop
ipconfig /flushdns | Out-Null
";
        }
        else
        {
            var formattedServers = string.Join(",", adapter.OriginalServers.Select(s => $"'{SystemCommandHelper.EscapePowerShellSingleQuoted(s)}'"));
            script = $@"
Set-DnsClientServerAddress -InterfaceIndex {adapter.InterfaceIndex} -ServerAddresses @({formattedServers}) -ErrorAction Stop
ipconfig /flushdns | Out-Null
";
        }

        var res = RunPowerShell(runner, script, timeoutMs: 15_000);
        if (res.ExitCode != 0 || res.TimedOut || res.Cancelled)
        {
            var err = string.IsNullOrWhiteSpace(res.Error) ? res.Output : res.Error;
            return new OperationResult(res.ToExecutionStatus(), err, res.ExitCode, res.WasLongRunning);
        }

        return new OperationResult(ExecutionStatus.Success, $"Restored DNS on adapter {adapter.AdapterName}.");
    }

    private static OperationResult RestorePowerState(ICommandRunner runner, string tweakId, PowerStateBackup power)
    {
        var errors = new List<string>();

        if (!string.IsNullOrWhiteSpace(power.OriginalActiveSchemeGuid))
        {
            var res = runner.Run(new ProcessRunRequest(
                "powercfg.exe",
                $"/setactive {power.OriginalActiveSchemeGuid}",
                TimeoutMs: 10_000));
            if (res.ExitCode != 0 || res.TimedOut || res.Cancelled)
            {
                var err = string.IsNullOrWhiteSpace(res.Error) ? res.Output : res.Error;
                errors.Add($"powercfg /setactive: {err}");
            }
        }

        if (power.OriginalHibernateEnabled.HasValue)
        {
            var mode = power.OriginalHibernateEnabled.Value ? "on" : "off";
            var res = runner.Run(new ProcessRunRequest(
                "powercfg.exe",
                $"/hibernate {mode}",
                TimeoutMs: 10_000));
            if (res.ExitCode != 0 || res.TimedOut || res.Cancelled)
            {
                var err = string.IsNullOrWhiteSpace(res.Error) ? res.Output : res.Error;
                errors.Add($"powercfg /hibernate {mode}: {err}");
            }
        }

        if (string.Equals(power.OriginalBcdDynamicTick, DynamicTickAbsentSentinel, StringComparison.OrdinalIgnoreCase) ||
            (string.IsNullOrWhiteSpace(power.OriginalBcdDynamicTick) && ShouldDeleteDynamicTickValue(tweakId)))
        {
            var res = runner.Run(new ProcessRunRequest(
                "bcdedit.exe",
                "/deletevalue disabledynamictick",
                TimeoutMs: 10_000));
            if (res.ExitCode != 0 &&
                !res.Error.Contains("not found", StringComparison.OrdinalIgnoreCase) &&
                !res.Output.Contains("not found", StringComparison.OrdinalIgnoreCase))
            {
                var err = string.IsNullOrWhiteSpace(res.Error) ? res.Output : res.Error;
                errors.Add($"bcdedit /deletevalue disabledynamictick: {err}");
            }
        }
        else if (!string.IsNullOrWhiteSpace(power.OriginalBcdDynamicTick))
        {
            var val = power.OriginalBcdDynamicTick.Equals("Yes", StringComparison.OrdinalIgnoreCase) ? "yes" : "no";
            var res = runner.Run(new ProcessRunRequest(
                "bcdedit.exe",
                $"/set disabledynamictick {val}",
                TimeoutMs: 10_000));
            if (res.ExitCode != 0 || res.TimedOut || res.Cancelled)
            {
                var err = string.IsNullOrWhiteSpace(res.Error) ? res.Output : res.Error;
                errors.Add($"bcdedit /set disabledynamictick {val}: {err}");
            }
        }

        return errors.Count > 0
            ? new OperationResult(ExecutionStatus.Failed, string.Join("; ", errors), -1)
            : new OperationResult(ExecutionStatus.Success, "Power state restored.");
    }

    private static bool ShouldDeleteDynamicTickValue(string tweakId) =>
        !string.IsNullOrWhiteSpace(tweakId) &&
        tweakId.Contains("dynamictick", StringComparison.OrdinalIgnoreCase);

    private List<BackupSession> LoadAllSessions()
    {
        var list = new List<BackupSession>();
        var root = GetBackupsRootPath();
        if (!Directory.Exists(root)) return list;

        lock (_sync)
        {
            foreach (var dir in Directory.GetDirectories(root))
            {
                var snapshotPath = Path.Combine(dir, "snapshot.json");
                if (!File.Exists(snapshotPath)) continue;
                try
                {
                    var json = File.ReadAllText(snapshotPath);
                    var session = JsonSerializer.Deserialize<BackupSession>(json);
                    if (session is not null)
                        list.Add(session);
                }
                catch
                {
                    // Skip corrupted snapshot files without crashing restore
                }
            }
        }

        return list
            .OrderByDescending(s => s.CreatedAtUtc)
            .ThenByDescending(s => s.SessionId, StringComparer.OrdinalIgnoreCase)
            .ToList();
    }

    private static ProcessExecutionResult RunPowerShell(ICommandRunner runner, string script, int timeoutMs)
    {
        var encoded = Convert.ToBase64String(Encoding.Unicode.GetBytes(script));
        return runner.Run(new ProcessRunRequest(
            "powershell.exe",
            $"-NoProfile -NonInteractive -ExecutionPolicy Bypass -EncodedCommand {encoded}",
            TimeoutMs: timeoutMs));
    }

    private static string? SerializeRegistryValue(object? value, RegistryValueKind kind)
    {
        if (value is null) return null;

        return kind switch
        {
            RegistryValueKind.DWord => JsonSerializer.Serialize(value switch
            {
                int i => i,
                uint ui => unchecked((int)ui),
                _ => Convert.ToInt32(value)
            }),
            RegistryValueKind.QWord => JsonSerializer.Serialize(value switch
            {
                long l => l,
                ulong ul => unchecked((long)ul),
                _ => Convert.ToInt64(value)
            }),
            RegistryValueKind.MultiString => JsonSerializer.Serialize(value as string[] ?? [value.ToString() ?? string.Empty]),
            RegistryValueKind.Binary => JsonSerializer.Serialize(Convert.ToBase64String(value as byte[] ?? [])),
            _ => JsonSerializer.Serialize(value.ToString() ?? string.Empty)
        };
    }

    private static object DeserializeRegistryValue(string? json, RegistryValueKind kind)
    {
        if (string.IsNullOrWhiteSpace(json))
        {
            return kind switch
            {
                RegistryValueKind.DWord => 0,
                RegistryValueKind.QWord => 0L,
                RegistryValueKind.MultiString => Array.Empty<string>(),
                RegistryValueKind.Binary => Array.Empty<byte>(),
                _ => string.Empty
            };
        }

        return kind switch
        {
            RegistryValueKind.DWord => DeserializeDWord(json),
            RegistryValueKind.QWord => JsonSerializer.Deserialize<long>(json),
            RegistryValueKind.MultiString => JsonSerializer.Deserialize<string[]>(json) ?? [],
            RegistryValueKind.Binary => Convert.FromBase64String(JsonSerializer.Deserialize<string>(json) ?? string.Empty),
            _ => JsonSerializer.Deserialize<string>(json) ?? string.Empty
        };

        static int DeserializeDWord(string rawJson)
        {
            using var doc = JsonDocument.Parse(rawJson);
            if (doc.RootElement.TryGetInt32(out int i)) return i;
            if (doc.RootElement.TryGetInt64(out long l)) return unchecked((int)l);
            return 0;
        }
    }

    internal static int? ParseStartValueFromScQc(string output)
    {
        if (string.IsNullOrWhiteSpace(output)) return null;
        if (output.Contains("AUTO_START", StringComparison.OrdinalIgnoreCase)) return 2;
        if (output.Contains("DEMAND_START", StringComparison.OrdinalIgnoreCase)) return 3;
        if (output.Contains("DISABLED", StringComparison.OrdinalIgnoreCase)) return 4;
        if (output.Contains("BOOT_START", StringComparison.OrdinalIgnoreCase)) return 0;
        if (output.Contains("SYSTEM_START", StringComparison.OrdinalIgnoreCase)) return 1;
        return null;
    }

    internal static string ParseServiceStatus(string output)
    {
        if (string.IsNullOrWhiteSpace(output)) return "Stopped";
        if (output.Contains("RUNNING", StringComparison.OrdinalIgnoreCase) ||
            output.Contains("START_PENDING", StringComparison.OrdinalIgnoreCase))
            return "Running";
        if (output.Contains("PAUSED", StringComparison.OrdinalIgnoreCase))
            return "Paused";
        return "Stopped";
    }

    internal static string ParseScheduledTaskState(string output)
    {
        if (string.IsNullOrWhiteSpace(output)) return "Ready";

        foreach (var line in output.Split(['\r', '\n'], StringSplitOptions.RemoveEmptyEntries))
        {
            var trimmed = line.Trim();
            if (trimmed.StartsWith("Status:", StringComparison.OrdinalIgnoreCase))
            {
                var value = trimmed["Status:".Length..].Trim();
                if (value.Contains("Disabled", StringComparison.OrdinalIgnoreCase)) return "Disabled";
                if (value.Contains("Running", StringComparison.OrdinalIgnoreCase)) return "Running";
                if (value.Contains("Ready", StringComparison.OrdinalIgnoreCase)) return "Ready";
            }
        }

        if (output.Contains("Disabled", StringComparison.OrdinalIgnoreCase)) return "Disabled";
        if (output.Contains("Running", StringComparison.OrdinalIgnoreCase)) return "Running";
        return "Ready";
    }

    internal static string? ParseBcdDynamicTick(string output)
    {
        if (string.IsNullOrWhiteSpace(output)) return null;

        foreach (var line in output.Split(['\r', '\n'], StringSplitOptions.RemoveEmptyEntries))
        {
            var trimmed = line.Trim();
            if (!trimmed.StartsWith("disabledynamictick", StringComparison.OrdinalIgnoreCase))
                continue;

            var parts = trimmed.Split([' ', '\t'], StringSplitOptions.RemoveEmptyEntries);
            if (parts.Length >= 2)
            {
                if (parts[1].Equals("Yes", StringComparison.OrdinalIgnoreCase)) return "Yes";
                if (parts[1].Equals("No", StringComparison.OrdinalIgnoreCase)) return "No";
            }
        }

        return null;
    }

    private static DnsAdapterBackup CloneDnsAdapter(DnsAdapterBackup a) => new()
    {
        InterfaceIndex = a.InterfaceIndex,
        AdapterName = a.AdapterName,
        WasDhcp = a.WasDhcp,
        OriginalServers = a.OriginalServers.ToArray()
    };

    private static string SanitizeSessionId(string sessionId)
    {
        var invalid = Path.GetInvalidFileNameChars();
        var clean = new string(sessionId.Select(ch => invalid.Contains(ch) ? '_' : ch).ToArray());
        return string.IsNullOrWhiteSpace(clean) ? DateTime.UtcNow.ToString("yyyyMMdd_HHmmss") : clean;
    }

    [GeneratedRegex(@"[0-9a-fA-F]{8}-[0-9a-fA-F]{4}-[0-9a-fA-F]{4}-[0-9a-fA-F]{4}-[0-9a-fA-F]{12}")]
    private static partial Regex GuidRegex();
}
