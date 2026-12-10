using System.IO;
using System.Text;
using WinTechOptimizer.Models;

namespace WinTechOptimizer.Services;

public sealed class DiskCleanupService
{
    private readonly ICommandRunner _commandRunner;
    private readonly ISystemEnvironment _env;

    public DiskCleanupService()
        : this(null, null)
    {
    }

    public DiskCleanupService(ICommandRunner? commandRunner = null, ISystemEnvironment? environment = null)
    {
        _commandRunner = commandRunner ?? SystemCommandHelper.CommandRunner;
        _env = environment ?? SystemCommandHelper.Environment;
    }

    public static List<CleanupTargetItem> ScanCleanupTargets() =>
        new DiskCleanupService().ScanTargets();

    public static CleanupScopePreview BuildCleanupPreview(
        IEnumerable<CleanupTargetItem> targets,
        bool resetBase,
        bool compactOs) =>
        new DiskCleanupService().BuildPreview(targets, resetBase, compactOs);

    public static (double FreedMb, string Report) RunSelectedCleanup(
        IEnumerable<CleanupTargetItem> targets,
        bool runDismResetBase,
        bool enableCompactOs,
        Action<int, string>? onProgress = null)
    {
        var (freed, report, _) = new DiskCleanupService()
            .RunCleanupAsync(targets, runDismResetBase, enableCompactOs, confirmDestructiveOptIn: false, progress: null, onProgress: onProgress)
            .GetAwaiter()
            .GetResult();
        return (freed, report);
    }

    public static Task<(double FreedMb, string Report, OperationResult Result)> RunSelectedCleanupAsync(
        IEnumerable<CleanupTargetItem> targets,
        bool runDismResetBase,
        bool enableCompactOs,
        bool confirmDestructiveOptIn = false,
        IProgress<ProcessProgressUpdate>? progress = null,
        Action<int, string>? onProgress = null,
        CancellationToken cancellationToken = default) =>
        new DiskCleanupService().RunCleanupAsync(
            targets,
            runDismResetBase,
            enableCompactOs,
            confirmDestructiveOptIn,
            progress,
            onProgress,
            cancellationToken);

    public List<CleanupTargetItem> ScanTargets()
    {
        var paths = ResolveSystemPaths();

        return
        [
            new CleanupTargetItem
            {
                Id = "temp",
                TitleVi = "File tạm Hệ thống & Người dùng (Temp)",
                TitleEn = "User & System Temp Files",
                DescriptionVi = $"%TEMP% và {paths.WindowsTemp}",
                IsSelected = true,
                IsDestructive = false,
                ResolvedPaths = [paths.UserTemp, paths.WindowsTemp],
                SizeMb = Math.Round(GetDirSizeMb(paths.UserTemp) + GetDirSizeMb(paths.WindowsTemp), 1)
            },
            new CleanupTargetItem
            {
                Id = "wu_cache",
                TitleVi = "Bộ nhớ đệm Windows Update",
                TitleEn = "Windows Update Download Cache",
                DescriptionVi = paths.WuDownload,
                IsSelected = true,
                IsDestructive = false,
                ResolvedPaths = [paths.WuDownload],
                SizeMb = GetDirSizeMb(paths.WuDownload)
            },
            new CleanupTargetItem
            {
                Id = "prefetch",
                TitleVi = "Dữ liệu Prefetch",
                TitleEn = "Windows Prefetch",
                DescriptionVi = paths.Prefetch,
                IsSelected = true,
                IsDestructive = false,
                ResolvedPaths = [paths.Prefetch],
                SizeMb = GetDirSizeMb(paths.Prefetch)
            },
            new CleanupTargetItem
            {
                Id = "thumbnails",
                TitleVi = "Bộ nhớ đệm ảnh thu nhỏ (Thumbnail Cache)",
                TitleEn = "Thumbnail Cache",
                DescriptionVi = "thumbcache_*.db trong AppData\\Local\\Microsoft\\Windows\\Explorer",
                IsSelected = true,
                IsDestructive = false,
                ResolvedPaths = [paths.ExplorerCache],
                SizeMb = GetPatternSizeMb(paths.ExplorerCache, "thumbcache_*.db")
            },
            new CleanupTargetItem
            {
                Id = "crash_dumps",
                TitleVi = "File báo lỗi Crash Dumps",
                TitleEn = "System & App Crash Dumps",
                DescriptionVi = $"{paths.Minidump} và {paths.CrashDumps}",
                IsSelected = true,
                IsDestructive = false,
                ResolvedPaths = [paths.Minidump, paths.CrashDumps],
                SizeMb = Math.Round(GetDirSizeMb(paths.Minidump) + GetDirSizeMb(paths.CrashDumps), 1)
            },
            new CleanupTargetItem
            {
                Id = "recycle_bin",
                TitleVi = $"Thùng rác ({paths.DriveLetter}:\\$Recycle.Bin)",
                TitleEn = $"Recycle Bin ({paths.DriveLetter}:\\)",
                DescriptionVi = $"Dọn sạch toàn bộ file đã xóa trong Thùng rác ổ {paths.DriveLetter}:",
                IsSelected = true,
                IsDestructive = false,
                ResolvedPaths = [paths.RecycleBin],
                SizeMb = GetDirSizeMb(paths.RecycleBin)
            },
            new CleanupTargetItem
            {
                Id = "windows_old",
                TitleVi = $"Thư mục Windows cũ ({paths.WindowsOld})",
                TitleEn = $"Previous Windows Installation ({paths.WindowsOld})",
                DescriptionVi = "Xóa vĩnh viễn bản Windows cũ (không thể rollback về bản cũ sau khi xóa)",
                IsSelected = false,
                IsDestructive = true,
                ResolvedPaths = [paths.WindowsOld],
                SizeMb = GetDirSizeMb(paths.WindowsOld)
            }
        ];
    }

