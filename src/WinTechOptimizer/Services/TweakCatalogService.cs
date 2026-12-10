using Microsoft.Win32;
using WinTechOptimizer.Models;

namespace WinTechOptimizer.Services;

public static class TweakCatalogService
{
    private static readonly PresetProfile[] AllPresets = [PresetProfile.OfficeSafe, PresetProfile.GamingPerformance, PresetProfile.MaximumLite];
    private static readonly PresetProfile[] GamingAndMax = [PresetProfile.GamingPerformance, PresetProfile.MaximumLite];
    private static readonly PresetProfile[] MaxOnly = [PresetProfile.MaximumLite];

    public static List<TweakItem> BuildCatalog()
    {
        return
        [
            // ==================== 1. BLOATWARE & APPX (8) ====================
            new TweakItem
            {
                Id = "bloat_onedrive",
                Category = TweakCategory.Bloatware,
                Risk = TweakRisk.Moderate,
                Presets = AllPresets,
                TitleVi = "Tắt & Gỡ cài đặt OneDrive",
                TitleEn = "Disable & Uninstall OneDrive",
                DescriptionVi = "Chặn OneDrive chạy ngầm qua Policy và gỡ cài đặt OneDriveSetup khỏi hệ thống.",
                DescriptionEn = "Blocks OneDrive sync via Policy and uninstalls OneDriveSetup.",
                WarningVi = "LƯU Ý TRẢI NGHIỆM: Nếu khách hàng đang dùng OneDrive đồng bộ Desktop/Documents, dữ liệu sẽ ngừng đồng bộ lên mây.",
                WarningEn = "UX NOTE: Stops OneDrive cloud sync for Desktop/Documents if the user relies on OneDrive.",
                CheckIsApplied = () => SystemCommandHelper.GetRegDword(RegistryHive.LocalMachine, @"SOFTWARE\Policies\Microsoft\Windows\OneDrive", "DisableFileSyncNGSC") == 1,
                ApplyAction = () =>
                {
                    SystemCommandHelper.SetRegDword(RegistryHive.LocalMachine, @"SOFTWARE\Policies\Microsoft\Windows\OneDrive", "DisableFileSyncNGSC", 1);
                    SystemCommandHelper.RunPowerShell(@"
Stop-Process -Name OneDrive -Force -ErrorAction SilentlyContinue
$setup64 = ""$env:SystemRoot\System32\OneDriveSetup.exe""
$setup32 = ""$env:SystemRoot\SysWOW64\OneDriveSetup.exe""
if (Test-Path $setup32) { Start-Process $setup32 '/uninstall' -Wait -NoNewWindow }
elseif (Test-Path $setup64) { Start-Process $setup64 '/uninstall' -Wait -NoNewWindow }
", 60_000);
                },
                RevertAction = () =>
                {
                    SystemCommandHelper.DeleteRegValue(RegistryHive.LocalMachine, @"SOFTWARE\Policies\Microsoft\Windows\OneDrive", "DisableFileSyncNGSC");
                    SystemCommandHelper.RunPowerShell(@"
$setup64 = ""$env:SystemRoot\System32\OneDriveSetup.exe""
$setup32 = ""$env:SystemRoot\SysWOW64\OneDriveSetup.exe""
if (Test-Path $setup32) { Start-Process $setup32 -NoNewWindow }
elseif (Test-Path $setup64) { Start-Process $setup64 -NoNewWindow }
", 30_000);
                }
            },
            new TweakItem
            {
                Id = "bloat_cortana",
                Category = TweakCategory.Bloatware,
                Risk = TweakRisk.Safe,
                Presets = AllPresets,
                TitleVi = "Tắt & Gỡ Cortana",
                TitleEn = "Disable & Remove Cortana",
                DescriptionVi = "Vô hiệu hóa Cortana qua Group Policy và gỡ gói AppX Cortana.",
                DescriptionEn = "Disables Cortana via Policy and removes the Cortana AppX package.",
                CheckIsApplied = () => SystemCommandHelper.GetRegDword(RegistryHive.LocalMachine, @"SOFTWARE\Policies\Microsoft\Windows\Windows Search", "AllowCortana") == 0,
                ApplyAction = () =>
                {
                    SystemCommandHelper.SetRegDword(RegistryHive.LocalMachine, @"SOFTWARE\Policies\Microsoft\Windows\Windows Search", "AllowCortana", 0);
                    SystemCommandHelper.RemoveAppxPackage("Microsoft.549981C3F5F10");
                },
                RevertAction = () => SystemCommandHelper.DeleteRegValue(RegistryHive.LocalMachine, @"SOFTWARE\Policies\Microsoft\Windows\Windows Search", "AllowCortana")
            },
            new TweakItem
            {
                Id = "bloat_copilot",
                Category = TweakCategory.Bloatware,
                Risk = TweakRisk.Safe,
                Presets = AllPresets,
                TitleVi = "Tắt Windows Copilot",
                TitleEn = "Disable Windows Copilot",
                DescriptionVi = "Tắt hoàn toàn Windows Copilot và ẩn nút Copilot trên Taskbar.",
                DescriptionEn = "Turns off Windows Copilot via policy and hides the Taskbar button.",
                CheckIsApplied = () => SystemCommandHelper.GetRegDword(RegistryHive.CurrentUser, @"Software\Policies\Microsoft\Windows\WindowsCopilot", "TurnOffWindowsCopilot") == 1,
                ApplyAction = () =>
                {
                    SystemCommandHelper.SetRegDword(RegistryHive.CurrentUser, @"Software\Policies\Microsoft\Windows\WindowsCopilot", "TurnOffWindowsCopilot", 1);
                    SystemCommandHelper.SetRegDword(RegistryHive.LocalMachine, @"SOFTWARE\Policies\Microsoft\Windows\WindowsCopilot", "TurnOffWindowsCopilot", 1);
                    SystemCommandHelper.SetRegDword(RegistryHive.CurrentUser, @"Software\Microsoft\Windows\CurrentVersion\Explorer\Advanced", "ShowCopilotButton", 0);
                },
                RevertAction = () =>
                {
                    SystemCommandHelper.DeleteRegValue(RegistryHive.CurrentUser, @"Software\Policies\Microsoft\Windows\WindowsCopilot", "TurnOffWindowsCopilot");
                    SystemCommandHelper.DeleteRegValue(RegistryHive.LocalMachine, @"SOFTWARE\Policies\Microsoft\Windows\WindowsCopilot", "TurnOffWindowsCopilot");
                    SystemCommandHelper.SetRegDword(RegistryHive.CurrentUser, @"Software\Microsoft\Windows\CurrentVersion\Explorer\Advanced", "ShowCopilotButton", 1);
                }
            },
            new TweakItem
            {
                Id = "bloat_widgets",
                Category = TweakCategory.Bloatware,
                Risk = TweakRisk.Safe,
                Presets = AllPresets,
                TitleVi = "Tắt Widgets / News & Interests",
                TitleEn = "Disable Widgets / News & Interests",
                DescriptionVi = "Tắt bảng Widgets (Win 11) và News & Interests (Win 10) để tiết kiệm RAM.",
                DescriptionEn = "Disables Windows 11 Widgets and Windows 10 News & Interests.",
                CheckIsApplied = () => SystemCommandHelper.GetRegDword(RegistryHive.LocalMachine, @"SOFTWARE\Policies\Microsoft\Dsh", "AllowNewsAndInterests") == 0,
                ApplyAction = () =>
                {
                    SystemCommandHelper.SetRegDword(RegistryHive.LocalMachine, @"SOFTWARE\Policies\Microsoft\Dsh", "AllowNewsAndInterests", 0);
                    SystemCommandHelper.SetRegDword(RegistryHive.CurrentUser, @"Software\Microsoft\Windows\CurrentVersion\Explorer\Advanced", "TaskbarDa", 0);
                },
                RevertAction = () =>
                {
                    SystemCommandHelper.DeleteRegValue(RegistryHive.LocalMachine, @"SOFTWARE\Policies\Microsoft\Dsh", "AllowNewsAndInterests");
                    SystemCommandHelper.SetRegDword(RegistryHive.CurrentUser, @"Software\Microsoft\Windows\CurrentVersion\Explorer\Advanced", "TaskbarDa", 1);
                }
            },
            new TweakItem
            {
                Id = "bloat_xbox_apps",
                Category = TweakCategory.Bloatware,
                Risk = TweakRisk.Moderate,
                Presets = MaxOnly,
                TitleVi = "Gỡ các ứng dụng Xbox mặc định",
                TitleEn = "Remove Default Xbox Apps",
                DescriptionVi = "Gỡ Xbox App, Xbox Gaming Overlay, Identity Provider (không dùng nếu không chơi Game Pass).",
                DescriptionEn = "Removes Xbox App, Gaming Overlay, and Identity Provider.",
                CheckIsApplied = () => !SystemCommandHelper.IsAppxInstalled("Microsoft.XboxApp") && !SystemCommandHelper.IsAppxInstalled("Microsoft.XboxGamingOverlay"),
                ApplyAction = () =>
                {
                    SystemCommandHelper.RemoveAppxPackage("Microsoft.XboxApp");
                    SystemCommandHelper.RemoveAppxPackage("Microsoft.XboxGamingOverlay");
                    SystemCommandHelper.RemoveAppxPackage("Microsoft.XboxIdentityProvider");
                    SystemCommandHelper.RemoveAppxPackage("Microsoft.XboxSpeechToTextOverlay");
                },
                RevertAction = () => SystemCommandHelper.RunPowerShell("winget install --id 9MV0B5HZVK9Z --accept-package-agreements --accept-source-agreements --silent", 60_000)
            },
            new TweakItem
            {
                Id = "bloat_bing_apps",
                Category = TweakCategory.Bloatware,
                Risk = TweakRisk.Safe,
                Presets = AllPresets,
                TitleVi = "Gỡ Bing Weather, News, Sports, Finance",
                TitleEn = "Remove Bing Weather, News, Sports, Finance",
                DescriptionVi = "Gỡ bộ ứng dụng tin tức/thời tiết Bing cài sẵn ít sử dụng.",
                DescriptionEn = "Removes preinstalled Bing Weather, News, Sports, and Finance apps.",
                CheckIsApplied = () => !SystemCommandHelper.IsAppxInstalled("Microsoft.BingWeather") && !SystemCommandHelper.IsAppxInstalled("Microsoft.BingNews"),
                ApplyAction = () =>
                {
                    SystemCommandHelper.RemoveAppxPackage("Microsoft.BingWeather");
                    SystemCommandHelper.RemoveAppxPackage("Microsoft.BingNews");
                    SystemCommandHelper.RemoveAppxPackage("Microsoft.BingSports");
                    SystemCommandHelper.RemoveAppxPackage("Microsoft.BingFinance");
                },
                RevertAction = () => SystemCommandHelper.RunPowerShell("winget install --id 9WZDNCRFJ3Q2 --accept-package-agreements --accept-source-agreements --silent", 60_000)
            },
            new TweakItem
            {
                Id = "bloat_3d_clipchamp",
                Category = TweakCategory.Bloatware,
                Risk = TweakRisk.Safe,
                Presets = AllPresets,
                TitleVi = "Gỡ 3D Viewer, Paint 3D, Mixed Reality & Clipchamp",
                TitleEn = "Remove 3D Viewer, Paint 3D, Mixed Reality & Clipchamp",
                DescriptionVi = "Giải phóng dung lượng ổ C bằng cách gỡ các app đồ họa/video ít dùng mặc định.",
                DescriptionEn = "Frees disk space by removing 3D Viewer, Paint 3D, Mixed Reality Portal, and Clipchamp.",
                CheckIsApplied = () => !SystemCommandHelper.IsAppxInstalled("Microsoft.Microsoft3DViewer") && !SystemCommandHelper.IsAppxInstalled("Clipchamp.Clipchamp"),
                ApplyAction = () =>
                {
                    SystemCommandHelper.RemoveAppxPackage("Microsoft.Microsoft3DViewer");
                    SystemCommandHelper.RemoveAppxPackage("Microsoft.MSPaint");
                    SystemCommandHelper.RemoveAppxPackage("Microsoft.MixedReality.Portal");
                    SystemCommandHelper.RemoveAppxPackage("Clipchamp.Clipchamp");
                },
                RevertAction = () => { /* Reinstallable from Microsoft Store if needed */ }
            },
            new TweakItem
            {
                Id = "bloat_officehub_solitaire",
                Category = TweakCategory.Bloatware,
                Risk = TweakRisk.Safe,
                Presets = AllPresets,
                TitleVi = "Gỡ Office Hub, Solitaire, Skype, GetHelp & Tips",
                TitleEn = "Remove Office Hub, Solitaire, Skype, GetHelp & Tips",
                DescriptionVi = "Gỡ các app quảng cáo/tiện ích thừa như GetHelp, Tips, Solitaire, Skype, Microsoft365 Hub.",
                DescriptionEn = "Removes Office Hub, Solitaire Collection, Skype, GetHelp, and Windows Tips.",
                CheckIsApplied = () => !SystemCommandHelper.IsAppxInstalled("Microsoft.MicrosoftSolitaireCollection") && !SystemCommandHelper.IsAppxInstalled("Microsoft.Getstarted"),
                ApplyAction = () =>
                {
                    SystemCommandHelper.RemoveAppxPackage("Microsoft.MicrosoftOfficeHub");
                    SystemCommandHelper.RemoveAppxPackage("Microsoft.MicrosoftSolitaireCollection");
                    SystemCommandHelper.RemoveAppxPackage("Microsoft.SkypeApp");
                    SystemCommandHelper.RemoveAppxPackage("Microsoft.GetHelp");
                    SystemCommandHelper.RemoveAppxPackage("Microsoft.Getstarted");
                },
                RevertAction = () => { }
            },

            // ==================== 2. TELEMETRY & ADS (8) ====================
            new TweakItem
            {
                Id = "tele_allow_telemetry",
                Category = TweakCategory.TelemetryAndAds,
                Risk = TweakRisk.Safe,
                Presets = AllPresets,
                TitleVi = "Tắt thu thập dữ liệu chẩn đoán (Telemetry)",
                TitleEn = "Disable Windows Telemetry (Diagnostic Data)",
                DescriptionVi = "Đặt AllowTelemetry = 0 để hạn chế Windows gửi dữ liệu sử dụng về Microsoft.",
                DescriptionEn = "Sets AllowTelemetry to 0 to minimize diagnostic data collection.",
                CheckIsApplied = () => SystemCommandHelper.GetRegDword(RegistryHive.LocalMachine, @"SOFTWARE\Policies\Microsoft\Windows\DataCollection", "AllowTelemetry") == 0,
                ApplyAction = () =>
                {
                    SystemCommandHelper.SetRegDword(RegistryHive.LocalMachine, @"SOFTWARE\Policies\Microsoft\Windows\DataCollection", "AllowTelemetry", 0);
                    SystemCommandHelper.SetRegDword(RegistryHive.LocalMachine, @"SOFTWARE\Microsoft\Windows\CurrentVersion\Policies\DataCollection", "AllowTelemetry", 0);
                },
                RevertAction = () =>
                {
                    SystemCommandHelper.DeleteRegValue(RegistryHive.LocalMachine, @"SOFTWARE\Policies\Microsoft\Windows\DataCollection", "AllowTelemetry");
                    SystemCommandHelper.DeleteRegValue(RegistryHive.LocalMachine, @"SOFTWARE\Microsoft\Windows\CurrentVersion\Policies\DataCollection", "AllowTelemetry");
                }
            },
            new TweakItem
            {
                Id = "tele_advertising_id",
                Category = TweakCategory.TelemetryAndAds,
                Risk = TweakRisk.Safe,
                Presets = AllPresets,
                TitleVi = "Tắt Advertising ID (Quảng cáo cá nhân hóa)",
                TitleEn = "Disable Advertising ID",
                DescriptionVi = "Ngăn ứng dụng theo dõi ID quảng cáo trên máy.",
                DescriptionEn = "Prevents apps from using your Advertising ID for targeted ads.",
                CheckIsApplied = () => SystemCommandHelper.GetRegDword(RegistryHive.CurrentUser, @"Software\Microsoft\Windows\CurrentVersion\AdvertisingInfo", "Enabled") == 0,
                ApplyAction = () => SystemCommandHelper.SetRegDword(RegistryHive.CurrentUser, @"Software\Microsoft\Windows\CurrentVersion\AdvertisingInfo", "Enabled", 0),
                RevertAction = () => SystemCommandHelper.SetRegDword(RegistryHive.CurrentUser, @"Software\Microsoft\Windows\CurrentVersion\AdvertisingInfo", "Enabled", 1)
            },
            new TweakItem
            {
                Id = "tele_start_suggestions",
                Category = TweakCategory.TelemetryAndAds,
                Risk = TweakRisk.Safe,
                Presets = AllPresets,
                TitleVi = "Tắt gợi ý & quảng cáo trong Start Menu / Settings",
                TitleEn = "Disable Start Menu & Settings Suggestions/Ads",
                DescriptionVi = "Tắt các đề xuất app rác, quảng cáo trong Start Menu và Settings.",
                DescriptionEn = "Disables Start Menu app suggestions, tips, and Settings ads.",
                CheckIsApplied = () => SystemCommandHelper.GetRegDword(RegistryHive.CurrentUser, @"Software\Microsoft\Windows\CurrentVersion\ContentDeliveryManager", "SubscribedContent-338388Enabled") == 0,
                ApplyAction = () =>
                {
                    const string cdm = @"Software\Microsoft\Windows\CurrentVersion\ContentDeliveryManager";
                    SystemCommandHelper.SetRegDword(RegistryHive.CurrentUser, cdm, "SubscribedContent-338388Enabled", 0);
                    SystemCommandHelper.SetRegDword(RegistryHive.CurrentUser, cdm, "SubscribedContent-338389Enabled", 0);
                    SystemCommandHelper.SetRegDword(RegistryHive.CurrentUser, cdm, "SubscribedContent-353698Enabled", 0);
                    SystemCommandHelper.SetRegDword(RegistryHive.CurrentUser, cdm, "SystemPaneSuggestionsEnabled", 0);
                    SystemCommandHelper.SetRegDword(RegistryHive.CurrentUser, cdm, "SilentInstalledAppsEnabled", 0);
                },
                RevertAction = () =>
                {
                    const string cdm = @"Software\Microsoft\Windows\CurrentVersion\ContentDeliveryManager";
                    SystemCommandHelper.SetRegDword(RegistryHive.CurrentUser, cdm, "SubscribedContent-338388Enabled", 1);
                    SystemCommandHelper.SetRegDword(RegistryHive.CurrentUser, cdm, "SubscribedContent-338389Enabled", 1);
                    SystemCommandHelper.SetRegDword(RegistryHive.CurrentUser, cdm, "SystemPaneSuggestionsEnabled", 1);
                }
            },
            new TweakItem
            {
                Id = "tele_lockscreen_tips",
                Category = TweakCategory.TelemetryAndAds,
                Risk = TweakRisk.Safe,
                Presets = AllPresets,
                TitleVi = "Tắt mẹo & quảng cáo trên màn hình khóa",
                TitleEn = "Disable Lock Screen Tips & Ads",
                DescriptionVi = "Giữ màn hình khóa sạch sẽ, không hiện thông báo gợi ý.",
                DescriptionEn = "Removes fun facts, tips, and suggestions on the Lock Screen.",
                CheckIsApplied = () => SystemCommandHelper.GetRegDword(RegistryHive.CurrentUser, @"Software\Microsoft\Windows\CurrentVersion\ContentDeliveryManager", "RotatingLockScreenOverlayEnabled") == 0,
                ApplyAction = () =>
                {
                    const string cdm = @"Software\Microsoft\Windows\CurrentVersion\ContentDeliveryManager";
                    SystemCommandHelper.SetRegDword(RegistryHive.CurrentUser, cdm, "RotatingLockScreenOverlayEnabled", 0);
                    SystemCommandHelper.SetRegDword(RegistryHive.CurrentUser, cdm, "SubscribedContent-338387Enabled", 0);
                },
                RevertAction = () =>
                {
                    const string cdm = @"Software\Microsoft\Windows\CurrentVersion\ContentDeliveryManager";
                    SystemCommandHelper.SetRegDword(RegistryHive.CurrentUser, cdm, "RotatingLockScreenOverlayEnabled", 1);
                    SystemCommandHelper.SetRegDword(RegistryHive.CurrentUser, cdm, "SubscribedContent-338387Enabled", 1);
                }
            },
            new TweakItem
            {
                Id = "tele_tailored_experiences",
                Category = TweakCategory.TelemetryAndAds,
                Risk = TweakRisk.Safe,
                Presets = AllPresets,
                TitleVi = "Tắt Tailored Experiences (Trải nghiệm cá nhân hóa)",
                TitleEn = "Disable Tailored Experiences",
                DescriptionVi = "Ngăn Microsoft dùng dữ liệu chẩn đoán để hiển thị mẹo và đề xuất.",
                DescriptionEn = "Prevents Microsoft from using diagnostic data for personalized tips.",
                CheckIsApplied = () => SystemCommandHelper.GetRegDword(RegistryHive.CurrentUser, @"Software\Microsoft\Windows\CurrentVersion\Privacy", "TailoredExperiencesWithDiagnosticDataEnabled") == 0,
                ApplyAction = () => SystemCommandHelper.SetRegDword(RegistryHive.CurrentUser, @"Software\Microsoft\Windows\CurrentVersion\Privacy", "TailoredExperiencesWithDiagnosticDataEnabled", 0),
                RevertAction = () => SystemCommandHelper.SetRegDword(RegistryHive.CurrentUser, @"Software\Microsoft\Windows\CurrentVersion\Privacy", "TailoredExperiencesWithDiagnosticDataEnabled", 1)
            },
            new TweakItem
            {
                Id = "tele_activity_history",
                Category = TweakCategory.TelemetryAndAds,
                Risk = TweakRisk.Safe,
                Presets = AllPresets,
                TitleVi = "Tắt Activity History (Lịch sử hoạt động)",
                TitleEn = "Disable Activity History",
                DescriptionVi = "Không lưu và không đồng bộ lịch sử ứng dụng/web lên Microsoft.",
                DescriptionEn = "Disables Activity Feed collection and cloud upload.",
                CheckIsApplied = () => SystemCommandHelper.GetRegDword(RegistryHive.LocalMachine, @"SOFTWARE\Policies\Microsoft\Windows\System", "EnableActivityFeed") == 0,
                ApplyAction = () =>
                {
                    const string sys = @"SOFTWARE\Policies\Microsoft\Windows\System";
                    SystemCommandHelper.SetRegDword(RegistryHive.LocalMachine, sys, "EnableActivityFeed", 0);
                    SystemCommandHelper.SetRegDword(RegistryHive.LocalMachine, sys, "PublishUserActivities", 0);
                    SystemCommandHelper.SetRegDword(RegistryHive.LocalMachine, sys, "UploadUserActivities", 0);
                },
                RevertAction = () =>
                {
                    const string sys = @"SOFTWARE\Policies\Microsoft\Windows\System";
                    SystemCommandHelper.DeleteRegValue(RegistryHive.LocalMachine, sys, "EnableActivityFeed");
                    SystemCommandHelper.DeleteRegValue(RegistryHive.LocalMachine, sys, "PublishUserActivities");
                    SystemCommandHelper.DeleteRegValue(RegistryHive.LocalMachine, sys, "UploadUserActivities");
                }
            },
            new TweakItem
            {
                Id = "tele_bing_search",
                Category = TweakCategory.TelemetryAndAds,
                Risk = TweakRisk.Safe,
                Presets = AllPresets,
                TitleVi = "Tắt tìm kiếm Bing Web trong Start Menu",
                TitleEn = "Disable Bing Web Search in Start Menu",
                DescriptionVi = "Tìm kiếm trong Start chỉ tìm file/app trên máy, phản hồi cực nhanh.",
                DescriptionEn = "Disables Bing web results in Start Menu search for faster local search.",
                CheckIsApplied = () => SystemCommandHelper.GetRegDword(RegistryHive.CurrentUser, @"Software\Policies\Microsoft\Windows\Explorer", "DisableSearchBoxSuggestions") == 1,
                ApplyAction = () =>
                {
                    SystemCommandHelper.SetRegDword(RegistryHive.CurrentUser, @"Software\Policies\Microsoft\Windows\Explorer", "DisableSearchBoxSuggestions", 1);
                    SystemCommandHelper.SetRegDword(RegistryHive.CurrentUser, @"Software\Microsoft\Windows\CurrentVersion\Search", "BingSearchEnabled", 0);
                },
                RevertAction = () =>
                {
                    SystemCommandHelper.DeleteRegValue(RegistryHive.CurrentUser, @"Software\Policies\Microsoft\Windows\Explorer", "DisableSearchBoxSuggestions");
                    SystemCommandHelper.SetRegDword(RegistryHive.CurrentUser, @"Software\Microsoft\Windows\CurrentVersion\Search", "BingSearchEnabled", 1);
                }
            },
            new TweakItem
            {
                Id = "tele_feedback_siuf",
                Category = TweakCategory.TelemetryAndAds,
                Risk = TweakRisk.Safe,
                Presets = AllPresets,
                TitleVi = "Tắt thông báo hỏi đánh giá Windows (Feedback)",
                TitleEn = "Disable Windows Feedback Prompts",
                DescriptionVi = "Đặt tần suất hỏi phản hồi về Never.",
                DescriptionEn = "Sets Windows Feedback frequency to Never.",
                CheckIsApplied = () => SystemCommandHelper.GetRegDword(RegistryHive.CurrentUser, @"Software\Microsoft\Siuf\Rules", "NumberOfSIUFInPeriod") == 0,
                ApplyAction = () =>
                {
                    SystemCommandHelper.SetRegDword(RegistryHive.CurrentUser, @"Software\Microsoft\Siuf\Rules", "NumberOfSIUFInPeriod", 0);
                    SystemCommandHelper.SetRegDword(RegistryHive.CurrentUser, @"Software\Microsoft\Siuf\Rules", "PeriodInNanoSeconds", 0);
                },
                RevertAction = () => SystemCommandHelper.DeleteRegKeyTree(RegistryHive.CurrentUser, @"Software\Microsoft\Siuf\Rules")
            },

            // ==================== 3. SERVICES & TASKS (9) ====================
            new TweakItem
            {
                Id = "svc_diagtrack",
                Category = TweakCategory.ServicesAndTasks,
                Risk = TweakRisk.Safe,
                Presets = AllPresets,
                TitleVi = "Tắt dịch vụ DiagTrack (Telemetry Service)",
                TitleEn = "Disable DiagTrack Service",
                DescriptionVi = "Dừng và vô hiệu hóa Connected User Experiences and Telemetry.",
                DescriptionEn = "Stops and disables the Connected User Experiences and Telemetry service.",
                CheckIsApplied = () => SystemCommandHelper.IsServiceDisabled("DiagTrack"),
                ApplyAction = () => SystemCommandHelper.SetServiceStartup("DiagTrack", "disabled"),
                RevertAction = () => SystemCommandHelper.SetServiceStartup("DiagTrack", "auto")
            },
            new TweakItem
            {
                Id = "svc_dmwappush",
                Category = TweakCategory.ServicesAndTasks,
                Risk = TweakRisk.Safe,
                Presets = AllPresets,
                TitleVi = "Tắt dịch vụ dmwappushservice",
                TitleEn = "Disable dmwappushservice",
                DescriptionVi = "Tắt dịch vụ định tuyến tin nhắn WAP Push (thu thập dữ liệu nền).",
                DescriptionEn = "Disables the Device Management Wireless Application Protocol Push service.",
                CheckIsApplied = () => SystemCommandHelper.IsServiceDisabled("dmwappushservice"),
                ApplyAction = () => SystemCommandHelper.SetServiceStartup("dmwappushservice", "disabled"),
                RevertAction = () => SystemCommandHelper.SetServiceStartup("dmwappushservice", "demand", false)
            },
            new TweakItem
            {
                Id = "svc_sysmain",
                Category = TweakCategory.ServicesAndTasks,
                Risk = TweakRisk.Moderate,
                Presets = GamingAndMax,
                TitleVi = "Tắt SysMain (Superfetch) - Khuyên dùng cho SSD",
                TitleEn = "Disable SysMain (Superfetch) - Recommended for SSD",
                DescriptionVi = "Giảm đọc/ghi ổ đĩa nền và chiếm dụng RAM trên máy dùng SSD.",
                DescriptionEn = "Reduces background disk I/O and RAM preloading on SSD systems.",
                CheckIsApplied = () => SystemCommandHelper.IsServiceDisabled("SysMain"),
                ApplyAction = () => SystemCommandHelper.SetServiceStartup("SysMain", "disabled"),
                RevertAction = () => SystemCommandHelper.SetServiceStartup("SysMain", "auto")
            },
            new TweakItem
            {
                Id = "svc_wsearch",
                Category = TweakCategory.ServicesAndTasks,
                Risk = TweakRisk.Moderate,
                Presets = MaxOnly,
                TitleVi = "Tắt Windows Search Indexing (WSearch)",
                TitleEn = "Disable Windows Search Indexing (WSearch)",
                DescriptionVi = "Giảm tải CPU/Disk khi lập chỉ mục file nền (vẫn tìm được file nhưng chậm hơn chút).",
                DescriptionEn = "Disables background file indexing service to save CPU and disk I/O.",
                CheckIsApplied = () => SystemCommandHelper.IsServiceDisabled("WSearch"),
                ApplyAction = () => SystemCommandHelper.SetServiceStartup("WSearch", "disabled"),
                RevertAction = () => SystemCommandHelper.SetServiceStartup("WSearch", "auto")
            },
            new TweakItem
            {
                Id = "svc_maps",
                Category = TweakCategory.ServicesAndTasks,
                Risk = TweakRisk.Safe,
                Presets = AllPresets,
                TitleVi = "Tắt Downloaded Maps Manager (MapsBroker)",
                TitleEn = "Disable Downloaded Maps Manager (MapsBroker)",
                DescriptionVi = "Tắt dịch vụ tải bản đồ offline không cần thiết trên PC.",
                DescriptionEn = "Disables offline maps background manager service.",
                CheckIsApplied = () => SystemCommandHelper.IsServiceDisabled("MapsBroker"),
                ApplyAction = () => SystemCommandHelper.SetServiceStartup("MapsBroker", "disabled"),
                RevertAction = () => SystemCommandHelper.SetServiceStartup("MapsBroker", "demand", false)
            },
            new TweakItem
            {
                Id = "svc_fax_retail",
                Category = TweakCategory.ServicesAndTasks,
                Risk = TweakRisk.Safe,
                Presets = AllPresets,
                TitleVi = "Tắt dịch vụ Fax & Retail Demo",
                TitleEn = "Disable Fax & Retail Demo Services",
                DescriptionVi = "Vô hiệu hóa Fax và RetailDemo chạy nền thừa.",
                DescriptionEn = "Disables Fax and RetailDemo services.",
                CheckIsApplied = () => SystemCommandHelper.IsServiceDisabled("Fax") && SystemCommandHelper.IsServiceDisabled("RetailDemo"),
                ApplyAction = () =>
                {
                    SystemCommandHelper.SetServiceStartup("Fax", "disabled");
                    SystemCommandHelper.SetServiceStartup("RetailDemo", "disabled");
                },
                RevertAction = () =>
                {
                    SystemCommandHelper.SetServiceStartup("Fax", "demand", false);
                    SystemCommandHelper.SetServiceStartup("RetailDemo", "demand", false);
                }
            },
            new TweakItem
            {
                Id = "svc_xbox_net",
                Category = TweakCategory.ServicesAndTasks,
                Risk = TweakRisk.Moderate,
                Presets = MaxOnly,
                TitleVi = "Tắt toàn bộ Xbox Services (XblAuth, GameSave, NetApi)",
                TitleEn = "Disable Xbox Background Services",
                DescriptionVi = "Tắt 4 dịch vụ Xbox chạy nền nếu máy không dùng Xbox Game Pass.",
                DescriptionEn = "Disables XblAuthManager, XblGameSave, XboxNetApiSvc, and XboxGipSvc.",
                CheckIsApplied = () => SystemCommandHelper.IsServiceDisabled("XblAuthManager") && SystemCommandHelper.IsServiceDisabled("XboxNetApiSvc"),
                ApplyAction = () =>
                {
                    foreach (var s in new[] { "XblAuthManager", "XblGameSave", "XboxNetApiSvc", "XboxGipSvc" })
                        SystemCommandHelper.SetServiceStartup(s, "disabled");
                },
                RevertAction = () =>
                {
                    foreach (var s in new[] { "XblAuthManager", "XblGameSave", "XboxNetApiSvc", "XboxGipSvc" })
                        SystemCommandHelper.SetServiceStartup(s, "demand", false);
                }
            },
            new TweakItem
            {
                Id = "svc_wer",
                Category = TweakCategory.ServicesAndTasks,
                Risk = TweakRisk.Safe,
                Presets = AllPresets,
                TitleVi = "Tắt Windows Error Reporting (WerSvc)",
                TitleEn = "Disable Windows Error Reporting (WerSvc)",
                DescriptionVi = "Không thu thập và gửi báo cáo lỗi crash lên Microsoft.",
                DescriptionEn = "Disables Windows Error Reporting service and policy.",
                CheckIsApplied = () => SystemCommandHelper.IsServiceDisabled("WerSvc"),
                ApplyAction = () =>
                {
                    SystemCommandHelper.SetServiceStartup("WerSvc", "disabled");
                    SystemCommandHelper.SetRegDword(RegistryHive.LocalMachine, @"SOFTWARE\Policies\Microsoft\Windows\Windows Error Reporting", "Disabled", 1);
                },
                RevertAction = () =>
                {
                    SystemCommandHelper.SetServiceStartup("WerSvc", "demand", false);
                    SystemCommandHelper.DeleteRegValue(RegistryHive.LocalMachine, @"SOFTWARE\Policies\Microsoft\Windows\Windows Error Reporting", "Disabled");
                }
            },
            new TweakItem
            {
                Id = "task_ceip_compat",
                Category = TweakCategory.ServicesAndTasks,
                Risk = TweakRisk.Safe,
                Presets = AllPresets,
                TitleVi = "Tắt Scheduled Tasks thu thập dữ liệu (CEIP / Appraiser)",
                TitleEn = "Disable Telemetry Scheduled Tasks (CEIP / Appraiser)",
                DescriptionVi = "Tắt Consolidator, UsbCeip và Microsoft Compatibility Appraiser chạy ngầm.",
                DescriptionEn = "Disables Consolidator, UsbCeip, and Compatibility Appraiser tasks.",
                CheckIsApplied = () => SystemCommandHelper.IsScheduledTaskDisabled(@"\Microsoft\Windows\Customer Experience Improvement Program\Consolidator"),
                ApplyAction = () =>
                {
                    SystemCommandHelper.SetScheduledTaskEnabled(@"\Microsoft\Windows\Customer Experience Improvement Program\Consolidator", false);
                    SystemCommandHelper.SetScheduledTaskEnabled(@"\Microsoft\Windows\Customer Experience Improvement Program\UsbCeip", false);
                    SystemCommandHelper.SetScheduledTaskEnabled(@"\Microsoft\Windows\Application Experience\Microsoft Compatibility Appraiser", false);
                },
                RevertAction = () =>
                {
                    SystemCommandHelper.SetScheduledTaskEnabled(@"\Microsoft\Windows\Customer Experience Improvement Program\Consolidator", true);
                    SystemCommandHelper.SetScheduledTaskEnabled(@"\Microsoft\Windows\Customer Experience Improvement Program\UsbCeip", true);
                    SystemCommandHelper.SetScheduledTaskEnabled(@"\Microsoft\Windows\Application Experience\Microsoft Compatibility Appraiser", true);
                }
            },

            // ==================== 4. EXPLORER & UI (8) ====================
            new TweakItem
            {
                Id = "ui_win11_classic_menu",
                Category = TweakCategory.ExplorerAndUI,
                Risk = TweakRisk.Safe,
                Presets = AllPresets,
                TitleVi = "Bật Menu chuột phải cổ điển (Windows 10 cho Win 11)",
                TitleEn = "Restore Classic Context Menu (Win 11)",
                DescriptionVi = "Hiển thị đầy đủ menu chuột phải ngay lập tức không cần bấm Show more options.",
                DescriptionEn = "Restores the full classic Windows 10 right-click context menu on Windows 11.",
                CheckIsApplied = () => SystemCommandHelper.RegKeyExists(RegistryHive.CurrentUser, @"Software\Classes\CLSID\{86ca1aa0-34aa-4e8b-a509-50c905bae2a2}\InprocServer32"),
                ApplyAction = () =>
                {
                    SystemCommandHelper.SetRegString(RegistryHive.CurrentUser, @"Software\Classes\CLSID\{86ca1aa0-34aa-4e8b-a509-50c905bae2a2}\InprocServer32", "", "");
                },
                RevertAction = () => SystemCommandHelper.DeleteRegKeyTree(RegistryHive.CurrentUser, @"Software\Classes\CLSID\{86ca1aa0-34aa-4e8b-a509-50c905bae2a2}")
            },
            new TweakItem
            {
                Id = "ui_show_extensions",
                Category = TweakCategory.ExplorerAndUI,
                Risk = TweakRisk.Safe,
                Presets = AllPresets,
                TitleVi = "Hiện đuôi mở rộng của file (.exe, .txt, .jpg)",
                TitleEn = "Show File Name Extensions",
                DescriptionVi = "Luôn hiển thị phần mở rộng file trong File Explorer để dễ quản lý và tránh nhầm lẫn.",
                DescriptionEn = "Shows file extensions in File Explorer.",
                CheckIsApplied = () => SystemCommandHelper.GetRegDword(RegistryHive.CurrentUser, @"Software\Microsoft\Windows\CurrentVersion\Explorer\Advanced", "HideFileExt") == 0,
                ApplyAction = () => SystemCommandHelper.SetRegDword(RegistryHive.CurrentUser, @"Software\Microsoft\Windows\CurrentVersion\Explorer\Advanced", "HideFileExt", 0),
                RevertAction = () => SystemCommandHelper.SetRegDword(RegistryHive.CurrentUser, @"Software\Microsoft\Windows\CurrentVersion\Explorer\Advanced", "HideFileExt", 1)
            },
            new TweakItem
            {
                Id = "ui_show_hidden",
                Category = TweakCategory.ExplorerAndUI,
                Risk = TweakRisk.Safe,
                Presets = AllPresets,
                TitleVi = "Hiện file và thư mục ẩn",
                TitleEn = "Show Hidden Files & Folders",
                DescriptionVi = "Hiển thị các thư mục ẩn như AppData, ProgramData trong Explorer.",
                DescriptionEn = "Displays hidden files and folders in File Explorer.",
                CheckIsApplied = () => SystemCommandHelper.GetRegDword(RegistryHive.CurrentUser, @"Software\Microsoft\Windows\CurrentVersion\Explorer\Advanced", "Hidden") == 1,
                ApplyAction = () => SystemCommandHelper.SetRegDword(RegistryHive.CurrentUser, @"Software\Microsoft\Windows\CurrentVersion\Explorer\Advanced", "Hidden", 1),
                RevertAction = () => SystemCommandHelper.SetRegDword(RegistryHive.CurrentUser, @"Software\Microsoft\Windows\CurrentVersion\Explorer\Advanced", "Hidden", 2)
            },
            new TweakItem
            {
                Id = "ui_launch_thispc",
                Category = TweakCategory.ExplorerAndUI,
                Risk = TweakRisk.Safe,
                Presets = AllPresets,
                TitleVi = "Mở File Explorer thẳng vào 'This PC'",
                TitleEn = "Open File Explorer to 'This PC'",
                DescriptionVi = "Thay vì mở vào Home/Quick Access, Explorer sẽ mở thẳng vào danh sách ổ đĩa.",
                DescriptionEn = "Changes File Explorer default view from Home to This PC.",
                CheckIsApplied = () => SystemCommandHelper.GetRegDword(RegistryHive.CurrentUser, @"Software\Microsoft\Windows\CurrentVersion\Explorer\Advanced", "LaunchTo") == 1,
                ApplyAction = () => SystemCommandHelper.SetRegDword(RegistryHive.CurrentUser, @"Software\Microsoft\Windows\CurrentVersion\Explorer\Advanced", "LaunchTo", 1),
                RevertAction = () => SystemCommandHelper.SetRegDword(RegistryHive.CurrentUser, @"Software\Microsoft\Windows\CurrentVersion\Explorer\Advanced", "LaunchTo", 2)
            },
            new TweakItem
            {
                Id = "ui_disable_recent_docs",
                Category = TweakCategory.ExplorerAndUI,
                Risk = TweakRisk.Safe,
                Presets = AllPresets,
                TitleVi = "Ẩn file mở gần đây trong Quick Access",
                TitleEn = "Hide Recent Files & Frequent Folders",
                DescriptionVi = "Tắt hiển thị lịch sử file vừa mở và thư mục thường dùng trong Explorer.",
                DescriptionEn = "Disables showing recent files and frequent folders in Quick Access.",
                CheckIsApplied = () => SystemCommandHelper.GetRegDword(RegistryHive.CurrentUser, @"Software\Microsoft\Windows\CurrentVersion\Explorer", "ShowRecent") == 0,
                ApplyAction = () =>
                {
                    SystemCommandHelper.SetRegDword(RegistryHive.CurrentUser, @"Software\Microsoft\Windows\CurrentVersion\Explorer", "ShowRecent", 0);
                    SystemCommandHelper.SetRegDword(RegistryHive.CurrentUser, @"Software\Microsoft\Windows\CurrentVersion\Explorer", "ShowFrequent", 0);
                },
                RevertAction = () =>
                {
                    SystemCommandHelper.SetRegDword(RegistryHive.CurrentUser, @"Software\Microsoft\Windows\CurrentVersion\Explorer", "ShowRecent", 1);
                    SystemCommandHelper.SetRegDword(RegistryHive.CurrentUser, @"Software\Microsoft\Windows\CurrentVersion\Explorer", "ShowFrequent", 1);
                }
            },
            new TweakItem
            {
                Id = "ui_dark_mode",
                Category = TweakCategory.ExplorerAndUI,
                Risk = TweakRisk.Safe,
                Presets = GamingAndMax,
                TitleVi = "Bật Dark Mode toàn hệ thống & ứng dụng",
                TitleEn = "Enable System & App Dark Mode",
                DescriptionVi = "Chuyển giao diện Windows và ứng dụng sang chế độ tối.",
                DescriptionEn = "Sets both Windows system and app themes to Dark Mode.",
                CheckIsApplied = () => SystemCommandHelper.GetRegDword(RegistryHive.CurrentUser, @"Software\Microsoft\Windows\CurrentVersion\Themes\Personalize", "AppsUseLightTheme") == 0,
                ApplyAction = () =>
                {
                    const string path = @"Software\Microsoft\Windows\CurrentVersion\Themes\Personalize";
                    SystemCommandHelper.SetRegDword(RegistryHive.CurrentUser, path, "AppsUseLightTheme", 0);
                    SystemCommandHelper.SetRegDword(RegistryHive.CurrentUser, path, "SystemUsesLightTheme", 0);
                },
                RevertAction = () =>
                {
                    const string path = @"Software\Microsoft\Windows\CurrentVersion\Themes\Personalize";
                    SystemCommandHelper.SetRegDword(RegistryHive.CurrentUser, path, "AppsUseLightTheme", 1);
                    SystemCommandHelper.SetRegDword(RegistryHive.CurrentUser, path, "SystemUsesLightTheme", 1);
                }
            },
            new TweakItem
            {
                Id = "ui_taskbar_clean",
                Category = TweakCategory.ExplorerAndUI,
                Risk = TweakRisk.Safe,
                Presets = AllPresets,
                TitleVi = "Làm gọn Taskbar (Ẩn Search, Task View, Chat)",
                TitleEn = "Clean Taskbar (Hide Search, Task View, Chat)",
                DescriptionVi = "Ẩn thanh tìm kiếm lớn, nút Task View và nút Chat trên Taskbar.",
                DescriptionEn = "Hides Search box, Task View button, and Chat icon from Taskbar.",
                CheckIsApplied = () => SystemCommandHelper.GetRegDword(RegistryHive.CurrentUser, @"Software\Microsoft\Windows\CurrentVersion\Search", "SearchboxTaskbarMode") == 0,
                ApplyAction = () =>
                {
                    SystemCommandHelper.SetRegDword(RegistryHive.CurrentUser, @"Software\Microsoft\Windows\CurrentVersion\Search", "SearchboxTaskbarMode", 0);
                    SystemCommandHelper.SetRegDword(RegistryHive.CurrentUser, @"Software\Microsoft\Windows\CurrentVersion\Explorer\Advanced", "ShowTaskViewButton", 0);
                    SystemCommandHelper.SetRegDword(RegistryHive.CurrentUser, @"Software\Microsoft\Windows\CurrentVersion\Explorer\Advanced", "TaskbarMn", 0);
                },
                RevertAction = () =>
                {
                    SystemCommandHelper.SetRegDword(RegistryHive.CurrentUser, @"Software\Microsoft\Windows\CurrentVersion\Search", "SearchboxTaskbarMode", 1);
                    SystemCommandHelper.SetRegDword(RegistryHive.CurrentUser, @"Software\Microsoft\Windows\CurrentVersion\Explorer\Advanced", "ShowTaskViewButton", 1);
                    SystemCommandHelper.SetRegDword(RegistryHive.CurrentUser, @"Software\Microsoft\Windows\CurrentVersion\Explorer\Advanced", "TaskbarMn", 1);
                }
            },
            new TweakItem
            {
                Id = "ui_disable_animations",
                Category = TweakCategory.ExplorerAndUI,
                Risk = TweakRisk.Safe,
                Presets = GamingAndMax,
                TitleVi = "Tắt hiệu ứng trong suốt & tối ưu Visual Effects",
                TitleEn = "Disable Transparency & Optimize Visual Effects",
                DescriptionVi = "Đặt VisualFXSetting = Best Performance và tắt hiệu ứng làm mờ để máy phản hồi tức thì.",
                DescriptionEn = "Sets Visual Effects for best performance and disables window transparency.",
                CheckIsApplied = () => SystemCommandHelper.GetRegDword(RegistryHive.CurrentUser, @"Software\Microsoft\Windows\CurrentVersion\Themes\Personalize", "EnableTransparency") == 0,
                ApplyAction = () =>
                {
                    SystemCommandHelper.SetRegDword(RegistryHive.CurrentUser, @"Software\Microsoft\Windows\CurrentVersion\Themes\Personalize", "EnableTransparency", 0);
                    SystemCommandHelper.SetRegDword(RegistryHive.CurrentUser, @"Software\Microsoft\Windows\CurrentVersion\Explorer\VisualEffects", "VisualFXSetting", 2);
                },
                RevertAction = () =>
                {
                    SystemCommandHelper.SetRegDword(RegistryHive.CurrentUser, @"Software\Microsoft\Windows\CurrentVersion\Themes\Personalize", "EnableTransparency", 1);
                    SystemCommandHelper.SetRegDword(RegistryHive.CurrentUser, @"Software\Microsoft\Windows\CurrentVersion\Explorer\VisualEffects", "VisualFXSetting", 0);
                }
            },

            // ==================== 5. PERFORMANCE & NETWORK (8) ====================
            new TweakItem
            {
                Id = "perf_ultimate_power",
                Category = TweakCategory.PerformanceAndNetwork,
                Risk = TweakRisk.Safe,
                Presets = GamingAndMax,
                TitleVi = "Kích hoạt chế độ nguồn Ultimate Performance",
                TitleEn = "Enable Ultimate Performance Power Plan",
                DescriptionVi = "Mở khóa và kích hoạt gói nguồn hiệu năng tối đa cho PC/Workstation.",
                DescriptionEn = "Unlocks and activates the Ultimate Performance power scheme.",
                CheckIsApplied = () =>
                {
                    var (_, output, _) = SystemCommandHelper.RunProcess("powercfg.exe", "/getactivescheme", 5_000);
                    return output.Contains("Ultimate Performance", StringComparison.OrdinalIgnoreCase);
                },
                ApplyAction = () =>
                {
                    var (_, output, _) = SystemCommandHelper.RunProcess("powercfg.exe", "/list", 5_000);
                    if (!output.Contains("Ultimate Performance", StringComparison.OrdinalIgnoreCase))
                        SystemCommandHelper.RunProcess("powercfg.exe", "/duplicatescheme e9a42b02-d5df-448d-aa00-03f14749eb61", 5_000);
                    SystemCommandHelper.RunPowerShell(@"
$plan = (powercfg /list | Select-String 'Ultimate Performance').ToString()
if ($plan -match '([0-9a-fA-F-]{36})') { powercfg /setactive $matches[1] }
", 10_000);
                },
                RevertAction = () => SystemCommandHelper.RunProcess("powercfg.exe", "/setactive 381b4222-f694-41f0-9685-ff5bb260df2e", 5_000)
            },
            new TweakItem
            {
                Id = "perf_disable_hibernation",
                Category = TweakCategory.PerformanceAndNetwork,
                Risk = TweakRisk.Safe,
                Presets = GamingAndMax,
                TitleVi = "Tắt chế độ Ngủ đông (Hibernation) - Tiết kiệm vài GB ổ C",
                TitleEn = "Disable Hibernation (Remove hiberfil.sys)",
                DescriptionVi = "Xóa file hiberfil.sys giúp giải phóng 3-12GB dung lượng ổ C ngay lập tức.",
                DescriptionEn = "Disables hibernation and deletes hiberfil.sys to reclaim several GB of C: space.",
                CheckIsApplied = () => SystemCommandHelper.GetRegDword(RegistryHive.LocalMachine, @"SYSTEM\CurrentControlSet\Control\Power", "HibernateEnabled") == 0,
                ApplyAction = () => SystemCommandHelper.RunProcess("powercfg.exe", "/hibernate off", 10_000),
                RevertAction = () => SystemCommandHelper.RunProcess("powercfg.exe", "/hibernate on", 10_000)
            },
            new TweakItem
            {
                Id = "perf_disable_fast_startup",
                Category = TweakCategory.PerformanceAndNetwork,
                Risk = TweakRisk.Safe,
                Presets = AllPresets,
                TitleVi = "Tắt Fast Startup (Khởi động nhanh)",
                TitleEn = "Disable Fast Startup",
                DescriptionVi = "Giúp Windows tắt hoàn toàn thực sự, tránh lỗi kẹt driver/RAM khi Reboot hoặc Shutdown.",
                DescriptionEn = "Ensures full clean shutdown to prevent driver and kernel state glitches.",
                CheckIsApplied = () => SystemCommandHelper.GetRegDword(RegistryHive.LocalMachine, @"SYSTEM\CurrentControlSet\Control\Session Manager\Power", "HiberbootEnabled") == 0,
                ApplyAction = () => SystemCommandHelper.SetRegDword(RegistryHive.LocalMachine, @"SYSTEM\CurrentControlSet\Control\Session Manager\Power", "HiberbootEnabled", 0),
                RevertAction = () => SystemCommandHelper.SetRegDword(RegistryHive.LocalMachine, @"SYSTEM\CurrentControlSet\Control\Session Manager\Power", "HiberbootEnabled", 1)
            },
            new TweakItem
            {
                Id = "perf_game_dvr",
                Category = TweakCategory.PerformanceAndNetwork,
                Risk = TweakRisk.Safe,
                Presets = AllPresets,
                TitleVi = "Tắt Game DVR & Quay màn hình nền Xbox",
                TitleEn = "Disable Game DVR & Background Recording",
                DescriptionVi = "Ngăn Windows quay ngầm màn hình khi chơi game, giảm tụt FPS và tăng độ mượt.",
                DescriptionEn = "Disables background Game DVR recording to improve gaming FPS and latency.",
                CheckIsApplied = () => SystemCommandHelper.GetRegDword(RegistryHive.CurrentUser, @"System\GameConfigStore", "GameDVR_Enabled") == 0,
                ApplyAction = () =>
                {
                    SystemCommandHelper.SetRegDword(RegistryHive.CurrentUser, @"System\GameConfigStore", "GameDVR_Enabled", 0);
                    SystemCommandHelper.SetRegDword(RegistryHive.CurrentUser, @"Software\Microsoft\Windows\CurrentVersion\GameDVR", "AppCaptureEnabled", 0);
                    SystemCommandHelper.SetRegDword(RegistryHive.LocalMachine, @"SOFTWARE\Policies\Microsoft\Windows\GameDVR", "AllowGameDVR", 0);
                },
                RevertAction = () =>
                {
                    SystemCommandHelper.SetRegDword(RegistryHive.CurrentUser, @"System\GameConfigStore", "GameDVR_Enabled", 1);
                    SystemCommandHelper.SetRegDword(RegistryHive.CurrentUser, @"Software\Microsoft\Windows\CurrentVersion\GameDVR", "AppCaptureEnabled", 1);
                    SystemCommandHelper.DeleteRegValue(RegistryHive.LocalMachine, @"SOFTWARE\Policies\Microsoft\Windows\GameDVR", "AllowGameDVR");
                }
            },
            new TweakItem
            {
                Id = "perf_menu_delay",
                Category = TweakCategory.PerformanceAndNetwork,
                Risk = TweakRisk.Safe,
                Presets = AllPresets,
                TitleVi = "Giảm độ trễ mở Menu xuống 0ms",
                TitleEn = "Set Menu Show Delay to 0ms",
                DescriptionVi = "Loại bỏ độ trễ 400ms mặc định khi di chuột mở menu.",
                DescriptionEn = "Removes the default 400ms delay when opening submenus.",
                CheckIsApplied = () => SystemCommandHelper.GetRegString(RegistryHive.CurrentUser, @"Control Panel\Desktop", "MenuShowDelay") == "0",
                ApplyAction = () => SystemCommandHelper.SetRegString(RegistryHive.CurrentUser, @"Control Panel\Desktop", "MenuShowDelay", "0"),
                RevertAction = () => SystemCommandHelper.SetRegString(RegistryHive.CurrentUser, @"Control Panel\Desktop", "MenuShowDelay", "400")
            },
            new TweakItem
            {
                Id = "perf_auto_end_tasks",
                Category = TweakCategory.PerformanceAndNetwork,
                Risk = TweakRisk.Safe,
                Presets = AllPresets,
                TitleVi = "Tự động đóng ứng dụng treo khi Shutdown",
                TitleEn = "Auto-End Hung Tasks on Shutdown",
                DescriptionVi = "Giảm thời gian chờ tắt máy khi có phần mềm phản hồi chậm.",
                DescriptionEn = "Automatically closes unresponsive apps during shutdown/restart.",
                CheckIsApplied = () => SystemCommandHelper.GetRegString(RegistryHive.CurrentUser, @"Control Panel\Desktop", "AutoEndTasks") == "1",
                ApplyAction = () =>
                {
                    SystemCommandHelper.SetRegString(RegistryHive.CurrentUser, @"Control Panel\Desktop", "AutoEndTasks", "1");
                    SystemCommandHelper.SetRegString(RegistryHive.CurrentUser, @"Control Panel\Desktop", "WaitToKillAppTimeout", "2000");
                },
                RevertAction = () =>
                {
                    SystemCommandHelper.DeleteRegValue(RegistryHive.CurrentUser, @"Control Panel\Desktop", "AutoEndTasks");
                    SystemCommandHelper.SetRegString(RegistryHive.CurrentUser, @"Control Panel\Desktop", "WaitToKillAppTimeout", "20000");
                }
            },
            new TweakItem
            {
                Id = "perf_network_throttling",
                Category = TweakCategory.PerformanceAndNetwork,
                Risk = TweakRisk.Safe,
                Presets = GamingAndMax,
                TitleVi = "Tắt Network Throttling & Tối ưu độ phản hồi hệ thống",
                TitleEn = "Disable Network Throttling & Optimize Responsiveness",
                DescriptionVi = "Đặt NetworkThrottlingIndex = FFFFFFFF và SystemResponsiveness = 0 cho độ trễ mạng thấp.",
                DescriptionEn = "Disables multimedia network throttling for lower network latency.",
                CheckIsApplied = () => SystemCommandHelper.GetRegDword(RegistryHive.LocalMachine, @"SOFTWARE\Microsoft\Windows NT\CurrentVersion\Multimedia\SystemProfile", "SystemResponsiveness") == 0,
                ApplyAction = () =>
                {
                    const string path = @"SOFTWARE\Microsoft\Windows NT\CurrentVersion\Multimedia\SystemProfile";
                    SystemCommandHelper.SetRegDword(RegistryHive.LocalMachine, path, "NetworkThrottlingIndex", unchecked((int)0xFFFFFFFF));
                    SystemCommandHelper.SetRegDword(RegistryHive.LocalMachine, path, "SystemResponsiveness", 0);
                },
                RevertAction = () =>
                {
                    const string path = @"SOFTWARE\Microsoft\Windows NT\CurrentVersion\Multimedia\SystemProfile";
                    SystemCommandHelper.SetRegDword(RegistryHive.LocalMachine, path, "NetworkThrottlingIndex", 10);
                    SystemCommandHelper.SetRegDword(RegistryHive.LocalMachine, path, "SystemResponsiveness", 20);
                }
            },
            new TweakItem
            {
                Id = "perf_ntfs_last_access",
                Category = TweakCategory.PerformanceAndNetwork,
                Risk = TweakRisk.Safe,
                Presets = GamingAndMax,
                TitleVi = "Tắt ghi NTFS Last Access Timestamp",
                TitleEn = "Disable NTFS Last Access Timestamp",
                DescriptionVi = "Giảm thao tác ghi đĩa không cần thiết mỗi khi đọc file trên NTFS.",
                DescriptionEn = "Reduces unnecessary disk writes when reading files on NTFS volumes.",
                CheckIsApplied = () =>
                {
                    var (_, output, _) = SystemCommandHelper.RunProcess("fsutil.exe", "behavior query disablelastaccess", 5_000);
                    return output.Contains("= 1", StringComparison.OrdinalIgnoreCase) || output.Contains("= 3", StringComparison.OrdinalIgnoreCase);
                },
                ApplyAction = () => SystemCommandHelper.RunProcess("fsutil.exe", "behavior set disablelastaccess 1", 5_000),
                RevertAction = () => SystemCommandHelper.RunProcess("fsutil.exe", "behavior set disablelastaccess 0", 5_000)
            },

            // ==================== 6. UPDATE & SECURITY (7) ====================
            new TweakItem
            {
                Id = "sec_disable_auto_update",
                Category = TweakCategory.UpdateAndSecurity,
                Risk = TweakRisk.Moderate,
                Presets = MaxOnly,
                TitleVi = "Chặn tự động cập nhật Windows Update",
                TitleEn = "Disable Automatic Windows Updates",
                DescriptionVi = "Ngăn Windows tự tải và tự khởi động lại cập nhật ngoài ý muốn.",
                DescriptionEn = "Prevents automatic Windows Update downloads and forced restarts.",
                WarningVi = "ẢNH HƯỞNG LỚN: Máy sẽ không tự nhận bản vá bảo mật mới và Microsoft Store có thể gặp lỗi khi tải app nếu tắt lâu dài.",
                WarningEn = "HIGH IMPACT: System will not receive security patches automatically and Microsoft Store downloads may fail.",
                CheckIsApplied = () => SystemCommandHelper.GetRegDword(RegistryHive.LocalMachine, @"SOFTWARE\Policies\Microsoft\Windows\WindowsUpdate\AU", "NoAutoUpdate") == 1,
                ApplyAction = () =>
                {
                    const string au = @"SOFTWARE\Policies\Microsoft\Windows\WindowsUpdate\AU";
                    SystemCommandHelper.SetRegDword(RegistryHive.LocalMachine, au, "NoAutoUpdate", 1);
                    SystemCommandHelper.SetRegDword(RegistryHive.LocalMachine, au, "AUOptions", 2);
                },
                RevertAction = () => SystemCommandHelper.DeleteRegKeyTree(RegistryHive.LocalMachine, @"SOFTWARE\Policies\Microsoft\Windows\WindowsUpdate\AU")
            },
            new TweakItem
            {
                Id = "sec_exclude_driver_update",
                Category = TweakCategory.UpdateAndSecurity,
                Risk = TweakRisk.Safe,
                Presets = AllPresets,
                TitleVi = "Chặn Windows Update tự ghi đè Driver",
                TitleEn = "Exclude Drivers from Windows Update",
                DescriptionVi = "Giữ nguyên driver chuẩn của hãng/kỹ thuật viên cài, không để Windows Update tự đè driver cũ.",
                DescriptionEn = "Prevents Windows Update from overwriting installed hardware drivers.",
                CheckIsApplied = () => SystemCommandHelper.GetRegDword(RegistryHive.LocalMachine, @"SOFTWARE\Policies\Microsoft\Windows\WindowsUpdate", "ExcludeWUDriversInQualityUpdate") == 1,
                ApplyAction = () => SystemCommandHelper.SetRegDword(RegistryHive.LocalMachine, @"SOFTWARE\Policies\Microsoft\Windows\WindowsUpdate", "ExcludeWUDriversInQualityUpdate", 1),
                RevertAction = () => SystemCommandHelper.DeleteRegValue(RegistryHive.LocalMachine, @"SOFTWARE\Policies\Microsoft\Windows\WindowsUpdate", "ExcludeWUDriversInQualityUpdate")
            },
            new TweakItem
            {
                Id = "sec_disable_delivery_opt",
                Category = TweakCategory.UpdateAndSecurity,
                Risk = TweakRisk.Safe,
                Presets = AllPresets,
                TitleVi = "Tắt Delivery Optimization (Chia sẻ băng thông P2P)",
                TitleEn = "Disable Delivery Optimization P2P",
                DescriptionVi = "Ngăn Windows dùng băng thông mạng của máy để phát tán bản cập nhật cho máy khác.",
                DescriptionEn = "Stops Windows from sharing update files via P2P.",
                CheckIsApplied = () => SystemCommandHelper.GetRegDword(RegistryHive.LocalMachine, @"SOFTWARE\Policies\Microsoft\Windows\DeliveryOptimization", "DODownloadMode") == 0,
                ApplyAction = () => SystemCommandHelper.SetRegDword(RegistryHive.LocalMachine, @"SOFTWARE\Policies\Microsoft\Windows\DeliveryOptimization", "DODownloadMode", 0),
                RevertAction = () => SystemCommandHelper.DeleteRegValue(RegistryHive.LocalMachine, @"SOFTWARE\Policies\Microsoft\Windows\DeliveryOptimization", "DODownloadMode")
            },
            new TweakItem
            {
                Id = "sec_disable_uac_prompt",
                Category = TweakCategory.UpdateAndSecurity,
                Risk = TweakRisk.Advanced,
                Presets = MaxOnly,
                TitleVi = "Tắt hộp thoại hỏi quyền UAC (Never Notify)",
                TitleEn = "Disable UAC Prompt (Never Notify)",
                DescriptionVi = "Chạy các công cụ quản trị không bị màn hình đen hỏi xác nhận UAC liên tục.",
                DescriptionEn = "Disables UAC elevation prompts for Administrators.",
                WarningVi = "CẢNH BÁO BẢO MẬT: Phần mềm độc hại có thể tự chạy với quyền Admin mà không hỏi ý kiến người dùng!",
                WarningEn = "SECURITY WARNING: Programs can elevate to Administrator silently without prompting!",
                CheckIsApplied = () => SystemCommandHelper.GetRegDword(RegistryHive.LocalMachine, @"SOFTWARE\Microsoft\Windows\CurrentVersion\Policies\System", "ConsentPromptBehaviorAdmin") == 0,
                ApplyAction = () => SystemCommandHelper.SetRegDword(RegistryHive.LocalMachine, @"SOFTWARE\Microsoft\Windows\CurrentVersion\Policies\System", "ConsentPromptBehaviorAdmin", 0),
                RevertAction = () => SystemCommandHelper.SetRegDword(RegistryHive.LocalMachine, @"SOFTWARE\Microsoft\Windows\CurrentVersion\Policies\System", "ConsentPromptBehaviorAdmin", 5)
            },
            new TweakItem
            {
                Id = "sec_disable_smartscreen",
                Category = TweakCategory.UpdateAndSecurity,
                Risk = TweakRisk.Advanced,
                Presets = MaxOnly,
                TitleVi = "Tắt Windows SmartScreen",
                TitleEn = "Disable Windows SmartScreen",
                DescriptionVi = "Không chặn hoặc cảnh báo khi mở phần mềm portable/công cụ kỹ thuật từ USB.",
                DescriptionEn = "Disables SmartScreen warnings when running portable tools.",
                WarningVi = "CẢNH BÁO BẢO MẬT: Windows sẽ không còn cảnh báo khi người dùng lỡ bấm vào file tải từ internet không rõ nguồn gốc.",
                WarningEn = "SECURITY WARNING: Removes protection warnings when launching untrusted downloaded files.",
                CheckIsApplied = () => SystemCommandHelper.GetRegDword(RegistryHive.LocalMachine, @"SOFTWARE\Policies\Microsoft\Windows\System", "EnableSmartScreen") == 0,
                ApplyAction = () =>
                {
                    SystemCommandHelper.SetRegDword(RegistryHive.LocalMachine, @"SOFTWARE\Policies\Microsoft\Windows\System", "EnableSmartScreen", 0);
                    SystemCommandHelper.SetRegDword(RegistryHive.LocalMachine, @"SOFTWARE\Microsoft\Windows\CurrentVersion\Explorer", "SmartScreenEnabled", 0);
                },
                RevertAction = () => SystemCommandHelper.DeleteRegValue(RegistryHive.LocalMachine, @"SOFTWARE\Policies\Microsoft\Windows\System", "EnableSmartScreen")
            },
            new TweakItem
            {
                Id = "sec_disable_defender_policy",
                Category = TweakCategory.UpdateAndSecurity,
                Risk = TweakRisk.Advanced,
                Presets = MaxOnly,
                TitleVi = "Tắt Windows Defender Antivirus (Policy)",
                TitleEn = "Disable Windows Defender (Policy)",
                DescriptionVi = "Tắt Defender qua Policy (lưu ý: cần tắt Tamper Protection trong Windows Security trước nếu Win 11 chặn).",
                DescriptionEn = "Sets Defender DisableAntiSpyware policy (requires Tamper Protection off on Win 11).",
                WarningVi = "CẢNH BÁO NGHIÊM TRỌNG: Tắt hoàn toàn trình diệt virus mặc định. Chỉ bật mục này nếu máy đã cài Antivirus khác hoặc máy chuyên dụng!",
                WarningEn = "CRITICAL WARNING: Disables built-in antivirus protection completely. Only use if another AV is installed!",
                CheckIsApplied = () => SystemCommandHelper.GetRegDword(RegistryHive.LocalMachine, @"SOFTWARE\Policies\Microsoft\Windows Defender", "DisableAntiSpyware") == 1,
                ApplyAction = () =>
                {
                    SystemCommandHelper.SetRegDword(RegistryHive.LocalMachine, @"SOFTWARE\Policies\Microsoft\Windows Defender", "DisableAntiSpyware", 1);
                    SystemCommandHelper.SetRegDword(RegistryHive.LocalMachine, @"SOFTWARE\Policies\Microsoft\Windows Defender\Real-Time Protection", "DisableRealtimeMonitoring", 1);
                },
                RevertAction = () =>
                {
                    SystemCommandHelper.DeleteRegValue(RegistryHive.LocalMachine, @"SOFTWARE\Policies\Microsoft\Windows Defender", "DisableAntiSpyware");
                    SystemCommandHelper.DeleteRegValue(RegistryHive.LocalMachine, @"SOFTWARE\Policies\Microsoft\Windows Defender\Real-Time Protection", "DisableRealtimeMonitoring");
                }
            },
            new TweakItem
            {
                Id = "sec_disable_mrt",
                Category = TweakCategory.UpdateAndSecurity,
                Risk = TweakRisk.Safe,
                Presets = AllPresets,
                TitleVi = "Tắt công cụ MRT qua Windows Update",
                TitleEn = "Disable Malicious Software Removal Tool via WU",
                DescriptionVi = "Không tải gói MRT hàng tháng qua Windows Update.",
                DescriptionEn = "Prevents offering MRT through Windows Update.",
                CheckIsApplied = () => SystemCommandHelper.GetRegDword(RegistryHive.LocalMachine, @"SOFTWARE\Policies\Microsoft\MRT", "DontOfferThroughWUAU") == 1,
                ApplyAction = () => SystemCommandHelper.SetRegDword(RegistryHive.LocalMachine, @"SOFTWARE\Policies\Microsoft\MRT", "DontOfferThroughWUAU", 1),
                RevertAction = () => SystemCommandHelper.DeleteRegValue(RegistryHive.LocalMachine, @"SOFTWARE\Policies\Microsoft\MRT", "DontOfferThroughWUAU")
            },

            // ==================== 7. GPU & GAMING (7) ====================
            new TweakItem
            {
                Id = "gpu_hags",
                Category = TweakCategory.PerformanceAndNetwork,
                Risk = TweakRisk.Safe,
                Presets = GamingAndMax,
                TitleVi = "Bật Hardware-Accelerated GPU Scheduling (HAGS)",
                TitleEn = "Enable Hardware-Accelerated GPU Scheduling",
                DescriptionVi = "Giảm độ trễ và tăng hiệu năng render GPU trên Windows 10/11 (cần khởi động lại).",
                DescriptionEn = "Reduces GPU scheduling latency on supported GPUs (requires reboot).",
                CheckIsApplied = () => SystemCommandHelper.GetRegDword(RegistryHive.LocalMachine, @"SYSTEM\CurrentControlSet\Control\GraphicsDrivers", "HwSchMode") == 2,
                ApplyAction = () => SystemCommandHelper.SetRegDword(RegistryHive.LocalMachine, @"SYSTEM\CurrentControlSet\Control\GraphicsDrivers", "HwSchMode", 2),
                RevertAction = () => SystemCommandHelper.SetRegDword(RegistryHive.LocalMachine, @"SYSTEM\CurrentControlSet\Control\GraphicsDrivers", "HwSchMode", 1)
            },
            new TweakItem
            {
                Id = "gpu_disable_mpo",
                Category = TweakCategory.PerformanceAndNetwork,
                Risk = TweakRisk.Moderate,
                Presets = GamingAndMax,
                TitleVi = "Tắt Multiplane Overlay (MPO) - Sửa lỗi khựng/nháy màn hình",
                TitleEn = "Disable Multiplane Overlay (MPO)",
                DescriptionVi = "Khắc phục tình trạng tụt FPS, nháy màn hình hoặc đen màn hình khi Alt+Tab game.",
                DescriptionEn = "Fixes MPO-related stuttering, flickering, and Alt+Tab black screens.",
                CheckIsApplied = () => SystemCommandHelper.GetRegDword(RegistryHive.LocalMachine, @"SOFTWARE\Microsoft\Windows\Dwm", "OverlayTestMode") == 5,
                ApplyAction = () => SystemCommandHelper.SetRegDword(RegistryHive.LocalMachine, @"SOFTWARE\Microsoft\Windows\Dwm", "OverlayTestMode", 5),
                RevertAction = () => SystemCommandHelper.DeleteRegValue(RegistryHive.LocalMachine, @"SOFTWARE\Microsoft\Windows\Dwm", "OverlayTestMode")
            },
            new TweakItem
            {
                Id = "gpu_nvidia_telemetry",
                Category = TweakCategory.TelemetryAndAds,
                Risk = TweakRisk.Safe,
                Presets = AllPresets,
                TitleVi = "Tắt NVIDIA Telemetry (NvTelemetryContainer)",
                TitleEn = "Disable NVIDIA Telemetry Service",
                DescriptionVi = "Vô hiệu hóa dịch vụ thu thập dữ liệu của driver NVIDIA nếu máy dùng card NVIDIA.",
                DescriptionEn = "Disables NVIDIA Telemetry Container service if present.",
                CheckIsApplied = () => SystemCommandHelper.IsServiceDisabled("NvTelemetryContainer"),
                ApplyAction = () => SystemCommandHelper.SetServiceStartup("NvTelemetryContainer", "disabled"),
                RevertAction = () => SystemCommandHelper.SetServiceStartup("NvTelemetryContainer", "auto")
            },
            new TweakItem
            {
                Id = "gpu_game_mode",
                Category = TweakCategory.PerformanceAndNetwork,
                Risk = TweakRisk.Safe,
                Presets = GamingAndMax,
                TitleVi = "Bật Windows Game Mode",
                TitleEn = "Enable Windows Game Mode",
                DescriptionVi = "Ưu tiên tài nguyên CPU/GPU và tạm dừng tác vụ nền khi đang chơi game.",
                DescriptionEn = "Prioritizes system resources for active games.",
                CheckIsApplied = () => SystemCommandHelper.GetRegDword(RegistryHive.CurrentUser, @"Software\Microsoft\GameBar", "AutoGameModeEnabled") == 1,
                ApplyAction = () => SystemCommandHelper.SetRegDword(RegistryHive.CurrentUser, @"Software\Microsoft\GameBar", "AutoGameModeEnabled", 1),
                RevertAction = () => SystemCommandHelper.SetRegDword(RegistryHive.CurrentUser, @"Software\Microsoft\GameBar", "AutoGameModeEnabled", 0)
            },
            new TweakItem
            {
                Id = "gpu_priority_mmcss",
                Category = TweakCategory.PerformanceAndNetwork,
                Risk = TweakRisk.Safe,
                Presets = GamingAndMax,
                TitleVi = "Tối ưu độ ưu tiên CPU/GPU cho Game (MMCSS)",
                TitleEn = "Optimize MMCSS CPU/GPU Gaming Priority",
                DescriptionVi = "Đặt GPU Priority = 8, Priority = 6 và Scheduling Category = High cho tác vụ Games.",
                DescriptionEn = "Sets MMCSS Games profile GPU Priority to 8 and Scheduling Category to High.",
                CheckIsApplied = () => SystemCommandHelper.GetRegDword(RegistryHive.LocalMachine, @"SOFTWARE\Microsoft\Windows NT\CurrentVersion\Multimedia\SystemProfile\Tasks\Games", "GPU Priority") == 8,
                ApplyAction = () =>
                {
                    const string g = @"SOFTWARE\Microsoft\Windows NT\CurrentVersion\Multimedia\SystemProfile\Tasks\Games";
                    SystemCommandHelper.SetRegDword(RegistryHive.LocalMachine, g, "GPU Priority", 8);
                    SystemCommandHelper.SetRegDword(RegistryHive.LocalMachine, g, "Priority", 6);
                    SystemCommandHelper.SetRegString(RegistryHive.LocalMachine, g, "Scheduling Category", "High");
                    SystemCommandHelper.SetRegString(RegistryHive.LocalMachine, g, "SFIO Priority", "High");
                },
                RevertAction = () =>
                {
                    const string g = @"SOFTWARE\Microsoft\Windows NT\CurrentVersion\Multimedia\SystemProfile\Tasks\Games";
                    SystemCommandHelper.SetRegDword(RegistryHive.LocalMachine, g, "GPU Priority", 8);
                    SystemCommandHelper.SetRegDword(RegistryHive.LocalMachine, g, "Priority", 2);
                    SystemCommandHelper.SetRegString(RegistryHive.LocalMachine, g, "Scheduling Category", "Medium");
                }
            },
            new TweakItem
            {
                Id = "gpu_disable_fso",
                Category = TweakCategory.PerformanceAndNetwork,
                Risk = TweakRisk.Moderate,
                Presets = GamingAndMax,
                TitleVi = "Tắt Fullscreen Optimizations toàn hệ thống",
                TitleEn = "Disable Fullscreen Optimizations Globally",
                DescriptionVi = "Giúp game chạy Exclusive Fullscreen chuẩn, giảm input lag khi chơi game FPS.",
                DescriptionEn = "Disables Windows Fullscreen Optimizations for lower input lag.",
                CheckIsApplied = () => SystemCommandHelper.GetRegDword(RegistryHive.CurrentUser, @"System\GameConfigStore", "GameDVR_FSEBehaviorMode") == 2,
                ApplyAction = () =>
                {
                    SystemCommandHelper.SetRegDword(RegistryHive.CurrentUser, @"System\GameConfigStore", "GameDVR_FSEBehaviorMode", 2);
                    SystemCommandHelper.SetRegDword(RegistryHive.CurrentUser, @"System\GameConfigStore", "GameDVR_DXGIHonorFSEWindowsCompatible", 1);
                },
                RevertAction = () =>
                {
                    SystemCommandHelper.DeleteRegValue(RegistryHive.CurrentUser, @"System\GameConfigStore", "GameDVR_FSEBehaviorMode");
                    SystemCommandHelper.SetRegDword(RegistryHive.CurrentUser, @"System\GameConfigStore", "GameDVR_DXGIHonorFSEWindowsCompatible", 0);
                }
            },
            new TweakItem
            {
                Id = "gpu_disable_dynamictick",
                Category = TweakCategory.PerformanceAndNetwork,
                Risk = TweakRisk.Moderate,
                Presets = MaxOnly,
                TitleVi = "Tắt Dynamic Tick (Ổn định Timer cho Gaming/Audio)",
                TitleEn = "Disable Dynamic Tick (bcdedit)",
                DescriptionVi = "Giữ xung nhịp timer ổn định, giảm micro-stutter trên PC cắm điện.",
                DescriptionEn = "Disables Windows dynamic timer tick for consistent frame pacing.",
                CheckIsApplied = () =>
                {
                    var (_, output, _) = SystemCommandHelper.RunProcess("bcdedit.exe", "/enum {current}", 5_000);
                    return output.Contains("disabledynamictick", StringComparison.OrdinalIgnoreCase) &&
                           output.Contains("Yes", StringComparison.OrdinalIgnoreCase);
                },
                ApplyAction = () => SystemCommandHelper.RunProcess("bcdedit.exe", "/set disabledynamictick yes", 5_000),
                RevertAction = () => SystemCommandHelper.RunProcess("bcdedit.exe", "/deletevalue disabledynamictick", 5_000)
            }
        ];
    }
}
