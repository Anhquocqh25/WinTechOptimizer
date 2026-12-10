using System.Diagnostics;
using System.IO;
using System.Text;
using WinTechOptimizer.Models;

namespace WinTechOptimizer.Services;

public sealed class SystemCommandRunner : ICommandRunner
{
    public static SystemCommandRunner Instance { get; } = new();

    private SystemCommandRunner() { }

    public ProcessExecutionResult Run(ProcessRunRequest request)
    {
        var sw = Stopwatch.StartNew();
        using var process = CreateProcess(request);

        try
        {
            if (!process.Start())
            {
                sw.Stop();
                return new ProcessExecutionResult(-1, string.Empty, "Failed to start process.", false, false, false, sw.Elapsed);
            }

            Task<string>? outputTask = null;
            Task<string>? errorTask = null;

            if (!request.UseShellExecute)
            {
                outputTask = process.StandardOutput.ReadToEndAsync();
                errorTask = process.StandardError.ReadToEndAsync();
            }

            bool exited;
            if (request.TimeoutMs.HasValue)
            {
                exited = process.WaitForExit(Math.Max(1, request.TimeoutMs.Value));
                if (!exited)
                {
                    TryKillProcessTree(process);
                    sw.Stop();
                    bool longRunningOnTimeout = sw.ElapsedMilliseconds >= request.LongRunningThresholdMs;
                    return new ProcessExecutionResult(-1, string.Empty, "Process timed out.", true, false, longRunningOnTimeout, sw.Elapsed);
                }
            }
            else
            {
                process.WaitForExit();
            }

            sw.Stop();
            string output = outputTask is not null ? outputTask.GetAwaiter().GetResult().Trim() : string.Empty;
            string error = errorTask is not null ? errorTask.GetAwaiter().GetResult().Trim() : string.Empty;
            bool wasLongRunning = sw.ElapsedMilliseconds >= request.LongRunningThresholdMs;

            return new ProcessExecutionResult(process.ExitCode, output, error, false, false, wasLongRunning, sw.Elapsed);
        }
        catch (Exception ex)
        {
            sw.Stop();
            return new ProcessExecutionResult(-1, string.Empty, ex.Message, false, false, false, sw.Elapsed);
        }
    }

