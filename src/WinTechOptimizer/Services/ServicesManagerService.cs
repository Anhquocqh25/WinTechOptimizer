using System.ComponentModel;
using System.Runtime.CompilerServices;
using System.Text;
using System.Text.Json;
using Microsoft.Win32;
using WinTechOptimizer.Models;

namespace WinTechOptimizer.Services;

public sealed class WindowsServiceItem : INotifyPropertyChanged
{
    private string _status = "Stopped";
    private string _startType = "Manual";

    public required string Name { get; init; }
    public required string DisplayName { get; init; }

    public string Status { get => _status; set { _status = value; OnPropertyChanged(); } }
    public string StartType { get => _startType; set { _startType = value; OnPropertyChanged(); } }

    public event PropertyChangedEventHandler? PropertyChanged;
    private void OnPropertyChanged([CallerMemberName] string? name = null) =>
        PropertyChanged?.Invoke(this, new PropertyChangedEventArgs(name));
}

public sealed class ServicesManagerService
{
    public static ServicesManagerService Instance { get; } = new();

    private readonly Func<IRegistryAccessor> _registryFactory;
    private readonly Func<ICommandRunner> _commandRunnerFactory;
    private readonly Func<IBackupService> _backupFactory;

    private ServicesManagerService()
        : this(
            () => SystemCommandHelper.Registry,
            () => SystemCommandHelper.CommandRunner,
            () => SystemCommandHelper.Backup ?? BackupService.Instance)
    {
    }

    public ServicesManagerService(
        IRegistryAccessor registry,
        ICommandRunner commandRunner,
        IBackupService backupService)
        : this(() => registry, () => commandRunner, () => backupService)
    {
    }

    private ServicesManagerService(
        Func<IRegistryAccessor> registryFactory,
        Func<ICommandRunner> commandRunnerFactory,
        Func<IBackupService> backupFactory)
    {
        _registryFactory = registryFactory;
        _commandRunnerFactory = commandRunnerFactory;
        _backupFactory = backupFactory;
    }

    public static List<WindowsServiceItem> ScanServices() => Instance.ScanAllServices();

    public static void SetServiceStartType(WindowsServiceItem svc, string startType) =>
        _ = SetServiceStartTypeWithResult(svc, startType);

    public static OperationResult SetServiceStartTypeWithResult(WindowsServiceItem svc, string startType) =>
        Instance.SetStartType(svc, startType);

    public static void ToggleStartStop(WindowsServiceItem svc) =>
        _ = ToggleStartStopWithResult(svc);

    public static OperationResult ToggleStartStopWithResult(WindowsServiceItem svc) =>
        Instance.ToggleRunningState(svc);

    public List<WindowsServiceItem> ScanAllServices()
    {
        var runner = _commandRunnerFactory();
        const string script = @"
Get-Service | Select-Object Name, DisplayName, @{Name='Status';Expression={$_.Status.ToString()}}, @{Name='StartType';Expression={$_.StartType.ToString()}} |
Sort-Object DisplayName | ConvertTo-Json -Compress
";
        var res = RunPowerShell(runner, script, 20_000);
        var list = new List<WindowsServiceItem>();
        if (res.ExitCode != 0 || string.IsNullOrWhiteSpace(res.Output))
            return list;

        try
        {
            using var doc = JsonDocument.Parse(res.Output);
            var elements = doc.RootElement.ValueKind == JsonValueKind.Array
                ? doc.RootElement.EnumerateArray().ToList()
                : [doc.RootElement];

            foreach (var el in elements)
            {
                var name = el.GetProperty("Name").GetString() ?? string.Empty;
                var display = el.GetProperty("DisplayName").GetString() ?? name;
                var status = el.GetProperty("Status").GetString() ?? "Unknown";
                var startType = el.GetProperty("StartType").GetString() ?? "Manual";
                if (string.IsNullOrWhiteSpace(name)) continue;

                list.Add(new WindowsServiceItem
                {
                    Name = name,
                    DisplayName = display,
                    Status = status,
                    StartType = startType
                });
            }
        }
        catch
        {
            // Ignore malformed JSON output
        }

        return list;
    }

