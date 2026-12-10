using System.ServiceProcess;
using System.Text;
using Microsoft.Win32;
using WinTechOptimizer.Models;

namespace WinTechOptimizer.Services;

public static class SystemCommandHelper
{
    public static IRegistryAccessor Registry { get; set; } = SystemRegistryAccessor.Instance;
    public static ICommandRunner CommandRunner { get; set; } = SystemCommandRunner.Instance;
    public static ISystemEnvironment Environment { get; set; } = SystemEnvironmentService.Instance;
    public static IBackupService? Backup { get; set; }

    public static void ResetDefaults()
    {
        Registry = SystemRegistryAccessor.Instance;
        CommandRunner = SystemCommandRunner.Instance;
        Environment = SystemEnvironmentService.Instance;
        Backup = null;
    }

    public static (int ExitCode, string Output, string Error) RunProcess(string fileName, string arguments, int timeoutMs = 120_000)
    {
        int? timeout = timeoutMs <= 0 ? null : timeoutMs;
        var res = CommandRunner.Run(new ProcessRunRequest(fileName, arguments, TimeoutMs: timeout));
        return (res.ExitCode, res.Output, res.Error);
    }

    public static ProcessExecutionResult RunProcessResult(ProcessRunRequest request) =>
        CommandRunner.Run(request);

    public static Task<ProcessExecutionResult> RunProcessAsync(
        ProcessRunRequest request,
        IProgress<ProcessProgressUpdate>? progress = null,
        CancellationToken cancellationToken = default) =>
        CommandRunner.RunAsync(request, progress, cancellationToken);

    public static (int ExitCode, string Output, string Error) RunPowerShell(string script, int timeoutMs = 120_000)
    {
        var encoded = Convert.ToBase64String(Encoding.Unicode.GetBytes(script));
        return RunProcess("powershell.exe", $"-NoProfile -NonInteractive -ExecutionPolicy Bypass -EncodedCommand {encoded}", timeoutMs);
    }

    public static ProcessExecutionResult RunPowerShellResult(string script, int? timeoutMs = 120_000, int longRunningThresholdMs = 15_000)
    {
        var encoded = Convert.ToBase64String(Encoding.Unicode.GetBytes(script));
        return CommandRunner.Run(new ProcessRunRequest(
            "powershell.exe",
            $"-NoProfile -NonInteractive -ExecutionPolicy Bypass -EncodedCommand {encoded}",
            TimeoutMs: timeoutMs,
            LongRunningThresholdMs: longRunningThresholdMs));
    }

    public static Task<ProcessExecutionResult> RunPowerShellAsync(
        string script,
        int? timeoutMs = 120_000,
        IProgress<ProcessProgressUpdate>? progress = null,
        CancellationToken cancellationToken = default)
    {
        var encoded = Convert.ToBase64String(Encoding.Unicode.GetBytes(script));
        return CommandRunner.RunAsync(
            new ProcessRunRequest(
                "powershell.exe",
                $"-NoProfile -NonInteractive -ExecutionPolicy Bypass -EncodedCommand {encoded}",
                TimeoutMs: timeoutMs),
            progress,
            cancellationToken);
    }

    public static string EscapePowerShellSingleQuoted(string value) =>
        (value ?? string.Empty).Replace("'", "''");

    public static int? GetRegDword(RegistryHive hive, string subKey, string valueName) =>
        GetRegDword(hive, RegistryView.Registry64, subKey, valueName);

    public static int? GetRegDword(RegistryHive hive, RegistryView view, string subKey, string valueName)
    {
        var snap = Registry.ReadValue(hive, view, subKey, valueName);
        if (snap is not { Exists: true, Value: not null }) return null;
        if (snap.Value is int i) return i;
        try { return Convert.ToInt32(snap.Value); }
        catch { return null; }
    }

    public static string? GetRegString(RegistryHive hive, string subKey, string valueName) =>
        GetRegString(hive, RegistryView.Registry64, subKey, valueName);

    public static string? GetRegString(RegistryHive hive, RegistryView view, string subKey, string valueName)
    {
        var snap = Registry.ReadValue(hive, view, subKey, valueName);
        return snap is { Exists: true } ? snap.Value?.ToString() : null;
    }

