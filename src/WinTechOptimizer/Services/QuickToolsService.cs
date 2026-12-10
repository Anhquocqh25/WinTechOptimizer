using System.Diagnostics;

namespace WinTechOptimizer.Services;

public static class QuickToolsService
{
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
        var (code, output, err) = SystemCommandHelper.RunProcess("sfc.exe", "/scannow", 600_000);
        return (code, string.IsNullOrWhiteSpace(output) ? err : output);
    }

    public static (int ExitCode, string Output) RunDismRestoreHealth()
    {
        var (code, output, err) = SystemCommandHelper.RunProcess("dism.exe", "/Online /Cleanup-Image /RestoreHealth", 600_000);
        return (code, string.IsNullOrWhiteSpace(output) ? err : output);
    }

    public static string ResetNetwork()
    {
        var r1 = SystemCommandHelper.RunProcess("ipconfig.exe", "/flushdns", 10_000);
        var r2 = SystemCommandHelper.RunProcess("netsh.exe", "winsock reset", 15_000);
        var r3 = SystemCommandHelper.RunProcess("netsh.exe", "int ip reset", 15_000);
        return $"DNS Flush: {r1.ExitCode} | Winsock Reset: {r2.ExitCode} | IP Reset: {r3.ExitCode}";
    }
}
