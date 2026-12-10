using System.Text;
using System.Text.Json;
using WinTechOptimizer.Models;

namespace WinTechOptimizer.Services;

public sealed class ScheduledTasksService
{
    public static ScheduledTasksService Instance { get; } = new();

    private readonly Func<ICommandRunner> _commandRunnerFactory;
    private readonly Func<IBackupService> _backupFactory;

    private ScheduledTasksService()
        : this(
            () => SystemCommandHelper.CommandRunner,
            () => SystemCommandHelper.Backup ?? BackupService.Instance)
    {
    }

    public ScheduledTasksService(ICommandRunner commandRunner, IBackupService backupService)
        : this(() => commandRunner, () => backupService)
    {
    }

    private ScheduledTasksService(
        Func<ICommandRunner> commandRunnerFactory,
        Func<IBackupService> backupFactory)
    {
        _commandRunnerFactory = commandRunnerFactory;
        _backupFactory = backupFactory;
    }

    public static List<ScheduledTaskItem> ScanTasks() => Instance.ScanAllTasks();

    public static void SetTaskEnabled(ScheduledTaskItem task, bool enable) =>
        _ = SetTaskEnabledWithResult(task, enable);

    public static OperationResult SetTaskEnabledWithResult(ScheduledTaskItem task, bool enable) =>
        Instance.SetEnabled(task, enable);

    public List<ScheduledTaskItem> ScanAllTasks()
    {
        var runner = _commandRunnerFactory();
        const string script = @"
Get-ScheduledTask | Where-Object { $_.TaskPath -notlike '\Microsoft\Windows\SystemRestore*' } |
Select-Object TaskName, TaskPath, @{Name='State';Expression={$_.State.ToString()}} |
ConvertTo-Json -Compress
";
        var res = RunPowerShell(runner, script, 25_000);
        var list = new List<ScheduledTaskItem>();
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
                var name = el.GetProperty("TaskName").GetString() ?? string.Empty;
                var path = el.GetProperty("TaskPath").GetString() ?? "\\";
                var state = el.GetProperty("State").GetString() ?? "Ready";
                if (string.IsNullOrWhiteSpace(name)) continue;

                list.Add(new ScheduledTaskItem
                {
                    TaskName = name,
                    TaskPath = path,
                    State = state
                });
            }
        }
        catch
        {
            // Ignore malformed JSON output
        }

        // Put third-party / root tasks first so technicians immediately see GoogleUpdate, Adobe, EdgeUpdate, etc.
        return list
            .OrderBy(t => t.TaskPath.StartsWith(@"\Microsoft\Windows\", StringComparison.OrdinalIgnoreCase) ? 1 : 0)
            .ThenBy(t => t.TaskPath)
            .ThenBy(t => t.TaskName)
            .ToList();
    }

    public OperationResult SetEnabled(ScheduledTaskItem task, bool enable)
    {
        ArgumentNullException.ThrowIfNull(task);

        var runner = _commandRunnerFactory();
        var backup = _backupFactory();

        var session = backup.CreateSession("Task");
        backup.CapturePreChangeSnapshot(
            session,
            $"task:{task.FullPath}",
            [new BackupTargetSpec(BackupDomain.ScheduledTask, TargetName: task.FullPath)]);
        backup.SaveSession(session);

        var flag = enable ? "/Enable" : "/Disable";
        var res = runner.Run(new ProcessRunRequest(
            "schtasks.exe",
            $"/Change /TN \"{task.FullPath}\" {flag}",
            TimeoutMs: 10_000));

        if (res.TimedOut || res.Cancelled || res.ExitCode != 0)
        {
            var currentQuery = runner.Run(new ProcessRunRequest(
                "schtasks.exe",
                $"/Query /TN \"{task.FullPath}\" /FO LIST",
                TimeoutMs: 10_000));
            if (currentQuery.ExitCode == 0 && !string.IsNullOrWhiteSpace(currentQuery.Output))
                task.State = BackupService.ParseScheduledTaskState(currentQuery.Output);

            var err = string.IsNullOrWhiteSpace(res.Error) ? res.Output : res.Error;
            return new OperationResult(
                res.ToExecutionStatus(),
                string.IsNullOrWhiteSpace(err)
                    ? $"Failed to {(enable ? "enable" : "disable")} task '{task.FullPath}' (exit {res.ExitCode})."
                    : err,
                res.ExitCode,
                res.WasLongRunning);
        }

        var verifyRes = runner.Run(new ProcessRunRequest(
            "schtasks.exe",
            $"/Query /TN \"{task.FullPath}\" /FO LIST",
            TimeoutMs: 10_000));

        if (verifyRes.TimedOut || verifyRes.Cancelled || verifyRes.ExitCode != 0)
        {
            var err = string.IsNullOrWhiteSpace(verifyRes.Error) ? verifyRes.Output : verifyRes.Error;
            return new OperationResult(
                ExecutionStatus.Failed,
                $"Task '{task.FullPath}' change ran, but state verification failed: {err}",
                verifyRes.ExitCode == 0 ? -1 : verifyRes.ExitCode,
                res.WasLongRunning);
        }

        var verifiedState = BackupService.ParseScheduledTaskState(verifyRes.Output);
        task.State = verifiedState;

        bool isNowDisabled = verifiedState.Equals("Disabled", StringComparison.OrdinalIgnoreCase);
        if ((enable && isNowDisabled) || (!enable && !isNowDisabled))
        {
            return new OperationResult(
                ExecutionStatus.Failed,
                $"Task '{task.FullPath}' verification failed: expected {(enable ? "Ready/Enabled" : "Disabled")}, actual '{verifiedState}'.",
                -1,
                res.WasLongRunning);
        }

        return new OperationResult(
            ExecutionStatus.Success,
            $"Task '{task.FullPath}' is now {verifiedState}.",
            res.ExitCode,
            res.WasLongRunning);
    }

    private static ProcessExecutionResult RunPowerShell(ICommandRunner runner, string script, int timeoutMs)
    {
        var encoded = Convert.ToBase64String(Encoding.Unicode.GetBytes(script));
        return runner.Run(new ProcessRunRequest(
            "powershell.exe",
            $"-NoProfile -NonInteractive -ExecutionPolicy Bypass -EncodedCommand {encoded}",
            TimeoutMs: timeoutMs));
    }
}
