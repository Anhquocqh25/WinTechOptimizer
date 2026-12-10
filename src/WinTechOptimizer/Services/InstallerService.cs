using System.IO;
using System.Text.Json;
using WinTechOptimizer.Models;

namespace WinTechOptimizer.Services;

public sealed class InstallerService
{
    private sealed record ManifestEntry(string SilentArgs, bool Interactive);

    private readonly ICommandRunner _commandRunner;
    private readonly ISystemEnvironment _env;

    public InstallerService()
        : this(null, null)
    {
    }

    public InstallerService(ICommandRunner? commandRunner = null, ISystemEnvironment? environment = null)
    {
        _commandRunner = commandRunner ?? SystemCommandHelper.CommandRunner;
        _env = environment ?? SystemCommandHelper.Environment;
    }

    public static List<AppInstallItem> BuildOnlineCatalog()
    {
        return
        [
            // Runtime & Drivers
            new AppInstallItem { Id = "winget_vcredist_x64", Name = "Visual C++ 2015-2022 Redist (x64)", Category = "Runtime & Driver", SourceType = InstallSourceType.Winget, WingetId = "Microsoft.VCRedist.2015+.x64", DescriptionVi = "Thư viện C++ 64-bit thiết yếu cho game & phần mềm", DescriptionEn = "Essential 64-bit C++ runtime" },
            new AppInstallItem { Id = "winget_vcredist_x86", Name = "Visual C++ 2015-2022 Redist (x86)", Category = "Runtime & Driver", SourceType = InstallSourceType.Winget, WingetId = "Microsoft.VCRedist.2015+.x86", DescriptionVi = "Thư viện C++ 32-bit cho app cũ & game", DescriptionEn = "Essential 32-bit C++ runtime" },
            new AppInstallItem { Id = "winget_directx", Name = "DirectX End-User Runtime", Category = "Runtime & Driver", SourceType = InstallSourceType.Winget, WingetId = "Microsoft.DirectX", DescriptionVi = "Thư viện DirectX 9/10/11 cho game & đồ họa", DescriptionEn = "Legacy DirectX runtime libraries" },
            new AppInstallItem { Id = "winget_dotnet8", Name = ".NET Desktop Runtime 8.0", Category = "Runtime & Driver", SourceType = InstallSourceType.Winget, WingetId = "Microsoft.DotNet.DesktopRuntime.8", DescriptionVi = "Runtime cho các ứng dụng .NET hiện đại", DescriptionEn = "Runtime for modern .NET desktop apps" },
            new AppInstallItem { Id = "winget_sdio", Name = "Snappy Driver Installer Origin (SDIO)", Category = "Runtime & Driver", SourceType = InstallSourceType.Winget, WingetId = "GlennDelahoy.SnappyDriverInstallerOrigin", DescriptionVi = "Tìm & cài đầy đủ Driver còn thiếu (LAN/Wi-Fi/Audio/Chipset)", DescriptionEn = "Full offline/online driver updater" },
            new AppInstallItem { Id = "winget_intel_dsa", Name = "Intel Driver & Support Assistant", Category = "Runtime & Driver", SourceType = InstallSourceType.Winget, WingetId = "Intel.IntelDriverAndSupportAssistant", DescriptionVi = "Tự động cập nhật Driver Wi-Fi/LAN/iGPU Intel chính hãng", DescriptionEn = "Official Intel Wi-Fi/LAN/Graphics updater" },

            // Bộ gõ & Văn phòng
            new AppInstallItem { Id = "winget_unikey", Name = "UniKey", Category = "Văn phòng", SourceType = InstallSourceType.Winget, WingetId = "PhamKimLong.UniKey", DescriptionVi = "Bộ gõ Tiếng Việt phổ biến nhất", DescriptionEn = "Classic Vietnamese keyboard input" },
            new AppInstallItem { Id = "winget_evkey", Name = "EVKey (Bộ gõ Tiếng Việt)", Category = "Văn phòng", SourceType = InstallSourceType.Winget, WingetId = "lamquangminh.EVKey", DescriptionVi = "Bộ gõ Tiếng Việt sửa lỗi gạch chân trên Win 10/11", DescriptionEn = "Modern Vietnamese input method" },
            new AppInstallItem { Id = "winget_foxit", Name = "Foxit PDF Reader", Category = "Văn phòng", SourceType = InstallSourceType.Winget, WingetId = "Foxit.FoxitReader", DescriptionVi = "Đọc & ký tài liệu PDF chuyên nghiệp", DescriptionEn = "Full-featured PDF reader" },
            new AppInstallItem { Id = "winget_sumatra", Name = "Sumatra PDF", Category = "Văn phòng", SourceType = InstallSourceType.Winget, WingetId = "SumatraPDF.SumatraPDF", DescriptionVi = "Đọc file PDF siêu nhẹ, mở tức thì", DescriptionEn = "Ultra-lightweight PDF reader" },
            new AppInstallItem { Id = "winget_libreoffice", Name = "LibreOffice", Category = "Văn phòng", SourceType = InstallSourceType.Winget, WingetId = "TheDocumentFoundation.LibreOffice", DescriptionVi = "Bộ soạn thảo Word/Excel/PowerPoint miễn phí", DescriptionEn = "Free open-source Office suite" },
            new AppInstallItem { Id = "winget_notepadpp", Name = "Notepad++", Category = "Văn phòng", SourceType = InstallSourceType.Winget, WingetId = "Notepad++.Notepad++", DescriptionVi = "Trình soạn thảo text & code siêu nhẹ", DescriptionEn = "Lightweight text & code editor" },

            // Trình duyệt & Kết nối
            new AppInstallItem { Id = "winget_chrome", Name = "Google Chrome", Category = "Trình duyệt & Kết nối", SourceType = InstallSourceType.Winget, WingetId = "Google.Chrome", DescriptionVi = "Trình duyệt web phổ biến nhất", DescriptionEn = "Popular web browser" },
            new AppInstallItem { Id = "winget_firefox", Name = "Mozilla Firefox", Category = "Trình duyệt & Kết nối", SourceType = InstallSourceType.Winget, WingetId = "Mozilla.Firefox", DescriptionVi = "Trình duyệt mã nguồn mở nhẹ & bảo mật", DescriptionEn = "Fast privacy-focused browser" },
            new AppInstallItem { Id = "winget_coccoc", Name = "Cốc Cốc Browser", Category = "Trình duyệt & Kết nối", SourceType = InstallSourceType.Winget, WingetId = "CocCoc.CocCoc", DescriptionVi = "Trình duyệt Việt hỗ trợ tải video & gõ tiếng Việt", DescriptionEn = "Vietnamese web browser" },
            new AppInstallItem { Id = "winget_zalo", Name = "Zalo PC", Category = "Trình duyệt & Kết nối", SourceType = InstallSourceType.Winget, WingetId = "VNG.Zalo", DescriptionVi = "Ứng dụng nhắn tin & làm việc phổ biến tại VN", DescriptionEn = "Zalo Desktop messaging" },
            new AppInstallItem { Id = "winget_telegram", Name = "Telegram Desktop", Category = "Trình duyệt & Kết nối", SourceType = InstallSourceType.Winget, WingetId = "Telegram.TelegramDesktop", DescriptionVi = "Nhắn tin & truyền file dung lượng lớn", DescriptionEn = "Fast cloud messaging" },
            new AppInstallItem { Id = "winget_ultraviewer", Name = "UltraViewer", Category = "Trình duyệt & Kết nối", SourceType = InstallSourceType.Winget, WingetId = "DucFabulous.UltraViewer", DescriptionVi = "Điều khiển máy tính từ xa phổ biến cho KTV VN", DescriptionEn = "Remote desktop support tool" },
            new AppInstallItem { Id = "winget_anydesk", Name = "AnyDesk", Category = "Trình duyệt & Kết nối", SourceType = InstallSourceType.Winget, WingetId = "AnyDeskSoftwareGmbH.AnyDesk", DescriptionVi = "Hỗ trợ điều khiển máy tính từ xa siêu mượt", DescriptionEn = "Fast remote desktop tool" },
            new AppInstallItem { Id = "winget_teamviewer", Name = "TeamViewer", Category = "Trình duyệt & Kết nối", SourceType = InstallSourceType.Winget, WingetId = "TeamViewer.TeamViewer", DescriptionVi = "Phần mềm hỗ trợ từ xa quốc tế", DescriptionEn = "Remote support & access" },

            // Tiện ích & Kỹ thuật
            new AppInstallItem { Id = "winget_7zip", Name = "7-Zip", Category = "Tiện ích & Kỹ thuật", SourceType = InstallSourceType.Winget, WingetId = "7zip.7zip", DescriptionVi = "Giải nén miễn phí siêu nhẹ", DescriptionEn = "Free lightweight archive manager" },
            new AppInstallItem { Id = "winget_winrar", Name = "WinRAR", Category = "Tiện ích & Kỹ thuật", SourceType = InstallSourceType.Winget, WingetId = "RARLab.WinRAR", DescriptionVi = "Phần mềm nén & giải nén file .rar/.zip", DescriptionEn = "Classic archive utility" },
            new AppInstallItem { Id = "winget_vlc", Name = "VLC Media Player", Category = "Tiện ích & Kỹ thuật", SourceType = InstallSourceType.Winget, WingetId = "VideoLAN.VLC", DescriptionVi = "Trình phát video đa định dạng", DescriptionEn = "Universal media player" },
            new AppInstallItem { Id = "winget_klite", Name = "K-Lite Codec Pack Standard", Category = "Tiện ích & Kỹ thuật", SourceType = InstallSourceType.Winget, WingetId = "CodecGuide.K-LiteCodecPack.Standard", DescriptionVi = "Bộ giải mã video/audio đầy đủ kèm MPC-HC", DescriptionEn = "Complete video/audio codec pack" },
            new AppInstallItem { Id = "winget_everything", Name = "Everything Search", Category = "Tiện ích & Kỹ thuật", SourceType = InstallSourceType.Winget, WingetId = "voidtools.Everything", DescriptionVi = "Tìm kiếm file trên toàn bộ ổ cứng tức thì", DescriptionEn = "Instant local file search" },
            new AppInstallItem { Id = "winget_cpuz", Name = "CPU-Z", Category = "Tiện ích & Kỹ thuật", SourceType = InstallSourceType.Winget, WingetId = "CPUID.CPU-Z", DescriptionVi = "Kiểm tra chi tiết CPU, Mainboard, RAM", DescriptionEn = "Hardware CPU/RAM/Board inspector" },
            new AppInstallItem { Id = "winget_hwmonitor", Name = "HWMonitor", Category = "Tiện ích & Kỹ thuật", SourceType = InstallSourceType.Winget, WingetId = "CPUID.HWMonitor", DescriptionVi = "Theo dõi nhiệt độ CPU/GPU/Ổ cứng & điện áp", DescriptionEn = "Hardware temperature & voltage monitor" },
            new AppInstallItem { Id = "winget_crystaldisk", Name = "CrystalDiskInfo", Category = "Tiện ích & Kỹ thuật", SourceType = InstallSourceType.Winget, WingetId = "CrystalDewWorld.CrystalDiskInfo", DescriptionVi = "Kiểm tra sức khỏe S.M.A.R.T. SSD/HDD chi tiết", DescriptionEn = "Detailed S.M.A.R.T. disk health tool" },
            new AppInstallItem { Id = "winget_revo", Name = "Revo Uninstaller", Category = "Tiện ích & Kỹ thuật", SourceType = InstallSourceType.Winget, WingetId = "RevoUninstaller.RevoUninstaller", DescriptionVi = "Gỡ sạch phần mềm & dọn rác Registry còn sót", DescriptionEn = "Deep software uninstaller" }
        ];
    }