    public CleanupScopePreview BuildPreview(
        IEnumerable<CleanupTargetItem> targets,
        bool resetBase,
        bool compactOs)
    {
        var paths = ResolveSystemPaths();
        var installations = _env.DetectWindowsInstallations();
        var selectedTargets = targets.Where(t => t.IsSelected).ToList();

        var previewTargets = new List<CleanupTargetPreviewItem>();
        foreach (var target in selectedTargets)
        {
            var resolved = target.ResolvedPaths.Count > 0
                ? target.ResolvedPaths
                : ResolvePathsForTargetId(target.Id, paths);
            bool isDestructive = target.IsDestructive || string.Equals(target.Id, "windows_old", StringComparison.OrdinalIgnoreCase);

            previewTargets.Add(new CleanupTargetPreviewItem(
                Id: target.Id,
                Title: Loc.Instance.IsVietnamese ? target.TitleVi : target.TitleEn,
                ResolvedPaths: resolved,
                EstimatedMb: target.SizeMb,
                IsDestructive: isDestructive));
        }

        var warnings = new List<string>();
        bool hasWindowsOld = previewTargets.Any(t => string.Equals(t.Id, "windows_old", StringComparison.OrdinalIgnoreCase));
        if (hasWindowsOld)
        {
            warnings.Add(Loc.Instance.IsVietnamese
                ? $"CẢNH BÁO: Xóa {paths.WindowsOld} sẽ không thể khôi phục về phiên bản Windows trước đó."
                : $"WARNING: Deleting {paths.WindowsOld} permanently removes rollback to the previous Windows version.");
        }

        if (resetBase)
        {
            warnings.Add(Loc.Instance.IsVietnamese
                ? "CẢNH BÁO: DISM /StartComponentCleanup /ResetBase xóa vĩnh viễn các bản cập nhật cũ (không thể gỡ update đã cài)."
                : "WARNING: DISM /StartComponentCleanup /ResetBase permanently removes superseded updates (cannot uninstall existing updates).");
        }

        if (compactOs)
        {
            warnings.Add(Loc.Instance.IsVietnamese
                ? "Lưu ý: CompactOS sẽ nén file hệ thống Windows (mất vài phút, có thể hoàn tác bằng compact /CompactOS:never)."
                : "Note: CompactOS compresses Windows OS binaries (takes several minutes).");
        }

        var otherOsDrives = installations.Where(i => !i.IsCurrentOs).Select(i => $"{i.DriveLetter}:\\").ToList();
        if (otherOsDrives.Count > 0)
        {
            warnings.Add(Loc.Instance.IsVietnamese
                ? $"Multi-boot phát hiện thêm Windows tại {string.Join(", ", otherOsDrives)} — chỉ dọn dẹp trên ổ hệ điều hành hiện tại ({paths.DriveLetter}:\\)."
                : $"Multi-boot detected Windows on {string.Join(", ", otherOsDrives)} — cleanup only targets current OS drive ({paths.DriveLetter}:\\).");
        }

        bool requiresOptIn = previewTargets.Any(t => t.IsDestructive) || resetBase || compactOs;
        double totalMb = Math.Round(previewTargets.Sum(t => t.EstimatedMb), 1);

        return new CleanupScopePreview(
            SystemDriveLetter: paths.DriveLetter,
            Installations: installations,
            Targets: previewTargets,
            IncludeResetBase: resetBase,
            IncludeCompactOs: compactOs,
            TotalEstimatedMb: totalMb,
            RequiresExplicitOptIn: requiresOptIn,
            Warnings: warnings);
    }

