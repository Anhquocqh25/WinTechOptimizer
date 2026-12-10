using System.IO;

namespace WinTechOptimizer.Services;

public static class BackupService
{
    public static string GetBackupRoot()
    {
        var baseDir = AppContext.BaseDirectory;
        return Path.Combine(baseDir, "Backups");
    }

    public static (bool Success, string Message) CreateBackupBeforeOptimize()
    {
        var timestamp = DateTime.Now.ToString("yyyyMMdd_HHmmss");
        var backupDir = Path.Combine(GetBackupRoot(), timestamp);
        Directory.CreateDirectory(backupDir);

        // Export critical registry branches
        SystemCommandHelper.RunProcess("reg.exe", $"export \"HKLM\\SOFTWARE\\Policies\\Microsoft\\Windows\" \"{Path.Combine(backupDir, "Policies_Windows.reg")}\" /y", 15_000);
        SystemCommandHelper.RunProcess("reg.exe", $"export \"HKCU\\Software\\Microsoft\\Windows\\CurrentVersion\\Explorer\" \"{Path.Combine(backupDir, "Explorer_HKCU.reg")}\" /y", 15_000);
        SystemCommandHelper.RunProcess("reg.exe", $"export \"HKLM\\SYSTEM\\CurrentControlSet\\Control\\Session Manager\\Power\" \"{Path.Combine(backupDir, "Power_HKLM.reg")}\" /y", 15_000);

        // Attempt System Restore Point
        var (code, _, err) = SystemCommandHelper.RunPowerShell(@"
Enable-ComputerRestore -Drive 'C:\' -ErrorAction SilentlyContinue
Checkpoint-Computer -Description 'WinTechOptimizer_PreOptimize' -RestorePointType 'MODIFY_SETTINGS' -ErrorAction Stop
", 45_000);

        if (code == 0)
            return (true, $"Backup Registry & Restore Point created at {backupDir}");

        return (true, $"Registry backup saved at {backupDir} (Restore Point skipped/throttled: {err})");
    }
}