    public static List<AppInstallItem> ScanLocalFolder() =>
        new InstallerService().ScanLocal();

    public static (bool Success, string Message) InstallOfflineNetworkDrivers()
    {
        var res = new InstallerService().InstallOfflineNetworkDriversInternalAsync().GetAwaiter().GetResult();
        return (res.IsSuccessOrReboot, res.Message);
    }

    public static Task<OperationResult> InstallOfflineNetworkDriversAsync(
        IProgress<ProcessProgressUpdate>? progress = null,
        bool unattendedCliMode = false,
        CancellationToken ct = default) =>
        new InstallerService().InstallOfflineNetworkDriversInternalAsync(progress, unattendedCliMode, ct);

    public static (bool Success, string Message) InstallItem(AppInstallItem item)
    {
        var res = new InstallerService().InstallItemInternalAsync(item).GetAwaiter().GetResult();
        return (res.IsSuccessOrReboot, res.Message);
    }

    public static Task<OperationResult> InstallItemAsync(
        AppInstallItem item,
        IProgress<ProcessProgressUpdate>? progress = null,
        bool unattendedCliMode = false,
        CancellationToken ct = default) =>
        new InstallerService().InstallItemInternalAsync(item, progress, unattendedCliMode, ct);

    public List<AppInstallItem> ScanLocal()
    {
        var list = new List<AppInstallItem>();
        var baseDir = _env.GetAppBaseDirectory();
        var appsDir = Path.Combine(baseDir, "Apps");
        var driversDir = Path.Combine(baseDir, "Drivers");
        var netDriversDir = Path.Combine(driversDir, "Network");

        var manifest = LoadManifest(appsDir);

        if (Directory.Exists(appsDir))
        {
            foreach (var file in Directory.EnumerateFiles(appsDir, "*.*", SearchOption.AllDirectories)
                         .Where(f => f.EndsWith(".exe", StringComparison.OrdinalIgnoreCase) || f.EndsWith(".msi", StringComparison.OrdinalIgnoreCase)))
            {
                var fileName = Path.GetFileName(file);
                var isMsi = file.EndsWith(".msi", StringComparison.OrdinalIgnoreCase);
                var entry = FindManifestEntry(manifest, appsDir, file);

                bool hasKnownSilent;
                string args;
                if (entry is not null)
                {
                    hasKnownSilent = !entry.Interactive;
                    args = entry.SilentArgs;
                }
                else if (isMsi)
                {
                    hasKnownSilent = true;
                    args = "/qn /norestart";
                }
                else
                {
                    // Unknown .exe without manifest entry: NEVER guess /S; run interactively
                    hasKnownSilent = false;
                    args = string.Empty;
                }

                var modeLabel = hasKnownSilent ? args : "Interactive UI";
                list.Add(new AppInstallItem
                {
                    Id = $"local_app_{fileName}",
                    Name = Path.GetFileNameWithoutExtension(file),
                    Category = "Local USB (Apps)",
                    SourceType = InstallSourceType.LocalFile,
                    LocalPath = file,
                    SilentArgs = args,
                    HasKnownSilentArgs = hasKnownSilent,
                    DescriptionVi = $"Cài offline từ USB: {fileName} ({modeLabel})",
                    DescriptionEn = $"Offline USB installer: {fileName} ({modeLabel})"
                });
            }
        }

        if (Directory.Exists(netDriversDir))
        {
            var netInfCount = Directory.EnumerateFiles(netDriversDir, "*.inf", SearchOption.AllDirectories).Count();
            if (netInfCount > 0)
            {
                list.Add(new AppInstallItem
                {
                    Id = "local_drivers_network_inf",
                    Name = $"Driver Mạng Offline LAN + Wi-Fi ({netInfCount} gói .inf)",
                    Category = "Local USB (Network)",
                    SourceType = InstallSourceType.LocalDriverInf,
                    LocalPath = netDriversDir,
                    HasKnownSilentArgs = true,
                    DescriptionVi = "Nạp ngay Driver LAN & Wi-Fi offline khi máy mới cài Win chưa có mạng",
                    DescriptionEn = "Installs offline LAN & Wi-Fi .inf drivers"
                });
            }
        }

        if (Directory.Exists(driversDir))
        {
            var infCount = Directory.EnumerateFiles(driversDir, "*.inf", SearchOption.AllDirectories).Count();
            if (infCount > 0)
            {
                list.Add(new AppInstallItem
                {
                    Id = "local_drivers_inf_all",
                    Name = $"Tất cả Driver INF trong Drivers/ ({infCount} gói)",
                    Category = "Local USB (Drivers)",
                    SourceType = InstallSourceType.LocalDriverInf,
                    LocalPath = driversDir,
                    HasKnownSilentArgs = true,
                    DescriptionVi = "Tự động nạp toàn bộ driver .inf qua pnputil /add-driver /subdirs /install",
                    DescriptionEn = "Installs all .inf drivers in Drivers/ via pnputil"
                });
            }

            foreach (var file in Directory.EnumerateFiles(driversDir, "*.exe", SearchOption.AllDirectories))
            {
                var fileName = Path.GetFileName(file);
                var entry = FindManifestEntry(manifest, driversDir, file);
                bool hasKnownSilent = entry is not null && !entry.Interactive;
                string args = entry?.SilentArgs ?? string.Empty;

                list.Add(new AppInstallItem
                {
                    Id = $"local_drv_{fileName}",
                    Name = $"Driver: {Path.GetFileNameWithoutExtension(file)}",
                    Category = "Local USB (Drivers)",
                    SourceType = InstallSourceType.LocalFile,
                    LocalPath = file,
                    SilentArgs = args,
                    HasKnownSilentArgs = hasKnownSilent,
                    DescriptionVi = hasKnownSilent ? $"Bộ cài Driver offline: {fileName} ({args})" : $"Bộ cài Driver offline: {fileName} (Interactive UI)",
                    DescriptionEn = hasKnownSilent ? $"Offline Driver package: {fileName} ({args})" : $"Offline Driver package: {fileName} (Interactive UI)"
                });
            }
        }

        return list;
    }