    public async Task<(double FreedMb, string Report, OperationResult Result)> RunCleanupAsync(
        IEnumerable<CleanupTargetItem> targets,
        bool runDismResetBase,
        bool enableCompactOs,
        bool confirmDestructiveOptIn = false,
        IProgress<ProcessProgressUpdate>? progress = null,
        Action<int, string>? onProgress = null,
        CancellationToken cancellationToken = default)
    {
        var paths = ResolveSystemPaths();
        long beforeFree = _env.GetDriveSpace(paths.DriveLetter)?.AvailableFreeBytes ?? 0;
        var logs = new List<string>();
        var stepStatuses = new List<ExecutionStatus>();
        bool anyLongRunning = false;

        var selectedList = targets.Where(x => x.IsSelected).ToList();
        int totalSteps = selectedList.Count + (runDismResetBase ? 1 : 0) + (enableCompactOs ? 1 : 0);
        if (totalSteps == 0) totalSteps = 1;
        int currentStep = 0;

        void ReportStep(string msg, ExecutionStatus status)
        {
            currentStep++;
            stepStatuses.Add(status);
            int pct = Math.Min(100, (int)Math.Round(currentStep * 100.0 / totalSteps));
            logs.Add(msg);
            onProgress?.Invoke(pct, msg);
        }

        IProgress<ProcessProgressUpdate> CreateStepProgress(int pctSnapshot) =>
            new SyncProgress<ProcessProgressUpdate>(update =>
            {
                if (update.IsLongRunning) anyLongRunning = true;
                progress?.Report(update);
                if (!string.IsNullOrWhiteSpace(update.Message))
                    onProgress?.Invoke(pctSnapshot, update.Message);
            });

        foreach (var t in selectedList)
        {
            if (cancellationToken.IsCancellationRequested)
            {
                return (0, string.Join(Environment.NewLine, logs), new OperationResult(ExecutionStatus.Cancelled, "Cleanup cancelled."));
            }

            int pctNow = Math.Min(99, (int)Math.Round(currentStep * 100.0 / totalSteps));
            onProgress?.Invoke(pctNow, $"Đang xử lý: {t.TitleVi}...");

            switch (t.Id)
            {
                case "temp":
                    CleanDirectoryContents(paths.UserTemp);
                    CleanDirectoryContents(paths.WindowsTemp);
                    ReportStep($"✓ Đã dọn Temp người dùng & hệ thống ({paths.WindowsTemp})", ExecutionStatus.Success);
                    break;

                case "wu_cache":
                {
                    CleanDirectoryContents(paths.WuDownload);
                    var res = await RunPowerShellAsync(
                        "Delete-DeliveryOptimizationCache -Force -ErrorAction SilentlyContinue",
                        timeoutMs: 30_000,
                        CreateStepProgress(pctNow),
                        cancellationToken).ConfigureAwait(false);
                    var status = res.ToExecutionStatus();
                    ReportStep(
                        status is ExecutionStatus.Success or ExecutionStatus.RebootRequired
                            ? $"✓ Đã dọn bộ nhớ đệm Windows Update ({paths.WuDownload})"
                            : $"✗ Lỗi dọn Delivery Optimization Cache (exit {res.ExitCode})",
                        status);
                    break;
                }

                case "prefetch":
                    CleanDirectoryContents(paths.Prefetch);
                    ReportStep($"✓ Đã dọn dữ liệu Prefetch ({paths.Prefetch})", ExecutionStatus.Success);
                    break;

                case "thumbnails":
                    CleanPattern(paths.ExplorerCache, "thumbcache_*.db");
                    ReportStep("✓ Đã dọn Thumbnail Cache", ExecutionStatus.Success);
                    break;

                case "crash_dumps":
                    CleanDirectoryContents(paths.Minidump);
                    CleanDirectoryContents(paths.CrashDumps);
                    ReportStep($"✓ Đã dọn Crash Dumps ({paths.Minidump})", ExecutionStatus.Success);
                    break;

                case "recycle_bin":
                {
                    var res = await RunPowerShellAsync(
                        $"Clear-RecycleBin -DriveLetter '{paths.DriveLetter}' -Force -ErrorAction SilentlyContinue",
                        timeoutMs: 30_000,
                        CreateStepProgress(pctNow),
                        cancellationToken).ConfigureAwait(false);
                    var status = res.ToExecutionStatus();
                    ReportStep(
                        status is ExecutionStatus.Success or ExecutionStatus.RebootRequired
                            ? $"✓ Đã dọn sạch Thùng rác (ổ {paths.DriveLetter}:)"
                            : $"✗ Lỗi dọn Thùng rác (exit {res.ExitCode})",
                        status);
                    break;
                }

                case "windows_old":
                {
                    if (!confirmDestructiveOptIn)
                    {
                        ReportStep($"• Bỏ qua {paths.WindowsOld} (cần xác nhận explicit opt-in)", ExecutionStatus.Skipped);
                        break;
                    }

                    if (!Directory.Exists(paths.WindowsOld))
                    {
                        ReportStep($"• Không có {paths.WindowsOld}", ExecutionStatus.Skipped);
                        break;
                    }

                    var res = await _commandRunner.RunAsync(
                        new ProcessRunRequest(
                            "cmd.exe",
                            $"/c takeown /F \"{paths.WindowsOld}\" /R /D Y && icacls \"{paths.WindowsOld}\" /grant administrators:F /T && rmdir /s /q \"{paths.WindowsOld}\"",
                            TimeoutMs: null),
                        CreateStepProgress(pctNow),
                        cancellationToken).ConfigureAwait(false);

                    if (res.WasLongRunning) anyLongRunning = true;
                    var status = res.ToExecutionStatus();
                    bool stillExists = Directory.Exists(paths.WindowsOld);
                    if (status is ExecutionStatus.Success or ExecutionStatus.RebootRequired && !stillExists)
                    {
                        ReportStep($"✓ Đã xóa thư mục {paths.WindowsOld}", status);
                    }
                    else
                    {
                        ReportStep(
                            $"✗ Không thể xóa hoàn toàn {paths.WindowsOld} (exit {res.ExitCode})",
                            ExecutionStatus.Failed);
                    }
                    break;
                }
            }
        }

        if (runDismResetBase)
        {
            if (!confirmDestructiveOptIn)
            {
                ReportStep("• Bỏ qua DISM /ResetBase (cần xác nhận explicit opt-in)", ExecutionStatus.Skipped);
            }
            else
            {
                int pctNow = Math.Min(99, (int)Math.Round(currentStep * 100.0 / totalSteps));
                onProgress?.Invoke(pctNow, "Đang chạy DISM /StartComponentCleanup /ResetBase (không giới hạn thời gian)...");
                var res = await _commandRunner.RunAsync(
                    new ProcessRunRequest("dism.exe", "/Online /Cleanup-Image /StartComponentCleanup /ResetBase", TimeoutMs: null),
                    CreateStepProgress(pctNow),
                    cancellationToken).ConfigureAwait(false);

                if (res.WasLongRunning) anyLongRunning = true;
                var status = res.ToExecutionStatus();
                ReportStep(
                    status == ExecutionStatus.Success
                        ? "✓ Hoàn tất DISM ResetBase (exit 0)"
                        : status == ExecutionStatus.RebootRequired
                            ? $"⚠ DISM ResetBase hoàn tất, cần khởi động lại (exit {res.ExitCode})"
                            : $"✗ DISM ResetBase thất bại (exit {res.ExitCode})",
                    status);
            }
        }

        if (enableCompactOs)
        {
            if (!confirmDestructiveOptIn)
            {
                ReportStep("• Bỏ qua CompactOS (cần xác nhận explicit opt-in)", ExecutionStatus.Skipped);
            }
            else
            {
                int pctNow = Math.Min(99, (int)Math.Round(currentStep * 100.0 / totalSteps));
                onProgress?.Invoke(pctNow, "Đang nén hệ điều hành với CompactOS (không giới hạn thời gian)...");
                var res = await _commandRunner.RunAsync(
                    new ProcessRunRequest("compact.exe", "/CompactOS:always", TimeoutMs: null),
                    CreateStepProgress(pctNow),
                    cancellationToken).ConfigureAwait(false);

                if (res.WasLongRunning) anyLongRunning = true;
                var status = res.ToExecutionStatus();
                ReportStep(
                    status == ExecutionStatus.Success
                        ? "✓ Hoàn tất CompactOS (exit 0)"
                        : status == ExecutionStatus.RebootRequired
                            ? $"⚠ CompactOS hoàn tất, cần khởi động lại (exit {res.ExitCode})"
                            : $"✗ CompactOS thất bại (exit {res.ExitCode})",
                    status);
            }
        }

        long afterFree = _env.GetDriveSpace(paths.DriveLetter)?.AvailableFreeBytes ?? beforeFree;
        double freedMb = Math.Max(0, Math.Round((afterFree - beforeFree) / (1024.0 * 1024.0), 1));
        onProgress?.Invoke(100, $"Hoàn tất! Đã giải phóng thêm ~{freedMb} MB trên ổ {paths.DriveLetter}:.");

        var finalStatus = stepStatuses.Contains(ExecutionStatus.Failed)
            ? ExecutionStatus.Failed
            : stepStatuses.Contains(ExecutionStatus.Cancelled)
                ? ExecutionStatus.Cancelled
                : stepStatuses.Contains(ExecutionStatus.RebootRequired)
                    ? ExecutionStatus.RebootRequired
                    : stepStatuses.Count > 0 && stepStatuses.All(s => s == ExecutionStatus.Skipped)
                        ? ExecutionStatus.Skipped
                        : ExecutionStatus.Success;

        var reportText = string.Join(Environment.NewLine, logs);
        var result = new OperationResult(
            finalStatus,
            $"Cleanup finished ({finalStatus}) on {paths.DriveLetter}:. Freed ~{freedMb} MB.",
            finalStatus == ExecutionStatus.RebootRequired ? 3010 : (finalStatus == ExecutionStatus.Failed ? -1 : 0),
            anyLongRunning,
            reportText);

        return (freedMb, reportText, result);
    }