    public static void SetRegDword(RegistryHive hive, string subKey, string valueName, int value) =>
        SetRegDword(hive, RegistryView.Registry64, subKey, valueName, value);

    public static void SetRegDword(RegistryHive hive, RegistryView view, string subKey, string valueName, int value) =>
        Registry.SetValue(hive, view, subKey, valueName, value, RegistryValueKind.DWord);

    public static void SetRegString(RegistryHive hive, string subKey, string valueName, string value) =>
        SetRegString(hive, RegistryView.Registry64, subKey, valueName, value);

    public static void SetRegString(RegistryHive hive, RegistryView view, string subKey, string valueName, string value) =>
        Registry.SetValue(hive, view, subKey, valueName, value, RegistryValueKind.String);

    public static void DeleteRegValue(RegistryHive hive, string subKey, string valueName) =>
        DeleteRegValue(hive, RegistryView.Registry64, subKey, valueName);

    public static void DeleteRegValue(RegistryHive hive, RegistryView view, string subKey, string valueName) =>
        Registry.DeleteValue(hive, view, subKey, valueName);

    public static bool DeleteRegKeyIfEmpty(RegistryHive hive, string subKey) =>
        DeleteRegKeyIfEmpty(hive, RegistryView.Registry64, subKey);

    public static bool DeleteRegKeyIfEmpty(RegistryHive hive, RegistryView view, string subKey) =>
        Registry.DeleteKeyIfEmpty(hive, view, subKey);

    public static bool RegKeyExists(RegistryHive hive, string subKey) =>
        RegKeyExists(hive, RegistryView.Registry64, subKey);

    public static bool RegKeyExists(RegistryHive hive, RegistryView view, string subKey) =>
        Registry.KeyExists(hive, view, subKey);

    public static void CreateRegKey(RegistryHive hive, string subKey) =>
        CreateRegKey(hive, RegistryView.Registry64, subKey);

    public static void CreateRegKey(RegistryHive hive, RegistryView view, string subKey) =>
        Registry.CreateKey(hive, view, subKey);

    public static void DeleteRegKeyTree(RegistryHive hive, string subKey)
    {
        using var baseKey = RegistryKey.OpenBaseKey(hive, RegistryView.Registry64);
        baseKey.DeleteSubKeyTree(subKey, false);
    }

    public static bool IsServiceDisabled(string serviceName)
    {
        var startVal = GetRegDword(RegistryHive.LocalMachine, $@"SYSTEM\CurrentControlSet\Services\{serviceName}", "Start");
        return startVal == 4;
    }

    public static void SetServiceStartup(string serviceName, string startType, bool stopNow = true)
    {
        _ = SetServiceStartupWithResult(serviceName, startType, stopNow);
    }

    public static OperationResult SetServiceStartupWithResult(string serviceName, string startType, bool stopNow = true)
    {
        var res = CommandRunner.Run(new ProcessRunRequest("sc.exe", $"config \"{serviceName}\" start= {startType}", TimeoutMs: 15_000));
        if (res.ExitCode != 0)
        {
            return new OperationResult(
                ExecutionStatus.Failed,
                string.IsNullOrWhiteSpace(res.Error) ? res.Output : res.Error,
                res.ExitCode,
                res.WasLongRunning);
        }

        if (stopNow && startType.Equals("disabled", StringComparison.OrdinalIgnoreCase))
        {
            try
            {
                using var sc = new ServiceController(serviceName);
                if (sc.Status == ServiceControllerStatus.Running && sc.CanStop)
                {
                    sc.Stop();
                    sc.WaitForStatus(ServiceControllerStatus.Stopped, TimeSpan.FromSeconds(5));
                }
            }
            catch { }
        }
        else if (startType.Equals("auto", StringComparison.OrdinalIgnoreCase))
        {
            try
            {
                using var sc = new ServiceController(serviceName);
                if (sc.Status == ServiceControllerStatus.Stopped)
                    sc.Start();
            }
            catch { }
        }

        return new OperationResult(ExecutionStatus.Success, $"Service '{serviceName}' set to {startType}.", res.ExitCode, res.WasLongRunning);
    }