    public async Task<ProcessExecutionResult> RunAsync(
        ProcessRunRequest request,
        IProgress<ProcessProgressUpdate>? progress = null,
        CancellationToken cancellationToken = default)
    {
        if (cancellationToken.IsCancellationRequested)
        {
            return new ProcessExecutionResult(-1, string.Empty, "Cancelled.", false, true, false, TimeSpan.Zero);
        }

        var sw = Stopwatch.StartNew();
        using var process = CreateProcess(request);

        try
        {
            if (!process.Start())
            {
                sw.Stop();
                return new ProcessExecutionResult(-1, string.Empty, "Failed to start process.", false, false, false, sw.Elapsed);
            }
        }
        catch (Exception ex)
        {
            sw.Stop();
            return new ProcessExecutionResult(-1, string.Empty, ex.Message, false, false, false, sw.Elapsed);
        }

        bool wasLongRunning = false;
        var stdoutBuilder = new StringBuilder();
        var stderrBuilder = new StringBuilder();

        Task stdoutTask = Task.CompletedTask;
        Task stderrTask = Task.CompletedTask;

        if (!request.UseShellExecute)
        {
            stdoutTask = DrainStreamAsync(process.StandardOutput, stdoutBuilder, line =>
            {
                progress?.Report(new ProcessProgressUpdate(sw.Elapsed, wasLongRunning, line, line));
            });
            stderrTask = DrainStreamAsync(process.StandardError, stderrBuilder, null);
        }

        var exitTask = process.WaitForExitAsync(cancellationToken);
        int heartbeatMs = Math.Clamp(request.HeartbeatIntervalMs, 250, 30_000);
        var lastHeartbeat = TimeSpan.Zero;

        while (!exitTask.IsCompleted)
        {
            if (cancellationToken.IsCancellationRequested)
            {
                TryKillProcessTree(process);
                await DrainBestEffortAsync(stdoutTask, stderrTask).ConfigureAwait(false);
                sw.Stop();
                return new ProcessExecutionResult(
                    -1,
                    ReadLocked(stdoutBuilder),
                    ReadLocked(stderrBuilder),
                    false,
                    true,
                    wasLongRunning,
                    sw.Elapsed);
            }

            if (request.TimeoutMs.HasValue && sw.ElapsedMilliseconds >= request.TimeoutMs.Value)
            {
                TryKillProcessTree(process);
                await DrainBestEffortAsync(stdoutTask, stderrTask).ConfigureAwait(false);
                sw.Stop();
                return new ProcessExecutionResult(
                    -1,
                    ReadLocked(stdoutBuilder),
                    "Process timed out.",
                    true,
                    false,
                    wasLongRunning,
                    sw.Elapsed);
            }

            int delayMs = heartbeatMs;
            if (request.TimeoutMs.HasValue)
            {
                long remaining = request.TimeoutMs.Value - sw.ElapsedMilliseconds;
                if (remaining <= 0) continue;
                delayMs = (int)Math.Min(delayMs, remaining);
            }

            try
            {
                await Task.WhenAny(exitTask, Task.Delay(Math.Max(50, delayMs), cancellationToken)).ConfigureAwait(false);
            }
            catch (OperationCanceledException)
            {
                TryKillProcessTree(process);
                await DrainBestEffortAsync(stdoutTask, stderrTask).ConfigureAwait(false);
                sw.Stop();
                return new ProcessExecutionResult(
                    -1,
                    ReadLocked(stdoutBuilder),
                    ReadLocked(stderrBuilder),
                    false,
                    true,
                    wasLongRunning,
                    sw.Elapsed);
            }

            if (!exitTask.IsCompleted && sw.ElapsedMilliseconds >= request.LongRunningThresholdMs)
            {
                if (!wasLongRunning || (sw.Elapsed - lastHeartbeat).TotalMilliseconds >= heartbeatMs * 0.9)
                {
                    wasLongRunning = true;
                    lastHeartbeat = sw.Elapsed;
                    progress?.Report(new ProcessProgressUpdate(
                        sw.Elapsed,
                        true,
                        FormatLongRunningMessage(sw.Elapsed)));
                }
            }
        }

        try
        {
            await exitTask.ConfigureAwait(false);
        }
        catch (OperationCanceledException)
        {
            TryKillProcessTree(process);
            await DrainBestEffortAsync(stdoutTask, stderrTask).ConfigureAwait(false);
            sw.Stop();
            return new ProcessExecutionResult(
                -1,
                ReadLocked(stdoutBuilder),
                ReadLocked(stderrBuilder),
                false,
                true,
                wasLongRunning,
                sw.Elapsed);
        }

        await Task.WhenAll(stdoutTask, stderrTask).ConfigureAwait(false);
        sw.Stop();

        if (sw.ElapsedMilliseconds >= request.LongRunningThresholdMs)
            wasLongRunning = true;

        return new ProcessExecutionResult(
            process.ExitCode,
            ReadLocked(stdoutBuilder),
            ReadLocked(stderrBuilder),
            false,
            false,
            wasLongRunning,
            sw.Elapsed);
    }

    private static Process CreateProcess(ProcessRunRequest request)
    {
        return new Process
        {
            StartInfo = new ProcessStartInfo
            {
                FileName = request.FileName,
                Arguments = request.Arguments,
                UseShellExecute = request.UseShellExecute,
                RedirectStandardOutput = !request.UseShellExecute,
                RedirectStandardError = !request.UseShellExecute,
                CreateNoWindow = request.UseShellExecute ? false : request.CreateNoWindow,
                WorkingDirectory = request.WorkingDirectory ?? string.Empty
            }
        };
    }

    private static async Task DrainStreamAsync(
        StreamReader reader,
        StringBuilder buffer,
        Action<string>? onLine)
    {
        try
        {
            while (true)
            {
                var line = await reader.ReadLineAsync().ConfigureAwait(false);
                if (line is null) break;
                lock (buffer)
                {
                    if (buffer.Length > 0) buffer.AppendLine();
                    buffer.Append(line);
                }
                if (!string.IsNullOrWhiteSpace(line))
                    onLine?.Invoke(line);
            }
        }
        catch
        {
            // Ignore stream close races on process exit/kill
        }
    }

    private static string FormatLongRunningMessage(TimeSpan elapsed)
    {
        var mm = ((int)elapsed.TotalMinutes).ToString("D2");
        var ss = elapsed.Seconds.ToString("D2");
        return Loc.Instance.IsVietnamese
            ? $"Đang chạy lâu... ({mm}:{ss})"
            : $"Long running... ({mm}:{ss})";
    }

    private static string ReadLocked(StringBuilder sb)
    {
        lock (sb)
        {
            return sb.ToString().Trim();
        }
    }

    private static async Task DrainBestEffortAsync(Task stdoutTask, Task stderrTask)
    {
        try
        {
            await Task.WhenAny(Task.WhenAll(stdoutTask, stderrTask), Task.Delay(250)).ConfigureAwait(false);
        }
        catch
        {
            // Ignore non-fatal stream drain errors after kill
        }
    }

    private static void TryKillProcessTree(Process process)
    {
        try
        {
            if (!process.HasExited)
                process.Kill(true);
        }
        catch
        {
            // Ignore race if process exited concurrently
        }
    }
}