    private Task<ProcessExecutionResult> RunPowerShellAsync(
        string script,
        int? timeoutMs,
        IProgress<ProcessProgressUpdate>? progress,
        CancellationToken cancellationToken)
    {
        var encoded = Convert.ToBase64String(Encoding.Unicode.GetBytes(script));
        return _commandRunner.RunAsync(
            new ProcessRunRequest(
                "powershell.exe",
                $"-NoProfile -NonInteractive -ExecutionPolicy Bypass -EncodedCommand {encoded}",
                TimeoutMs: timeoutMs),
            progress,
            cancellationToken);
    }

    private ResolvedSystemPaths ResolveSystemPaths()
    {
        var winDir = _env.GetWindowsDirectory().TrimEnd('\\');
        var driveLetter = _env.GetSystemDriveLetter();
        var driveRoot = $"{driveLetter}:\\";
        var localAppData = _env.GetLocalAppDataFolder();

        return new ResolvedSystemPaths(
            DriveLetter: driveLetter,
            WindowsDir: winDir,
            UserTemp: _env.GetTempPath(),
            WindowsTemp: Path.Combine(winDir, "Temp"),
            WuDownload: Path.Combine(winDir, "SoftwareDistribution", "Download"),
            Prefetch: Path.Combine(winDir, "Prefetch"),
            ExplorerCache: Path.Combine(localAppData, @"Microsoft\Windows\Explorer"),
            Minidump: Path.Combine(winDir, "Minidump"),
            CrashDumps: Path.Combine(localAppData, "CrashDumps"),
            RecycleBin: Path.Combine(driveRoot, "$Recycle.Bin"),
            WindowsOld: Path.Combine(driveRoot, "Windows.old"));
    }