    public OperationResult SetStartType(WindowsServiceItem svc, string startType)
    {
        ArgumentNullException.ThrowIfNull(svc);

        var normalized = NormalizeStartType(startType);
        if (normalized is null)
            return new OperationResult(ExecutionStatus.Failed, $"Unsupported service start type '{startType}'.", -1);

        var (canonicalStartType, scType) = normalized.Value;

        var reg = _registryFactory();
        var runner = _commandRunnerFactory();
        var backup = _backupFactory();

        var session = backup.CreateSession("Service");
        backup.CapturePreChangeSnapshot(
            session,
            $"service:{svc.Name}",
            [new BackupTargetSpec(BackupDomain.Service, TargetName: svc.Name)]);
        backup.SaveSession(session);

        var cfgRes = runner.Run(new ProcessRunRequest(
            "sc.exe",
            $"config \"{svc.Name}\" start= {scType}",
            TimeoutMs: 15_000));

        if (cfgRes.TimedOut || cfgRes.Cancelled || (cfgRes.ExitCode != 0 && cfgRes.ExitCode != 3010 && cfgRes.ExitCode != 1641))
        {
            RefreshServiceState(reg, runner, svc);
            var err = string.IsNullOrWhiteSpace(cfgRes.Error) ? cfgRes.Output : cfgRes.Error;
            return new OperationResult(
                cfgRes.ToExecutionStatus(),
                string.IsNullOrWhiteSpace(err) ? $"Failed to configure service '{svc.Name}' (exit {cfgRes.ExitCode})." : err,
                cfgRes.ExitCode,
                cfgRes.WasLongRunning);
        }

        bool rebootRequired = cfgRes.ExitCode is 3010 or 1641;
        string? stopError = null;

        if (canonicalStartType == "Disabled")
        {
            var preStopQuery = runner.Run(new ProcessRunRequest("sc.exe", $"query \"{svc.Name}\"", TimeoutMs: 10_000));
            var currentState = BackupService.ParseServiceStatus(preStopQuery.Output);
            if (currentState.Equals("Running", StringComparison.OrdinalIgnoreCase) ||
                (preStopQuery.ExitCode != 0 && svc.Status.Equals("Running", StringComparison.OrdinalIgnoreCase)))
            {
                var stopRes = runner.Run(new ProcessRunRequest("sc.exe", $"stop \"{svc.Name}\"", TimeoutMs: 15_000));
                if (stopRes.TimedOut || stopRes.Cancelled || (stopRes.ExitCode != 0 && stopRes.ExitCode != 1062))
                {
                    stopError = string.IsNullOrWhiteSpace(stopRes.Error) ? stopRes.Output : stopRes.Error;
                }
            }
        }

        var (verifiedStartType, verifiedStatus) = RefreshServiceState(reg, runner, svc, settleTargetStatus: canonicalStartType == "Disabled" ? "Stopped" : null);

        if (!string.Equals(verifiedStartType, canonicalStartType, StringComparison.OrdinalIgnoreCase))
        {
            return new OperationResult(
                ExecutionStatus.Failed,
                $"Service '{svc.Name}' verification failed: expected StartType '{canonicalStartType}', actual '{verifiedStartType ?? "Unknown"}'.",
                -1,
                cfgRes.WasLongRunning);
        }

        if (canonicalStartType == "Disabled" &&
            string.Equals(verifiedStatus, "Running", StringComparison.OrdinalIgnoreCase))
        {
            return new OperationResult(
                ExecutionStatus.Failed,
                string.IsNullOrWhiteSpace(stopError)
                    ? $"Service '{svc.Name}' was set to Disabled, but is still Running."
                    : $"Service '{svc.Name}' was set to Disabled, but failed to stop: {stopError}",
                -1,
                cfgRes.WasLongRunning);
        }

        return new OperationResult(
            rebootRequired ? ExecutionStatus.RebootRequired : ExecutionStatus.Success,
            $"Service '{svc.Name}' set to {canonicalStartType} ({verifiedStatus}).",
            cfgRes.ExitCode,
            cfgRes.WasLongRunning);
    }

    public OperationResult ToggleRunningState(WindowsServiceItem svc)
    {
        ArgumentNullException.ThrowIfNull(svc);

        var reg = _registryFactory();
        var runner = _commandRunnerFactory();
        var backup = _backupFactory();

        var session = backup.CreateSession("Service");
        backup.CapturePreChangeSnapshot(
            session,
            $"service:{svc.Name}",
            [new BackupTargetSpec(BackupDomain.Service, TargetName: svc.Name)]);
        backup.SaveSession(session);

        bool shouldStop = svc.Status.Equals("Running", StringComparison.OrdinalIgnoreCase);
        var scVerb = shouldStop ? "stop" : "start";
        var targetStatus = shouldStop ? "Stopped" : "Running";

        var res = runner.Run(new ProcessRunRequest("sc.exe", $"{scVerb} \"{svc.Name}\"", TimeoutMs: 15_000));
        bool alreadyInTargetState = (shouldStop && res.ExitCode == 1062) || (!shouldStop && res.ExitCode == 1056);

        if (res.TimedOut || res.Cancelled || (res.ExitCode != 0 && !alreadyInTargetState))
        {
            RefreshServiceState(reg, runner, svc);
            var err = string.IsNullOrWhiteSpace(res.Error) ? res.Output : res.Error;
            return new OperationResult(
                res.ToExecutionStatus(),
                string.IsNullOrWhiteSpace(err) ? $"Failed to {scVerb} service '{svc.Name}' (exit {res.ExitCode})." : err,
                res.ExitCode,
                res.WasLongRunning);
        }

        var (_, verifiedStatus) = RefreshServiceState(reg, runner, svc, settleTargetStatus: targetStatus);
        if (!string.Equals(verifiedStatus, targetStatus, StringComparison.OrdinalIgnoreCase))
        {
            return new OperationResult(
                ExecutionStatus.Failed,
                $"Service '{svc.Name}' verification failed: expected '{targetStatus}', actual '{verifiedStatus}'.",
                -1,
                res.WasLongRunning);
        }

        return new OperationResult(
            ExecutionStatus.Success,
            $"Service '{svc.Name}' is now {verifiedStatus}.",
            res.ExitCode,
            res.WasLongRunning);
    }