    public static bool IsScheduledTaskDisabled(string taskPath)
    {
        var (code, output, _) = RunProcess("schtasks.exe", $"/Query /TN \"{taskPath}\" /FO LIST", 10_000);
        if (code != 0) return true; // If task doesn't exist, treat as not active
        return output.Contains("Disabled", StringComparison.OrdinalIgnoreCase);
    }

    public static void SetScheduledTaskEnabled(string taskPath, bool enable)
    {
        _ = SetScheduledTaskEnabledWithResult(taskPath, enable);
    }

    public static OperationResult SetScheduledTaskEnabledWithResult(string taskPath, bool enable)
    {
        var flag = enable ? "/Enable" : "/Disable";
        var res = CommandRunner.Run(new ProcessRunRequest("schtasks.exe", $"/Change /TN \"{taskPath}\" {flag}", TimeoutMs: 10_000));
        return new OperationResult(
            res.ToExecutionStatus(),
            res.ExitCode == 0 ? $"Task '{taskPath}' {(enable ? "enabled" : "disabled")}." : (string.IsNullOrWhiteSpace(res.Error) ? res.Output : res.Error),
            res.ExitCode,
            res.WasLongRunning);
    }

    public static bool IsAppxInstalled(string packageNamePattern) =>
        IsAppxInstalled(packageNamePattern, AppxRemovalScope.AllUsersAndProvisioned);

    public static bool IsAppxInstalled(string packageNamePattern, AppxRemovalScope scope)
    {
        var escaped = EscapePowerShellSingleQuoted(packageNamePattern);
        var allUsersFlag = scope == AppxRemovalScope.AllUsersAndProvisioned ? " -AllUsers" : string.Empty;
        var (_, output, _) = RunPowerShell(
            $"if (Get-AppxPackage -Name '*{escaped}*'{allUsersFlag} -ErrorAction SilentlyContinue) {{ '1' }} else {{ '0' }}",
            20_000);
        return output.Trim() == "1";
    }

    public static void RemoveAppxPackage(string packageNamePattern)
    {
        _ = RemoveAppxPackage(packageNamePattern, AppxRemovalScope.AllUsersAndProvisioned);
    }

    public static OperationResult RemoveAppxPackage(string packageNamePattern, AppxRemovalScope scope)
    {
        var escaped = EscapePowerShellSingleQuoted(packageNamePattern);
        var script = scope == AppxRemovalScope.CurrentUserOnly
            ? $@"
Get-AppxPackage -Name '*{escaped}*' -ErrorAction SilentlyContinue | Remove-AppxPackage -ErrorAction SilentlyContinue
"
            : $@"
Get-AppxPackage -Name '*{escaped}*' -AllUsers -ErrorAction SilentlyContinue | Remove-AppxPackage -AllUsers -ErrorAction SilentlyContinue
Get-AppxProvisionedPackage -Online -ErrorAction SilentlyContinue | Where-Object {{ $_.DisplayName -like '*{escaped}*' }} | Remove-AppxProvisionedPackage -Online -ErrorAction SilentlyContinue
";
        var res = RunPowerShellResult(script, timeoutMs: 60_000);
        if (res.TimedOut || res.Cancelled || res.ExitCode != 0)
        {
            return new OperationResult(
                res.ToExecutionStatus(),
                string.IsNullOrWhiteSpace(res.Error) ? $"Failed removing AppX '{packageNamePattern}'." : res.Error,
                res.ExitCode,
                res.WasLongRunning);
        }

        if (IsAppxInstalled(packageNamePattern, scope))
        {
            return new OperationResult(
                ExecutionStatus.Failed,
                $"Package matching '{packageNamePattern}' still present after removal.",
                -1,
                res.WasLongRunning);
        }

        return new OperationResult(ExecutionStatus.Success, $"Removed AppX '{packageNamePattern}' ({scope}).", 0, res.WasLongRunning);
    }

    public static void RestartExplorer()
    {
        RunPowerShell("Stop-Process -Name explorer -Force -ErrorAction SilentlyContinue; Start-Process explorer.exe", 15_000);
    }
}