    private static IReadOnlyList<string> ResolvePathsForTargetId(string id, ResolvedSystemPaths paths) => id switch
    {
        "temp" => [paths.UserTemp, paths.WindowsTemp],
        "wu_cache" => [paths.WuDownload],
        "prefetch" => [paths.Prefetch],
        "thumbnails" => [paths.ExplorerCache],
        "crash_dumps" => [paths.Minidump, paths.CrashDumps],
        "recycle_bin" => [paths.RecycleBin],
        "windows_old" => [paths.WindowsOld],
        _ => []
    };

    private static double GetDirSizeMb(string path)
    {
        if (string.IsNullOrWhiteSpace(path) || !Directory.Exists(path)) return 0;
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
        if (string.IsNullOrWhiteSpace(dir) || !Directory.Exists(dir)) return 0;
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
        if (string.IsNullOrWhiteSpace(dir) || !Directory.Exists(dir)) return;
        try
        {
            foreach (var file in Directory.EnumerateFiles(dir, pattern))
            {
                try { File.Delete(file); } catch { }
            }
        }
        catch { }
    }

    private static void CleanDirectoryContents(string dir)
    {
        if (string.IsNullOrWhiteSpace(dir) || !Directory.Exists(dir)) return;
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

    private sealed record ResolvedSystemPaths(
        string DriveLetter,
        string WindowsDir,
        string UserTemp,
        string WindowsTemp,
        string WuDownload,
        string Prefetch,
        string ExplorerCache,
        string Minidump,
        string CrashDumps,
        string RecycleBin,
        string WindowsOld);

    private sealed class SyncProgress<T>(Action<T> handler) : IProgress<T>
    {
        public void Report(T value) => handler(value);
    }
}
