using System.Diagnostics;
using WinTechOptimizer.Models;

namespace WinTechOptimizer.Services;

public sealed class QuickToolsService
{
    private readonly ICommandRunner _commandRunner;

    public QuickToolsService()
        : this(null)
    {
    }

    public QuickToolsService(ICommandRunner? commandRunner = null)
    {
        _commandRunner = commandRunner ?? SystemCommandHelper.CommandRunner;
    }

    public static void LaunchTool(string fileName, string args = "")
    {
        try
        {
            Process.Start(new ProcessStartInfo
            {
                FileName = fileName,
                Arguments = args,
                UseShellExecute = true
            });
        }
        catch { }
    }

    public static (int ExitCode, string Output) RunSfcScan()
    {
        var res = new QuickToolsService().ExecuteSfcScanAsync().GetAwaiter().GetResult();
        return (res.ExitCode, res.Details ?? res.Message);
    }

    public static (int ExitCode, string Output) RunDismRestoreHealth()
    {
        var res = new QuickToolsService().ExecuteDismRestoreHealthAsync().GetAwaiter().GetResult();
        return (res.ExitCode, res.Details ?? res.Message);
    }

    public static Task<OperationResult> RunSfcScanAsync(
        IProgress<ProcessProgressUpdate>? progress = null,
        CancellationToken ct = default) =>
        new QuickToolsService().ExecuteSfcScanAsync(progress, ct);

    public static Task<OperationResult> RunDismRestoreHealthAsync(
        IProgress<ProcessProgressUpdate>? progress = null,
        CancellationToken ct = default) =>
        new QuickToolsService().ExecuteDismRestoreHealthAsync(progress, ct);

    public static string ResetNetwork() =>
        new QuickToolsService().ExecuteResetNetwork();

    public async Task<OperationResult> ExecuteSfcScanAsync(
        IProgress<ProcessProgressUpdate>? progress = null,
        CancellationToken ct = default)
    {
        var res = await _commandRunner.RunAsync(
            new ProcessRunRequest("sfc.exe", "/scannow", TimeoutMs: null),
            progress,
            ct).ConfigureAwait(false);

        var output = string.IsNullOrWhiteSpace(res.Output) ? res.Error : res.Output;
        var status = res.ToExecutionStatus();
        return new OperationResult(
            status,
            status is ExecutionStatus.Success or ExecutionStatus.RebootRequired
                ? $"SFC finished (exit {res.ExitCode})."
                : $"SFC failed (exit {res.ExitCode}): {output}",
            res.ExitCode,
            res.WasLongRunning,
            output);
    }

    public async Task<OperationResult> ExecuteDismRestoreHealthAsync(
        IProgress<ProcessProgressUpdate>? progress = null,
        CancellationToken ct = default)
    {
        var res = await _commandRunner.RunAsync(
            new ProcessRunRequest("dism.exe", "/Online /Cleanup-Image /RestoreHealth", TimeoutMs: null),
            progress,
            ct).ConfigureAwait(false);

        var output = string.IsNullOrWhiteSpace(res.Output) ? res.Error : res.Output;
        var status = res.ToExecutionStatus();
        return new OperationResult(
            status,
            status is ExecutionStatus.Success or ExecutionStatus.RebootRequired
                ? $"DISM /RestoreHealth finished (exit {res.ExitCode})."
                : $"DISM /RestoreHealth failed (exit {res.ExitCode}): {output}",
            res.ExitCode,
            res.WasLongRunning,
            output);
    }

    public string ExecuteResetNetwork()
    {
        var r1 = _commandRunner.Run(new ProcessRunRequest("ipconfig.exe", "/flushdns", TimeoutMs: 10_000));
        var r2 = _commandRunner.Run(new ProcessRunRequest("netsh.exe", "winsock reset", TimeoutMs: 15_000));
        var r3 = _commandRunner.Run(new ProcessRunRequest("netsh.exe", "int ip reset", TimeoutMs: 15_000));
        return $"DNS Flush: {r1.ExitCode} | Winsock Reset: {r2.ExitCode} | IP Reset: {r3.ExitCode}";
    }
}
