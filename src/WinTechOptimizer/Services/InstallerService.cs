using System.IO;
using System.Text.Json;
using WinTechOptimizer.Models;

namespace WinTechOptimizer.Services;

public static class InstallerService
{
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

    public static List<AppInstallItem> ScanLocalFolder()
    {
        var list = new List<AppInstallItem>();
        var baseDir = AppContext.BaseDirectory;
        var appsDir = Path.Combine(baseDir, "Apps");
        var driversDir = Path.Combine(baseDir, "Drivers");
        var netDriversDir = Path.Combine(driversDir, "Network");

        Dictionary<string, string> customArgs = [];
        var manifestPath = Path.Combine(appsDir, "apps_manifest.json");
        if (File.Exists(manifestPath))
        {
            try
            {
                var json = File.ReadAllText(manifestPath);
                customArgs = JsonSerializer.Deserialize<Dictionary<string, string>>(json) ?? [];
            }
            catch { }
        }

        if (Directory.Exists(appsDir))
        {
            foreach (var file in Directory.EnumerateFiles(appsDir, "*.*", SearchOption.AllDirectories)
                         .Where(f => f.EndsWith(".exe", StringComparison.OrdinalIgnoreCase) || f.EndsWith(".msi", StringComparison.OrdinalIgnoreCase)))
            {
                var fileName = Path.GetFileName(file);
                var isMsi = file.EndsWith(".msi", StringComparison.OrdinalIgnoreCase);
                var args = customArgs.TryGetValue(fileName, out var cArgs)
                    ? cArgs
                    : (isMsi ? "/qn /norestart" : "/S");

                list.Add(new AppInstallItem
                {
                    Id = $"local_app_{fileName}",
                    Name = Path.GetFileNameWithoutExtension(file),
                    Category = "Local USB (Apps)",
                    SourceType = InstallSourceType.LocalFile,
                    LocalPath = file,
                    SilentArgs = args,
                    DescriptionVi = $"Cài offline từ USB: {fileName} ({args})",
                    DescriptionEn = $"Offline USB installer: {fileName} ({args})"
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
                    DescriptionVi = "Tự động nạp toàn bộ driver .inf qua pnputil /add-driver /subdirs /install",
                    DescriptionEn = "Installs all .inf drivers in Drivers/ via pnputil"
                });
            }

            foreach (var file in Directory.EnumerateFiles(driversDir, "*.exe", SearchOption.AllDirectories))
            {
                var fileName = Path.GetFileName(file);
                list.Add(new AppInstallItem
                {
                    Id = $"local_drv_{fileName}",
                    Name = $"Driver: {Path.GetFileNameWithoutExtension(file)}",
                    Category = "Local USB (Drivers)",
                    SourceType = InstallSourceType.LocalFile,
                    LocalPath = file,
                    SilentArgs = "/S",
                    DescriptionVi = $"Bộ cài Driver offline: {fileName}",
                    DescriptionEn = $"Offline Driver package: {fileName}"
                });
            }
        }

        return list;
    }

    public static (bool Success, string Message) InstallOfflineNetworkDrivers()
    {
        var baseDir = AppContext.BaseDirectory;
        var netDir = Path.Combine(baseDir, "Drivers", "Network");
        var drvDir = Path.Combine(baseDir, "Drivers");
        var targetDir = Directory.Exists(netDir) && Directory.EnumerateFiles(netDir, "*.*", SearchOption.AllDirectories).Any()
            ? netDir
            : drvDir;

        if (!Directory.Exists(targetDir))
            return (false, "Không tìm thấy thư mục Drivers\\Network\\ hoặc Drivers\\ cạnh file EXE.");

        var infFiles = Directory.EnumerateFiles(targetDir, "*.inf", SearchOption.AllDirectories).Any();
        var exeFiles = Directory.EnumerateFiles(targetDir, "*.exe", SearchOption.AllDirectories).ToList();

        if (!infFiles && exeFiles.Count == 0)
            return (false, $"Thư mục {targetDir} đang trống. Hãy chép bộ Driver LAN/Wi-Fi (.inf hoặc 3DPNet.exe) vào Drivers\\Network\\ trên USB.");

        var logs = new List<string>();
        if (infFiles)
        {
            var (code, _, err) = SystemCommandHelper.RunProcess("pnputil.exe", $"/add-driver \"{targetDir}\\*.inf\" /subdirs /install", 300_000);
            logs.Add($"pnputil INF exit {code} {err}".Trim());
        }
        foreach (var exe in exeFiles)
        {
            var (code, _, _) = SystemCommandHelper.RunProcess(exe, "/S", 300_000);
            logs.Add($"{Path.GetFileName(exe)} exit {code}");
        }
        return (true, string.Join(" | ", logs));
    }

    public static (bool Success, string Message) InstallItem(AppInstallItem item)
    {
        switch (item.SourceType)
        {
            case InstallSourceType.LocalDriverInf:
            {
                var (code, output, err) = SystemCommandHelper.RunProcess("pnputil.exe", $"/add-driver \"{item.LocalPath}\\*.inf\" /subdirs /install", 300_000);
                return code == 0 || code == 3010
                    ? (true, "Drivers installed successfully.")
                    : (false, $"pnputil exit {code}: {err} {output}");
            }
            case InstallSourceType.LocalFile when !string.IsNullOrWhiteSpace(item.LocalPath):
            {
                if (item.LocalPath.EndsWith(".msi", StringComparison.OrdinalIgnoreCase))
                {
                    var (code, _, err) = SystemCommandHelper.RunProcess("msiexec.exe", $"/i \"{item.LocalPath}\" {item.SilentArgs}", 300_000);
                    return code == 0 || code == 3010 ? (true, "Installed (MSI).") : (false, $"MSI exit {code}: {err}");
                }
                else
                {
                    var (code, _, err) = SystemCommandHelper.RunProcess(item.LocalPath, item.SilentArgs, 300_000);
                    return code == 0 || code == 3010 ? (true, "Installed (EXE).") : (false, $"EXE exit {code}: {err}");
                }
            }
            case InstallSourceType.Winget when !string.IsNullOrWhiteSpace(item.WingetId):
            {
                var (code, output, err) = SystemCommandHelper.RunProcess(
                    "winget.exe",
                    $"install --id {item.WingetId} --exact --silent --accept-package-agreements --accept-source-agreements",
                    300_000);
                return code == 0 ? (true, "Installed via Winget.") : (false, $"Winget exit {code}: {err} {output}");
            }
            default:
                return (false, "Unsupported install source.");
        }
    }
}