    public async Task<OperationResult> InstallOfflineNetworkDriversInternalAsync(
        IProgress<ProcessProgressUpdate>? progress = null,
        bool unattendedCliMode = false,
        CancellationToken ct = default)
    {
        var baseDir = _env.GetAppBaseDirectory();
        var appsDir = Path.Combine(baseDir, "Apps");
        var netDir = Path.Combine(baseDir, "Drivers", "Network");
        var drvDir = Path.Combine(baseDir, "Drivers");

        var targetDir = Directory.Exists(netDir) && Directory.EnumerateFiles(netDir, "*.*", SearchOption.AllDirectories).Any()
            ? netDir
            : drvDir;

        if (!Directory.Exists(targetDir))
            return new OperationResult(ExecutionStatus.Failed, "Không tìm thấy thư mục Drivers\\Network\\ hoặc Drivers\\ cạnh file EXE.");

        var infFiles = Directory.EnumerateFiles(targetDir, "*.inf", SearchOption.AllDirectories).Any();
        var exeFiles = Directory.EnumerateFiles(targetDir, "*.exe", SearchOption.AllDirectories).ToList();

        if (!infFiles && exeFiles.Count == 0)
            return new OperationResult(ExecutionStatus.Failed, $"Thư mục {targetDir} đang trống. Hãy chép bộ Driver LAN/Wi-Fi (.inf hoặc bộ cài) vào Drivers\\Network\\ trên USB.");

        var manifest = LoadManifest(appsDir);
        var logs = new List<string>();
        var statuses = new List<ExecutionStatus>();
        bool anyLongRunning = false;
        int lastExitCode = 0;

        if (infFiles)
        {
            var res = await _commandRunner.RunAsync(
                new ProcessRunRequest(
                    "pnputil.exe",
                    $"/add-driver \"{targetDir}\\*.inf\" /subdirs /install",
                    TimeoutMs: null,
                    WorkingDirectory: targetDir),
                progress,
                ct).ConfigureAwait(false);

            if (res.WasLongRunning) anyLongRunning = true;
            lastExitCode = res.ExitCode;
            var st = res.ToExecutionStatus();
            statuses.Add(st);
            var errText = string.IsNullOrWhiteSpace(res.Error) ? string.Empty : $" ({res.Error})";
            logs.Add($"pnputil INF exit {res.ExitCode}{errText}".Trim());
        }

        foreach (var exe in exeFiles)
        {
            var entry = FindManifestEntry(manifest, drvDir, exe) ?? FindManifestEntry(manifest, targetDir, exe);
            bool hasKnownSilent = entry is not null && !entry.Interactive;
            string silentArgs = entry?.SilentArgs ?? string.Empty;
            string? workingDir = Path.GetDirectoryName(exe);

            if (!hasKnownSilent && unattendedCliMode)
            {
                statuses.Add(ExecutionStatus.Skipped);
                logs.Add($"{Path.GetFileName(exe)} skipped (interactive in CLI mode)");
                continue;
            }

            var req = hasKnownSilent
                ? new ProcessRunRequest(exe, silentArgs, TimeoutMs: null, UseShellExecute: false, CreateNoWindow: true, WorkingDirectory: workingDir)
                : new ProcessRunRequest(exe, silentArgs, TimeoutMs: null, UseShellExecute: true, CreateNoWindow: false, WorkingDirectory: workingDir);

            var res = await _commandRunner.RunAsync(req, progress, ct).ConfigureAwait(false);
            if (res.WasLongRunning) anyLongRunning = true;
            lastExitCode = res.ExitCode;
            statuses.Add(res.ToExecutionStatus());
            logs.Add($"{Path.GetFileName(exe)} exit {res.ExitCode}");
        }

        var finalStatus = statuses.Contains(ExecutionStatus.Failed)
            ? ExecutionStatus.Failed
            : statuses.Contains(ExecutionStatus.Cancelled)
                ? ExecutionStatus.Cancelled
                : statuses.Contains(ExecutionStatus.RebootRequired)
                    ? ExecutionStatus.RebootRequired
                    : statuses.Count > 0 && statuses.All(s => s == ExecutionStatus.Skipped)
                        ? ExecutionStatus.Skipped
                        : ExecutionStatus.Success;

        return new OperationResult(
            finalStatus,
            string.Join(" | ", logs),
            finalStatus == ExecutionStatus.RebootRequired ? 3010 : (finalStatus == ExecutionStatus.Failed ? lastExitCode : 0),
            anyLongRunning);
    }

