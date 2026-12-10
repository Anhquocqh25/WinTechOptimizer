using System.Diagnostics;
using System.ServiceProcess;
using Microsoft.Win32;

namespace WinTechOptimizer.Services;

public static class SystemCommandHelper
{
    public static (int ExitCode, string Output, string Error) RunProcess(string fileName, string arguments, int timeoutMs = 120_000)
    {
        using var process = new Process
        {
            StartInfo = new ProcessStartInfo
            {
                FileName = fileName,
                Arguments = arguments,
                UseShellExecute = false,
                RedirectStandardOutput = true,
                RedirectStandardError = true,
                CreateNoWindow = true
            }
        };

        process.Start();
        var outputTask = process.StandardOutput.ReadToEndAsync();
        var errorTask = process.StandardError.ReadToEndAsync();

        if (!process.WaitForExit(timeoutMs))
        {
            try { process.Kill(true); } catch { }
            return (-1, string.Empty, "Process timed out.");
        }

        return (process.ExitCode, outputTask.Result.Trim(), errorTask.Result.Trim());
    }

    public static (int ExitCode, string Output, string Error) RunPowerShell(string script, int timeoutMs = 120_000)
    {
        var encoded = Convert.ToBase64String(System.Text.Encoding.Unicode.GetBytes(script));
        return RunProcess("powershell.exe", $"-NoProfile -NonInteractive -ExecutionPolicy Bypass -EncodedCommand {encoded}", timeoutMs);
    }

    public static int? GetRegDword(RegistryHive hive, string subKey, string valueName)
    {
        using var baseKey = RegistryKey.OpenBaseKey(hive, RegistryView.Registry64);
        using var key = baseKey.OpenSubKey(subKey, false);
        var val = key?.GetValue(valueName);
        return val is int i ? i : null;
    }

    public static string? GetRegString(RegistryHive hive, string subKey, string valueName)
    {
        using var baseKey = RegistryKey.OpenBaseKey(hive, RegistryView.Registry64);
        using var key = baseKey.OpenSubKey(subKey, false);
        return key?.GetValue(valueName)?.ToString();
    }

    public static void SetRegDword(RegistryHive hive, string subKey, string valueName, int value)
    {
        using var baseKey = RegistryKey.OpenBaseKey(hive, RegistryView.Registry64);
        using var key = baseKey.CreateSubKey(subKey, true);
        key.SetValue(valueName, value, RegistryValueKind.DWord);
    }

    public static void SetRegString(RegistryHive hive, string subKey, string valueName, string value)
    {
        using var baseKey = RegistryKey.OpenBaseKey(hive, RegistryView.Registry64);
        using var key = baseKey.CreateSubKey(subKey, true);
        key.SetValue(valueName, value, RegistryValueKind.String);
    }

    public static void DeleteRegValue(RegistryHive hive, string subKey, string valueName)
    {
        using var baseKey = RegistryKey.OpenBaseKey(hive, RegistryView.Registry64);
        using var key = baseKey.OpenSubKey(subKey, true);
        key?.DeleteValue(valueName, false);
    }

    public static bool RegKeyExists(RegistryHive hive, string subKey)
    {
        using var baseKey = RegistryKey.OpenBaseKey(hive, RegistryView.Registry64);
        using var key = baseKey.OpenSubKey(subKey, false);
        return key is not null;
    }

    public static void CreateRegKey(RegistryHive hive, string subKey)
    {
        using var baseKey = RegistryKey.OpenBaseKey(hive, RegistryView.Registry64);
        baseKey.CreateSubKey(subKey, true)?.Dispose();
    }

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
        // startType: disabled, demand, auto
        RunProcess("sc.exe", $"config \"{serviceName}\" start= {startType}", 15_000);
        if (stopNow && startType == "disabled")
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
        else if (startType == "auto")
        {
            try
            {
                using var sc = new ServiceController(serviceName);
                if (sc.Status == ServiceControllerStatus.Stopped)
                    sc.Start();
            }
            catch { }
        }
    }

    public static bool IsScheduledTaskDisabled(string taskPath)
    {
        var (code, output, _) = RunProcess("schtasks.exe", $"/Query /TN \"{taskPath}\" /FO LIST", 10_000);
        if (code != 0) return true; // If task doesn't exist, treat as not active
        return output.Contains("Disabled", StringComparison.OrdinalIgnoreCase);
    }

    public static void SetScheduledTaskEnabled(string taskPath, bool enable)
    {
        var flag = enable ? "/Enable" : "/Disable";
        RunProcess("schtasks.exe", $"/Change /TN \"{taskPath}\" {flag}", 10_000);
    }

    public static bool IsAppxInstalled(string packageNamePattern)
    {
        var (_, output, _) = RunPowerShell($"if (Get-AppxPackage -Name '*{packageNamePattern}*' -AllUsers -ErrorAction SilentlyContinue) {{ '1' }} else {{ '0' }}", 20_000);
        return output.Trim() == "1";
    }

    public static void RemoveAppxPackage(string packageNamePattern)
    {
        RunPowerShell($@"
Get-AppxPackage -Name '*{packageNamePattern}*' -AllUsers -ErrorAction SilentlyContinue | Remove-AppxPackage -AllUsers -ErrorAction SilentlyContinue
Get-AppxProvisionedPackage -Online -ErrorAction SilentlyContinue | Where-Object {{ $_.DisplayName -like '*{packageNamePattern}*' }} | Remove-AppxProvisionedPackage -Online -ErrorAction SilentlyContinue
", 60_000);
    }

    public static void RestartExplorer()
    {
        RunPowerShell("Stop-Process -Name explorer -Force -ErrorAction SilentlyContinue; Start-Process explorer.exe", 15_000);
    }
}