    private static (string? StartType, string Status) RefreshServiceState(
        IRegistryAccessor reg,
        ICommandRunner runner,
        WindowsServiceItem svc,
        string? settleTargetStatus = null)
    {
        string? verifiedStartType = null;

        var qcRes = runner.Run(new ProcessRunRequest("sc.exe", $"qc \"{svc.Name}\"", TimeoutMs: 10_000));
        if (qcRes.ExitCode == 0 && !string.IsNullOrWhiteSpace(qcRes.Output))
        {
            var startVal = BackupService.ParseStartValueFromScQc(qcRes.Output);
            verifiedStartType = MapStartValueToName(startVal);
        }

        if (verifiedStartType is null)
        {
            var snap = reg.ReadValue(
                RegistryHive.LocalMachine,
                RegistryView.Registry64,
                $@"SYSTEM\CurrentControlSet\Services\{svc.Name}",
                "Start");
            if (snap is { Exists: true, Value: not null })
            {
                try
                {
                    verifiedStartType = MapStartValueToName(Convert.ToInt32(snap.Value));
                }
                catch
                {
                }
            }
        }

        string verifiedStatus = svc.Status;
        for (int attempt = 0; attempt < 5; attempt++)
        {
            var queryRes = runner.Run(new ProcessRunRequest("sc.exe", $"query \"{svc.Name}\"", TimeoutMs: 10_000));
            if (queryRes.ExitCode == 0 && !string.IsNullOrWhiteSpace(queryRes.Output))
            {
                bool isPending = queryRes.Output.Contains("START_PENDING", StringComparison.OrdinalIgnoreCase) ||
                                 queryRes.Output.Contains("STOP_PENDING", StringComparison.OrdinalIgnoreCase);

                verifiedStatus = queryRes.Output.Contains("RUNNING", StringComparison.OrdinalIgnoreCase)
                    ? "Running"
                    : queryRes.Output.Contains("PAUSED", StringComparison.OrdinalIgnoreCase)
                        ? "Paused"
                        : "Stopped";

                if (!isPending ||
                    (settleTargetStatus is not null && string.Equals(verifiedStatus, settleTargetStatus, StringComparison.OrdinalIgnoreCase)))
                {
                    break;
                }

                Thread.Sleep(250);
            }
            else
            {
                break;
            }
        }

        if (verifiedStartType is not null)
            svc.StartType = verifiedStartType;

        svc.Status = verifiedStatus;
        return (verifiedStartType, verifiedStatus);
    }

    private static (string CanonicalName, string ScArg)? NormalizeStartType(string startType)
    {
        if (string.IsNullOrWhiteSpace(startType)) return null;

        return startType.Trim().ToLowerInvariant() switch
        {
            "automatic" or "auto" => ("Automatic", "auto"),
            "manual" or "demand" => ("Manual", "demand"),
            "disabled" => ("Disabled", "disabled"),
            _ => null
        };
    }

    private static string? MapStartValueToName(int? startVal) => startVal switch
    {
        2 => "Automatic",
        3 => "Manual",
        4 => "Disabled",
        0 or 1 => "Automatic",
        _ => null
    };

    private static ProcessExecutionResult RunPowerShell(ICommandRunner runner, string script, int timeoutMs)
    {
        var encoded = Convert.ToBase64String(Encoding.Unicode.GetBytes(script));
        return runner.Run(new ProcessRunRequest(
            "powershell.exe",
            $"-NoProfile -NonInteractive -ExecutionPolicy Bypass -EncodedCommand {encoded}",
            TimeoutMs: timeoutMs));
    }
}