    public async Task<OperationResult> InstallItemInternalAsync(
        AppInstallItem item,
        IProgress<ProcessProgressUpdate>? progress = null,
        bool unattendedCliMode = false,
        CancellationToken ct = default)
    {
        OperationResult result;

        switch (item.SourceType)
        {
            case InstallSourceType.LocalDriverInf:
            {
                if (string.IsNullOrWhiteSpace(item.LocalPath))
                {
                    result = new OperationResult(ExecutionStatus.Failed, "Missing driver folder path.", -1);
                    break;
                }

                var res = await _commandRunner.RunAsync(
                    new ProcessRunRequest(
                        "pnputil.exe",
                        $"/add-driver \"{item.LocalPath}\\*.inf\" /subdirs /install",
                        TimeoutMs: null,
                        WorkingDirectory: item.LocalPath),
                    progress,
                    ct).ConfigureAwait(false);

                var status = res.ToExecutionStatus();
                result = new OperationResult(
                    status,
                    status switch
                    {
                        ExecutionStatus.Success => "Drivers installed successfully.",
                        ExecutionStatus.RebootRequired => "Drivers installed (reboot required).",
                        ExecutionStatus.Cancelled => "Driver installation cancelled.",
                        _ => $"pnputil exit {res.ExitCode}: {res.Error} {res.Output}".Trim()
                    },
                    res.ExitCode,
                    res.WasLongRunning);
                break;
            }

            case InstallSourceType.LocalFile when !string.IsNullOrWhiteSpace(item.LocalPath):
            {
                var workingDir = Path.GetDirectoryName(item.LocalPath);
                if (item.LocalPath.EndsWith(".msi", StringComparison.OrdinalIgnoreCase))
                {
                    var msiArgs = string.IsNullOrWhiteSpace(item.SilentArgs) ? "/qn /norestart" : item.SilentArgs;
                    var res = await _commandRunner.RunAsync(
                        new ProcessRunRequest(
                            "msiexec.exe",
                            $"/i \"{item.LocalPath}\" {msiArgs}",
                            TimeoutMs: null,
                            UseShellExecute: false,
                            CreateNoWindow: true,
                            WorkingDirectory: workingDir),
                        progress,
                        ct).ConfigureAwait(false);

                    var status = res.ToExecutionStatus();
                    result = new OperationResult(
                        status,
                        status switch
                        {
                            ExecutionStatus.Success => "Installed (MSI).",
                            ExecutionStatus.RebootRequired => "Installed (MSI, reboot required).",
                            ExecutionStatus.Cancelled => "MSI installation cancelled.",
                            _ => $"MSI exit {res.ExitCode}: {res.Error}".Trim()
                        },
                        res.ExitCode,
                        res.WasLongRunning);
                }
                else
                {
                    if (!item.HasKnownSilentArgs && unattendedCliMode)
                    {
                        result = new OperationResult(
                            ExecutionStatus.Skipped,
                            $"Skipped interactive installer '{item.Name}' in unattended CLI mode.");
                        break;
                    }

                    var req = item.HasKnownSilentArgs
                        ? new ProcessRunRequest(
                            item.LocalPath,
                            item.SilentArgs,
                            TimeoutMs: null,
                            UseShellExecute: false,
                            CreateNoWindow: true,
                            WorkingDirectory: workingDir)
                        : new ProcessRunRequest(
                            item.LocalPath,
                            item.SilentArgs,
                            TimeoutMs: null,
                            UseShellExecute: true,
                            CreateNoWindow: false,
                            WorkingDirectory: workingDir);

                    var res = await _commandRunner.RunAsync(req, progress, ct).ConfigureAwait(false);
                    var status = res.ToExecutionStatus();
                    result = new OperationResult(
                        status,
                        status switch
                        {
                            ExecutionStatus.Success => item.HasKnownSilentArgs ? "Installed (EXE)." : "Installed (Interactive EXE).",
                            ExecutionStatus.RebootRequired => "Installed (EXE, reboot required).",
                            ExecutionStatus.Cancelled => "EXE installation cancelled.",
                            _ => $"EXE exit {res.ExitCode}: {res.Error}".Trim()
                        },
                        res.ExitCode,
                        res.WasLongRunning);
                }
                break;
            }

            case InstallSourceType.Winget when !string.IsNullOrWhiteSpace(item.WingetId):
            {
                var res = await _commandRunner.RunAsync(
                    new ProcessRunRequest(
                        "winget.exe",
                        $"install --id {item.WingetId} --exact --silent --accept-package-agreements --accept-source-agreements",
                        TimeoutMs: null),
                    progress,
                    ct).ConfigureAwait(false);

                var status = res.ToExecutionStatus();
                result = new OperationResult(
                    status,
                    status switch
                    {
                        ExecutionStatus.Success => "Installed via Winget.",
                        ExecutionStatus.RebootRequired => "Installed via Winget (reboot required).",
                        ExecutionStatus.Cancelled => "Winget installation cancelled.",
                        _ => $"Winget exit {res.ExitCode}: {res.Error} {res.Output}".Trim()
                    },
                    res.ExitCode,
                    res.WasLongRunning);
                break;
            }

            default:
                result = new OperationResult(ExecutionStatus.Failed, "Unsupported install source.", -1);
                break;
        }

        ApplyStatusToItem(item, result);
        return result;
    }

