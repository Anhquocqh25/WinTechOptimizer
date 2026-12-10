using System.IO;
using WinTechOptimizer.Models;

namespace WinTechOptimizer.Services;

public static class DiskCleanupService
{
    public static List<CleanupTargetItem> ScanCleanupTargets()
    {
        var explorerCacheDir = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), @"Microsoft\Windows\Explorer");
        var crashDumpsDir = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "CrashDumps");

        return
        [
            new CleanupTargetItem
            {
                Id = "temp",
                TitleVi = "File tạm Hệ thống & Người dùng (Temp)",
                TitleEn = "User & System Temp Files",
                DescriptionVi = @"%TEMP% và C:\Windows\Temp",
                SizeMb = GetDirSizeMb(Path.GetTempPath()) + GetDirSizeMb(@"C:\Windows\Temp")
            },
            new CleanupTargetItem
            {
                Id = "wu_cache",
                TitleVi = "Bộ nhớ đệm Windows Update",
                TitleEn = "Windows Update Download Cache",
                DescriptionVi = @"C:\Windows\SoftwareDistribution\Download",
                SizeMb = GetDirSizeMb(@"C:\Windows\SoftwareDistribution\Download")
            },
            new CleanupTargetItem
            {
                Id = "prefetch",
                TitleVi = "Dữ liệu Prefetch",
                TitleEn = "Windows Prefetch",
                DescriptionVi = @"C:\Windows\Prefetch",
                SizeMb = GetDirSizeMb(@"C:\Windows\Prefetch")
            },
            new CleanupTargetItem
            {
                Id = "thumbnails",
                TitleVi = "Bộ nhớ đệm ảnh thu nhỏ (Thumbnail Cache)",
                TitleEn = "Thumbnail Cache",
                DescriptionVi = "thumbcache_*.db trong AppData\\Local\\Microsoft\\Windows\\Explorer",
                SizeMb = GetPatternSizeMb(explorerCacheDir, "thumbcache_*.db")
            },
            new CleanupTargetItem
            {
                Id = "crash_dumps",
                TitleVi = "File báo lỗi Crash Dumps",
                TitleEn = "System & App Crash Dumps",
                DescriptionVi = @"C:\Windows\Minidump và AppData\Local\CrashDumps",
                SizeMb = GetDirSizeMb(@"C:\Windows\Minidump") + GetDirSizeMb(crashDumpsDir)
            },
            new CleanupTargetItem
            {
                Id = "recycle_bin",
                TitleVi = "Thùng rác (Recycle Bin)",
                TitleEn = "Recycle Bin",
                DescriptionVi = "Dọn sạch toàn bộ file đã xóa trong Thùng rác",
                SizeMb = GetDirSizeMb(@"C:\$Recycle.Bin")
            },
            new CleanupTargetItem
            {
                Id = "windows_old",
                TitleVi = "Thư mục Windows cũ (C:\\Windows.old)",
                TitleEn = "Previous Windows Installation (Windows.old)",
                DescriptionVi = "Giải phóng hàng chục GB nếu nâng cấp từ bản Win cũ",
                SizeMb = GetDirSizeMb(@"C:\Windows.old")
            }
        ];
    }

    public static (double FreedMb, string Report) RunSelectedCleanup(
        IEnumerable<CleanupTargetItem> targets,
        bool runDismResetBase,
        bool enableCompactOs,
        Action<int, string>? onProgress = null)
    {
        var cDrive = new DriveInfo("C");
        long beforeFree = cDrive.IsReady ? cDrive.AvailableFreeSpace : 0;
        var logs = new List<string>();

        var explorerCacheDir = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), @"Microsoft\Windows\Explorer");
        var crashDumpsDir = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "CrashDumps");

        var selectedList = targets.Where(x => x.IsSelected).ToList();
        int totalSteps = selectedList.Count + (runDismResetBase ? 1 : 0) + (enableCompactOs ? 1 : 0);
        if (totalSteps == 0) totalSteps = 1;
        int currentStep = 0;

        void ReportStep(string msg)
        {
            currentStep++;
            int pct = Math.Min(100, (int)Math.Round(currentStep * 100.0 / totalSteps));
            logs.Add(msg);
            onProgress?.Invoke(pct, msg);
        }

        foreach (var t in selectedList)
        {
            onProgress?.Invoke(Math.Min(99, (int)Math.Round(currentStep * 100.0 / totalSteps)), $"Đang xử lý: {t.TitleVi}...");
            switch (t.Id)
            {
                case "temp":
                    CleanDirectoryContents(Path.GetTempPath());
                    CleanDirectoryContents(@"C:\Windows\Temp");
                    ReportStep("✓ Đã dọn Temp người dùng & hệ thống");
                    break;
                case "wu_cache":
                    CleanDirectoryContents(@"C:\Windows\SoftwareDistribution\Download");
                    SystemCommandHelper.RunPowerShell("Delete-DeliveryOptimizationCache -Force -ErrorAction SilentlyContinue", 30_000);
                    ReportStep("✓ Đã dọn bộ nhớ đệm Windows Update & Delivery Optimization");
                    break;
                case "prefetch":
                    CleanDirectoryContents(@"C:\Windows\Prefetch");
                    ReportStep("✓ Đã dọn dữ liệu Prefetch");
                    break;
                case "thumbnails":
                    CleanPattern(explorerCacheDir, "thumbcache_*.db");
                    ReportStep("✓ Đã dọn Thumbnail Cache");
                    break;
                case "crash_dumps":
                    CleanDirectoryContents(@"C:\Windows\Minidump");
                    CleanDirectoryContents(crashDumpsDir);
                    ReportStep("✓ Đã dọn Crash Dumps");
                    break;
                case "recycle_bin":
                    SystemCommandHelper.RunPowerShell("Clear-RecycleBin -Force -ErrorAction SilentlyContinue", 30_000);
                    ReportStep("✓ Đã dọn sạch Thùng rác (Recycle Bin)");
                    break;
                case "windows_old":
                    if (Directory.Exists(@"C:\Windows.old"))
                    {
                        SystemCommandHelper.RunProcess("cmd.exe", "/c takeown /F C:\\Windows.old /R /D Y && icacls C:\\Windows.old /grant administrators:F /T && rmdir /s /q C:\\Windows.old", 180_000);
                        ReportStep("✓ Đã xóa thư mục C:\\Windows.old");
                    }
                    else
                    {
                        ReportStep("• Không có C:\\Windows.old");
                    }
                    break;
            }
        }

        if (runDismResetBase)
        {
            onProgress?.Invoke(Math.Min(99, (int)Math.Round(currentStep * 100.0 / totalSteps)), "Đang chạy DISM /StartComponentCleanup /ResetBase (có thể mất 1-3 phút)...");
            var (code, _, _) = SystemCommandHelper.RunProcess("dism.exe", "/Online /Cleanup-Image /StartComponentCleanup /ResetBase", 300_000);
            ReportStep($"✓ Hoàn tất DISM ResetBase (exit {code})");
        }

        if (enableCompactOs)
        {
            onProgress?.Invoke(Math.Min(99, (int)Math.Round(currentStep * 100.0 / totalSteps)), "Đang nén hệ điều hành với CompactOS (có thể mất vài phút)...");
            var (code, _, _) = SystemCommandHelper.RunProcess("compact.exe", "/CompactOS:always", 600_000);
            ReportStep($"✓ Hoàn tất CompactOS (exit {code})");
        }

        var cDriveAfter = new DriveInfo("C");
        long afterFree = cDriveAfter.IsReady ? cDriveAfter.AvailableFreeSpace : beforeFree;
        double freedMb = Math.Max(0, Math.Round((afterFree - beforeFree) / (1024.0 * 1024.0), 1));
        onProgress?.Invoke(100, $"Hoàn tất! Đã giải phóng thêm ~{freedMb} MB trên ổ C.");

        return (freedMb, string.Join(Environment.NewLine, logs));
    }

    private static double GetDirSizeMb(string path)
    {
        if (!Directory.Exists(path)) return 0;
        long bytes = 0;
        try
        {
            foreach (var file in Directory.EnumerateFiles(path, "*", new EnumerationOptions { IgnoreInaccessible = true, RecurseSubdirectories = true }))
            {
                try { bytes += new FileInfo(file).Length; } catch { }
            }
        }
        catch { }
        return Math.Round(bytes / (1024.0 * 1024.0), 1);
    }

    private static double GetPatternSizeMb(string dir, string pattern)
    {
        if (!Directory.Exists(dir)) return 0;
        long bytes = 0;
        try
        {
            foreach (var file in Directory.EnumerateFiles(dir, pattern))
            {
                try { bytes += new FileInfo(file).Length; } catch { }
            }
        }
        catch { }
        return Math.Round(bytes / (1024.0 * 1024.0), 1);
    }

    private static void CleanPattern(string dir, string pattern)
    {
        if (!Directory.Exists(dir)) return;
        foreach (var file in Directory.EnumerateFiles(dir, pattern))
        {
            try { File.Delete(file); } catch { }
        }
    }

    private static void CleanDirectoryContents(string dir)
    {
        if (!Directory.Exists(dir)) return;
        try
        {
            foreach (var file in Directory.EnumerateFiles(dir))
            {
                try { File.Delete(file); } catch { }
            }
            foreach (var sub in Directory.EnumerateDirectories(dir))
            {
                try { Directory.Delete(sub, true); } catch { }
            }
        }
        catch { }
    }
}