    private static void ApplyStatusToItem(AppInstallItem item, OperationResult result)
    {
        item.LastStatus = result.Status;
        item.StatusMessage = result.Message;
        item.Status = result.Status switch
        {
            ExecutionStatus.Success => "Installed",
            ExecutionStatus.RebootRequired => "Reboot Required",
            ExecutionStatus.Skipped => "Skipped",
            ExecutionStatus.Cancelled => "Cancelled",
            _ => "Failed"
        };
    }

    private static Dictionary<string, ManifestEntry> LoadManifest(string appsDir)
    {
        var map = new Dictionary<string, ManifestEntry>(StringComparer.OrdinalIgnoreCase);
        var manifestPath = Path.Combine(appsDir, "apps_manifest.json");
        if (!File.Exists(manifestPath))
            return map;

        try
        {
            var json = File.ReadAllText(manifestPath);
            using var doc = JsonDocument.Parse(json);
            if (doc.RootElement.ValueKind != JsonValueKind.Object)
                return map;

            foreach (var prop in doc.RootElement.EnumerateObject())
            {
                var key = NormalizeManifestKey(prop.Name);
                if (string.IsNullOrWhiteSpace(key)) continue;

                if (prop.Value.ValueKind == JsonValueKind.String)
                {
                    var args = prop.Value.GetString() ?? string.Empty;
                    map[key] = new ManifestEntry(args, Interactive: false);
                }
                else if (prop.Value.ValueKind == JsonValueKind.Object)
                {
                    string args = string.Empty;
                    bool interactive = false;

                    foreach (var child in prop.Value.EnumerateObject())
                    {
                        if (string.Equals(child.Name, "silentArgs", StringComparison.OrdinalIgnoreCase) &&
                            child.Value.ValueKind == JsonValueKind.String)
                        {
                            args = child.Value.GetString() ?? string.Empty;
                        }
                        else if (string.Equals(child.Name, "interactive", StringComparison.OrdinalIgnoreCase) &&
                                 child.Value.ValueKind is JsonValueKind.True or JsonValueKind.False)
                        {
                            interactive = child.Value.GetBoolean();
                        }
                    }

                    map[key] = new ManifestEntry(args, interactive);
                }
            }
        }
        catch
        {
            // Ignore invalid manifest JSON
        }

        return map;
    }

    private static ManifestEntry? FindManifestEntry(
        Dictionary<string, ManifestEntry> manifest,
        string rootDir,
        string fullFilePath)
    {
        if (manifest.Count == 0) return null;

        try
        {
            var rel = NormalizeManifestKey(Path.GetRelativePath(rootDir, fullFilePath));
            if (manifest.TryGetValue(rel, out var byRel))
                return byRel;
        }
        catch
        {
            // Ignore invalid relative path
        }

        var fileName = Path.GetFileName(fullFilePath);
        return manifest.TryGetValue(fileName, out var byName) ? byName : null;
    }

    private static string NormalizeManifestKey(string key) =>
        key.Trim().Replace('\\', '/').TrimStart('/');
}
