using System.Text.RegularExpressions;
using Microsoft.Win32;
using WinTechOptimizer.Models;

namespace WinTechOptimizer.Services;

public static partial class TweakCatalogService
{
    private const string UltimatePowerGuid = "e9a42b02-d5df-448d-aa00-03f14749eb61";
    private const string BalancedPowerGuid = "381b4222-f694-41f0-9685-ff5bb260df2e";

    private static readonly PresetProfile[] AllPresets = [PresetProfile.OfficeSafe, PresetProfile.GamingPerformance, PresetProfile.MaximumLite];
    private static readonly PresetProfile[] GamingAndMax = [PresetProfile.GamingPerformance, PresetProfile.MaximumLite];
    private static readonly PresetProfile[] MaxOnly = [PresetProfile.MaximumLite];

    private static readonly object StateLock = new();
    private static string? _savedNtfsLastAccessState;
    private static string? _duplicatedUltimatePowerGuid;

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
                Presets = MaxOnly,
                ImpactFlags = TweakImpactFlags.AffectsSync | TweakImpactFlags.AffectsRunningSoftware,
                WatchedProcessNames = ["OneDrive", "OneDriveSetup"],
                TitleVi = "Tắt & Gỡ cài đặt OneDrive",
                TitleEn = "Disable & Uninstall OneDrive",
                DescriptionVi = "Chặn OneDrive chạy ngầm qua Policy và gỡ cài đặt OneDriveSetup khỏi hệ thống.",
                DescriptionEn = "Blocks OneDrive sync via Policy and uninstalls OneDriveSetup.",
                WarningVi = "LƯU Ý TRẢI NGHIỆM: Nếu khách hàng đang dùng OneDrive đồng bộ Desktop/Documents, dữ liệu sẽ ngừng đồng bộ lên mây.",
                WarningEn = "UX NOTE: Stops OneDrive cloud sync for Desktop/Documents if the user relies on OneDrive.",
                BackupTargets =
                [
                    RegTarget(RegistryHive.LocalMachine, @"SOFTWARE\Policies\Microsoft\Windows\OneDrive", "DisableFileSyncNGSC")
                ],
                CheckIsApplied = () => SystemCommandHelper.GetRegDword(RegistryHive.LocalMachine, @"SOFTWARE\Policies\Microsoft\Windows\OneDrive", "DisableFileSyncNGSC") == 1,
                ApplyWithResult = _ =>
                {
                    SystemCommandHelper.SetRegDword(RegistryHive.LocalMachine, @"SOFTWARE\Policies\Microsoft\Windows\OneDrive", "DisableFileSyncNGSC", 1);
                    var ps = SystemCommandHelper.RunPowerShellResult(@"
Stop-Process -Name OneDrive -Force -ErrorAction SilentlyContinue
$setup64 = ""$env:SystemRoot\System32\OneDriveSetup.exe""
$setup32 = ""$env:SystemRoot\SysWOW64\OneDriveSetup.exe""
if (Test-Path $setup32) { Start-Process $setup32 '/uninstall' -Wait -NoNewWindow }
elseif (Test-Path $setup64) { Start-Process $setup64 '/uninstall' -Wait -NoNewWindow }
", timeoutMs: 60_000);
                    return VerifyRegistryApply(
                        () => SystemCommandHelper.GetRegDword(RegistryHive.LocalMachine, @"SOFTWARE\Policies\Microsoft\Windows\OneDrive", "DisableFileSyncNGSC") == 1,
                        "OneDrive disabled.",
                        ps);
                },
                RevertWithResult = _ =>
                {
                    SystemCommandHelper.DeleteRegValue(RegistryHive.LocalMachine, @"SOFTWARE\Policies\Microsoft\Windows\OneDrive", "DisableFileSyncNGSC");
                    SystemCommandHelper.DeleteRegKeyIfEmpty(RegistryHive.LocalMachine, @"SOFTWARE\Policies\Microsoft\Windows\OneDrive");
                    var ps = SystemCommandHelper.RunPowerShellResult(@"
$setup64 = ""$env:SystemRoot\System32\OneDriveSetup.exe""
$setup32 = ""$env:SystemRoot\SysWOW64\OneDriveSetup.exe""
if (Test-Path $setup32) { Start-Process $setup32 -NoNewWindow }
elseif (Test-Path $setup64) { Start-Process $setup64 -NoNewWindow }
", timeoutMs: 30_000);
                    return VerifyRegistryRevert(
                        () => SystemCommandHelper.GetRegDword(RegistryHive.LocalMachine, @"SOFTWARE\Policies\Microsoft\Windows\OneDrive", "DisableFileSyncNGSC") != 1,
                        "OneDrive policy reverted.",
                        ps);
                }
            },
            new TweakItem
            {
                Id = "bloat_cortana",
                Category = TweakCategory.Bloatware,
                Risk = TweakRisk.Safe,
                Presets = GamingAndMax,
                ImpactFlags = TweakImpactFlags.AffectsSearch,
                CheckCompatibility = caps => FeatureCompatibilityService.Evaluate("bloat_cortana", caps),
                TitleVi = "Tắt & Gỡ Cortana",
                TitleEn = "Disable & Remove Cortana",
                DescriptionVi = "Vô hiệu hóa Cortana qua Group Policy và gỡ gói AppX Cortana.",
                DescriptionEn = "Disables Cortana via Policy and removes the Cortana AppX package.",
                BackupTargets =
                [
                    RegTarget(RegistryHive.LocalMachine, @"SOFTWARE\Policies\Microsoft\Windows\Windows Search", "AllowCortana")
                ],
                CheckIsApplied = () => SystemCommandHelper.GetRegDword(RegistryHive.LocalMachine, @"SOFTWARE\Policies\Microsoft\Windows\Windows Search", "AllowCortana") == 0,
                ApplyWithResult = ctx =>
                {
                    SystemCommandHelper.SetRegDword(RegistryHive.LocalMachine, @"SOFTWARE\Policies\Microsoft\Windows\Windows Search", "AllowCortana", 0);
                    var appxRes = SystemCommandHelper.RemoveAppxPackage("Microsoft.549981C3F5F10", ctx.AppxScope);
                    var verified = SystemCommandHelper.GetRegDword(RegistryHive.LocalMachine, @"SOFTWARE\Policies\Microsoft\Windows\Windows Search", "AllowCortana") == 0;
                    if (!verified)
                        return new OperationResult(ExecutionStatus.Failed, "Failed to write AllowCortana policy.", -1);
                    if (!appxRes.IsSuccessOrReboot)
                        return new OperationResult(appxRes.Status, appxRes.Message, appxRes.ExitCode, appxRes.WasLongRunning);
                    return new OperationResult(ExecutionStatus.Success, $"Cortana disabled ({ctx.AppxScope}).", 0, appxRes.WasLongRunning);
                },
                RevertWithResult = _ =>
                {
                    SystemCommandHelper.DeleteRegValue(RegistryHive.LocalMachine, @"SOFTWARE\Policies\Microsoft\Windows\Windows Search", "AllowCortana");
                    SystemCommandHelper.DeleteRegKeyIfEmpty(RegistryHive.LocalMachine, @"SOFTWARE\Policies\Microsoft\Windows\Windows Search");
                    return VerifyRegistryRevert(
                        () => SystemCommandHelper.GetRegDword(RegistryHive.LocalMachine, @"SOFTWARE\Policies\Microsoft\Windows\Windows Search", "AllowCortana") != 0,
                        "Cortana policy reverted.");
                }
            },
            new TweakItem
            {
                Id = "bloat_copilot",
                Category = TweakCategory.Bloatware,
                Risk = TweakRisk.Safe,
                Presets = AllPresets,
                CheckCompatibility = caps => FeatureCompatibilityService.Evaluate("bloat_copilot", caps),
                TitleVi = "Tắt Windows Copilot",
                TitleEn = "Disable Windows Copilot",
                DescriptionVi = "Tắt hoàn toàn Windows Copilot và ẩn nút Copilot trên Taskbar.",
                DescriptionEn = "Turns off Windows Copilot via policy and hides the Taskbar button.",
                BackupTargets =
                [
                    RegTarget(RegistryHive.CurrentUser, @"Software\Policies\Microsoft\Windows\WindowsCopilot", "TurnOffWindowsCopilot"),
                    RegTarget(RegistryHive.LocalMachine, @"SOFTWARE\Policies\Microsoft\Windows\WindowsCopilot", "TurnOffWindowsCopilot"),
                    RegTarget(RegistryHive.CurrentUser, @"Software\Microsoft\Windows\CurrentVersion\Explorer\Advanced", "ShowCopilotButton")
                ],
                CheckIsApplied = () => SystemCommandHelper.GetRegDword(RegistryHive.CurrentUser, @"Software\Policies\Microsoft\Windows\WindowsCopilot", "TurnOffWindowsCopilot") == 1,
                ApplyWithResult = _ =>
                {
                    SystemCommandHelper.SetRegDword(RegistryHive.CurrentUser, @"Software\Policies\Microsoft\Windows\WindowsCopilot", "TurnOffWindowsCopilot", 1);
                    SystemCommandHelper.SetRegDword(RegistryHive.LocalMachine, @"SOFTWARE\Policies\Microsoft\Windows\WindowsCopilot", "TurnOffWindowsCopilot", 1);
                    SystemCommandHelper.SetRegDword(RegistryHive.CurrentUser, @"Software\Microsoft\Windows\CurrentVersion\Explorer\Advanced", "ShowCopilotButton", 0);
                    return VerifyRegistryApply(
                        () => SystemCommandHelper.GetRegDword(RegistryHive.CurrentUser, @"Software\Policies\Microsoft\Windows\WindowsCopilot", "TurnOffWindowsCopilot") == 1,
                        "Windows Copilot disabled.");
                },
                RevertWithResult = _ =>
                {
                    SystemCommandHelper.DeleteRegValue(RegistryHive.CurrentUser, @"Software\Policies\Microsoft\Windows\WindowsCopilot", "TurnOffWindowsCopilot");
                    SystemCommandHelper.DeleteRegValue(RegistryHive.LocalMachine, @"SOFTWARE\Policies\Microsoft\Windows\WindowsCopilot", "TurnOffWindowsCopilot");
                    SystemCommandHelper.DeleteRegKeyIfEmpty(RegistryHive.CurrentUser, @"Software\Policies\Microsoft\Windows\WindowsCopilot");
                    SystemCommandHelper.DeleteRegKeyIfEmpty(RegistryHive.LocalMachine, @"SOFTWARE\Policies\Microsoft\Windows\WindowsCopilot");
                    SystemCommandHelper.SetRegDword(RegistryHive.CurrentUser, @"Software\Microsoft\Windows\CurrentVersion\Explorer\Advanced", "ShowCopilotButton", 1);
                    return VerifyRegistryRevert(
                        () => SystemCommandHelper.GetRegDword(RegistryHive.CurrentUser, @"Software\Policies\Microsoft\Windows\WindowsCopilot", "TurnOffWindowsCopilot") != 1,
                        "Windows Copilot reverted.");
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
                BackupTargets =
                [
                    RegTarget(RegistryHive.LocalMachine, @"SOFTWARE\Policies\Microsoft\Dsh", "AllowNewsAndInterests"),
                    RegTarget(RegistryHive.CurrentUser, @"Software\Microsoft\Windows\CurrentVersion\Explorer\Advanced", "TaskbarDa")
                ],
                CheckIsApplied = () => SystemCommandHelper.GetRegDword(RegistryHive.LocalMachine, @"SOFTWARE\Policies\Microsoft\Dsh", "AllowNewsAndInterests") == 0,
                ApplyWithResult = _ =>
                {
                    SystemCommandHelper.SetRegDword(RegistryHive.LocalMachine, @"SOFTWARE\Policies\Microsoft\Dsh", "AllowNewsAndInterests", 0);
                    SystemCommandHelper.SetRegDword(RegistryHive.CurrentUser, @"Software\Microsoft\Windows\CurrentVersion\Explorer\Advanced", "TaskbarDa", 0);
                    return VerifyRegistryApply(
                        () => SystemCommandHelper.GetRegDword(RegistryHive.LocalMachine, @"SOFTWARE\Policies\Microsoft\Dsh", "AllowNewsAndInterests") == 0,
                        "Widgets disabled.");
                },
                RevertWithResult = _ =>
                {
                    SystemCommandHelper.DeleteRegValue(RegistryHive.LocalMachine, @"SOFTWARE\Policies\Microsoft\Dsh", "AllowNewsAndInterests");
                    SystemCommandHelper.DeleteRegKeyIfEmpty(RegistryHive.LocalMachine, @"SOFTWARE\Policies\Microsoft\Dsh");
                    SystemCommandHelper.SetRegDword(RegistryHive.CurrentUser, @"Software\Microsoft\Windows\CurrentVersion\Explorer\Advanced", "TaskbarDa", 1);
                    return VerifyRegistryRevert(
                        () => SystemCommandHelper.GetRegDword(RegistryHive.LocalMachine, @"SOFTWARE\Policies\Microsoft\Dsh", "AllowNewsAndInterests") != 0,
                        "Widgets reverted.");
                }
            },
            new TweakItem
            {
                Id = "bloat_xbox_apps",
                Category = TweakCategory.Bloatware,
                Risk = TweakRisk.Moderate,
                Presets = MaxOnly,
                ImpactFlags = TweakImpactFlags.AffectsRunningSoftware,
                WatchedProcessNames = ["XboxPcApp", "GameBar"],
                TitleVi = "Gỡ các ứng dụng Xbox mặc định",
                TitleEn = "Remove Default Xbox Apps",
                DescriptionVi = "Gỡ Xbox App, Xbox Gaming Overlay, Identity Provider (không dùng nếu không chơi Game Pass).",
                DescriptionEn = "Removes Xbox App, Gaming Overlay, and Identity Provider.",
                CheckIsApplied = () =>
                    !SystemCommandHelper.IsAppxInstalled("Microsoft.XboxApp", AppxRemovalScope.CurrentUserOnly) &&
                    !SystemCommandHelper.IsAppxInstalled("Microsoft.XboxGamingOverlay", AppxRemovalScope.CurrentUserOnly),
                ApplyWithResult = ctx => RemoveAppxBatch(
                    ["Microsoft.XboxApp", "Microsoft.XboxGamingOverlay", "Microsoft.XboxIdentityProvider", "Microsoft.XboxSpeechToTextOverlay"],
                    ctx.AppxScope),
                RevertWithResult = _ =>
                {
                    var res = SystemCommandHelper.RunPowerShellResult(
                        "winget install --id 9MV0B5HZVK9Z --accept-package-agreements --accept-source-agreements --silent",
                        timeoutMs: 60_000);
                    return new OperationResult(res.ToExecutionStatus(), res.ExitCode == 0 ? "Reinstalled Xbox App." : res.Error, res.ExitCode, res.WasLongRunning);
                }
            },
            new TweakItem
            {
                Id = "bloat_bing_apps",
                Category = TweakCategory.Bloatware,
                Risk = TweakRisk.Safe,
                Presets = GamingAndMax,
                TitleVi = "Gỡ Bing Weather, News, Sports, Finance",
                TitleEn = "Remove Bing Weather, News, Sports, Finance",
                DescriptionVi = "Gỡ bộ ứng dụng tin tức/thời tiết Bing cài sẵn ít sử dụng.",
                DescriptionEn = "Removes preinstalled Bing Weather, News, Sports, and Finance apps.",
                CheckIsApplied = () =>
                    !SystemCommandHelper.IsAppxInstalled("Microsoft.BingWeather", AppxRemovalScope.CurrentUserOnly) &&
                    !SystemCommandHelper.IsAppxInstalled("Microsoft.BingNews", AppxRemovalScope.CurrentUserOnly),
                ApplyWithResult = ctx => RemoveAppxBatch(
                    ["Microsoft.BingWeather", "Microsoft.BingNews", "Microsoft.BingSports", "Microsoft.BingFinance"],
                    ctx.AppxScope),
                RevertWithResult = _ =>
                {
                    var res = SystemCommandHelper.RunPowerShellResult(
                        "winget install --id 9WZDNCRFJ3Q2 --accept-package-agreements --accept-source-agreements --silent",
                        timeoutMs: 60_000);
                    return new OperationResult(res.ToExecutionStatus(), res.ExitCode == 0 ? "Reinstalled Bing Weather." : res.Error, res.ExitCode, res.WasLongRunning);
                }
            },
            new TweakItem
            {
                Id = "bloat_3d_clipchamp",
                Category = TweakCategory.Bloatware,
                Risk = TweakRisk.Safe,
                Presets = GamingAndMax,
                TitleVi = "Gỡ 3D Viewer, Paint 3D, Mixed Reality & Clipchamp",
                TitleEn = "Remove 3D Viewer, Paint 3D, Mixed Reality & Clipchamp",
                DescriptionVi = "Giải phóng dung lượng ổ hệ điều hành bằng cách gỡ các app đồ họa/video ít dùng mặc định.",
                DescriptionEn = "Frees system drive space by removing 3D Viewer, Paint 3D, Mixed Reality Portal, and Clipchamp.",
                CheckIsApplied = () =>
                    !SystemCommandHelper.IsAppxInstalled("Microsoft.Microsoft3DViewer", AppxRemovalScope.CurrentUserOnly) &&
                    !SystemCommandHelper.IsAppxInstalled("Clipchamp.Clipchamp", AppxRemovalScope.CurrentUserOnly),
                ApplyWithResult = ctx => RemoveAppxBatch(
                    ["Microsoft.Microsoft3DViewer", "Microsoft.MSPaint", "Microsoft.MixedReality.Portal", "Clipchamp.Clipchamp"],
                    ctx.AppxScope),
                RevertWithResult = _ => new OperationResult(ExecutionStatus.Skipped, "Reinstallable from Microsoft Store if needed.")
            },
            new TweakItem
            {
                Id = "bloat_officehub_solitaire",
                Category = TweakCategory.Bloatware,
                Risk = TweakRisk.Safe,
                Presets = GamingAndMax,
                TitleVi = "Gỡ Office Hub, Solitaire, Skype, GetHelp & Tips",
                TitleEn = "Remove Office Hub, Solitaire, Skype, GetHelp & Tips",
                DescriptionVi = "Gỡ các app quảng cáo/tiện ích thừa như GetHelp, Tips, Solitaire, Skype, Microsoft365 Hub.",
                DescriptionEn = "Removes Office Hub, Solitaire Collection, Skype, GetHelp, and Windows Tips.",
                CheckIsApplied = () =>
                    !SystemCommandHelper.IsAppxInstalled("Microsoft.MicrosoftSolitaireCollection", AppxRemovalScope.CurrentUserOnly) &&
                    !SystemCommandHelper.IsAppxInstalled("Microsoft.Getstarted", AppxRemovalScope.CurrentUserOnly),
                ApplyWithResult = ctx => RemoveAppxBatch(
                    ["Microsoft.MicrosoftOfficeHub", "Microsoft.MicrosoftSolitaireCollection", "Microsoft.SkypeApp", "Microsoft.GetHelp", "Microsoft.Getstarted"],
                    ctx.AppxScope),
                RevertWithResult = _ => new OperationResult(ExecutionStatus.Skipped, "Reinstallable from Microsoft Store if needed.")
            },

            // ==================== 2. TELEMETRY & ADS (8 + 1 GPU Telemetry) ====================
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
                BackupTargets =
                [
                    RegTarget(RegistryHive.LocalMachine, @"SOFTWARE\Policies\Microsoft\Windows\DataCollection", "AllowTelemetry"),
                    RegTarget(RegistryHive.LocalMachine, @"SOFTWARE\Microsoft\Windows\CurrentVersion\Policies\DataCollection", "AllowTelemetry")
                ],
                CheckIsApplied = () => SystemCommandHelper.GetRegDword(RegistryHive.LocalMachine, @"SOFTWARE\Policies\Microsoft\Windows\DataCollection", "AllowTelemetry") == 0,
                ApplyWithResult = _ =>
                {
                    SystemCommandHelper.SetRegDword(RegistryHive.LocalMachine, @"SOFTWARE\Policies\Microsoft\Windows\DataCollection", "AllowTelemetry", 0);
                    SystemCommandHelper.SetRegDword(RegistryHive.LocalMachine, @"SOFTWARE\Microsoft\Windows\CurrentVersion\Policies\DataCollection", "AllowTelemetry", 0);
                    return VerifyRegistryApply(
                        () => SystemCommandHelper.GetRegDword(RegistryHive.LocalMachine, @"SOFTWARE\Policies\Microsoft\Windows\DataCollection", "AllowTelemetry") == 0,
                        "Telemetry disabled.");
                },
                RevertWithResult = _ =>
                {
                    SystemCommandHelper.DeleteRegValue(RegistryHive.LocalMachine, @"SOFTWARE\Policies\Microsoft\Windows\DataCollection", "AllowTelemetry");
                    SystemCommandHelper.DeleteRegValue(RegistryHive.LocalMachine, @"SOFTWARE\Microsoft\Windows\CurrentVersion\Policies\DataCollection", "AllowTelemetry");
                    return VerifyRegistryRevert(
                        () => SystemCommandHelper.GetRegDword(RegistryHive.LocalMachine, @"SOFTWARE\Policies\Microsoft\Windows\DataCollection", "AllowTelemetry") != 0,
                        "Telemetry policy reverted.");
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
                BackupTargets =
                [
                    RegTarget(RegistryHive.CurrentUser, @"Software\Microsoft\Windows\CurrentVersion\AdvertisingInfo", "Enabled")
                ],
                CheckIsApplied = () => SystemCommandHelper.GetRegDword(RegistryHive.CurrentUser, @"Software\Microsoft\Windows\CurrentVersion\AdvertisingInfo", "Enabled") == 0,
                ApplyWithResult = _ =>
                {
                    SystemCommandHelper.SetRegDword(RegistryHive.CurrentUser, @"Software\Microsoft\Windows\CurrentVersion\AdvertisingInfo", "Enabled", 0);
                    return VerifyRegistryApply(
                        () => SystemCommandHelper.GetRegDword(RegistryHive.CurrentUser, @"Software\Microsoft\Windows\CurrentVersion\AdvertisingInfo", "Enabled") == 0,
                        "Advertising ID disabled.");
                },
                RevertWithResult = _ =>
                {
                    SystemCommandHelper.SetRegDword(RegistryHive.CurrentUser, @"Software\Microsoft\Windows\CurrentVersion\AdvertisingInfo", "Enabled", 1);
                    return VerifyRegistryRevert(
                        () => SystemCommandHelper.GetRegDword(RegistryHive.CurrentUser, @"Software\Microsoft\Windows\CurrentVersion\AdvertisingInfo", "Enabled") != 0,
                        "Advertising ID reverted.");
                }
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
                BackupTargets =
                [
                    RegTarget(RegistryHive.CurrentUser, @"Software\Microsoft\Windows\CurrentVersion\ContentDeliveryManager", "SubscribedContent-338388Enabled"),
                    RegTarget(RegistryHive.CurrentUser, @"Software\Microsoft\Windows\CurrentVersion\ContentDeliveryManager", "SubscribedContent-338389Enabled"),
                    RegTarget(RegistryHive.CurrentUser, @"Software\Microsoft\Windows\CurrentVersion\ContentDeliveryManager", "SubscribedContent-353698Enabled"),
                    RegTarget(RegistryHive.CurrentUser, @"Software\Microsoft\Windows\CurrentVersion\ContentDeliveryManager", "SystemPaneSuggestionsEnabled"),
                    RegTarget(RegistryHive.CurrentUser, @"Software\Microsoft\Windows\CurrentVersion\ContentDeliveryManager", "SilentInstalledAppsEnabled")
                ],
                CheckIsApplied = () => SystemCommandHelper.GetRegDword(RegistryHive.CurrentUser, @"Software\Microsoft\Windows\CurrentVersion\ContentDeliveryManager", "SubscribedContent-338388Enabled") == 0,
                ApplyWithResult = _ =>
                {
                    const string cdm = @"Software\Microsoft\Windows\CurrentVersion\ContentDeliveryManager";
                    SystemCommandHelper.SetRegDword(RegistryHive.CurrentUser, cdm, "SubscribedContent-338388Enabled", 0);
                    SystemCommandHelper.SetRegDword(RegistryHive.CurrentUser, cdm, "SubscribedContent-338389Enabled", 0);
                    SystemCommandHelper.SetRegDword(RegistryHive.CurrentUser, cdm, "SubscribedContent-353698Enabled", 0);
                    SystemCommandHelper.SetRegDword(RegistryHive.CurrentUser, cdm, "SystemPaneSuggestionsEnabled", 0);
                    SystemCommandHelper.SetRegDword(RegistryHive.CurrentUser, cdm, "SilentInstalledAppsEnabled", 0);
                    return VerifyRegistryApply(
                        () => SystemCommandHelper.GetRegDword(RegistryHive.CurrentUser, cdm, "SubscribedContent-338388Enabled") == 0,
                        "Start Menu & Settings suggestions disabled.");
                },
                RevertWithResult = _ =>
                {
                    const string cdm = @"Software\Microsoft\Windows\CurrentVersion\ContentDeliveryManager";
                    SystemCommandHelper.SetRegDword(RegistryHive.CurrentUser, cdm, "SubscribedContent-338388Enabled", 1);
                    SystemCommandHelper.SetRegDword(RegistryHive.CurrentUser, cdm, "SubscribedContent-338389Enabled", 1);
                    SystemCommandHelper.SetRegDword(RegistryHive.CurrentUser, cdm, "SubscribedContent-353698Enabled", 1);
                    SystemCommandHelper.SetRegDword(RegistryHive.CurrentUser, cdm, "SystemPaneSuggestionsEnabled", 1);
                    SystemCommandHelper.SetRegDword(RegistryHive.CurrentUser, cdm, "SilentInstalledAppsEnabled", 1);
                    return VerifyRegistryRevert(
                        () => SystemCommandHelper.GetRegDword(RegistryHive.CurrentUser, cdm, "SubscribedContent-338388Enabled") != 0,
                        "Start Menu & Settings suggestions reverted.");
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
                BackupTargets =
                [
                    RegTarget(RegistryHive.CurrentUser, @"Software\Microsoft\Windows\CurrentVersion\ContentDeliveryManager", "RotatingLockScreenOverlayEnabled"),
                    RegTarget(RegistryHive.CurrentUser, @"Software\Microsoft\Windows\CurrentVersion\ContentDeliveryManager", "SubscribedContent-338387Enabled")
                ],
                CheckIsApplied = () => SystemCommandHelper.GetRegDword(RegistryHive.CurrentUser, @"Software\Microsoft\Windows\CurrentVersion\ContentDeliveryManager", "RotatingLockScreenOverlayEnabled") == 0,
                ApplyWithResult = _ =>
                {
                    const string cdm = @"Software\Microsoft\Windows\CurrentVersion\ContentDeliveryManager";
                    SystemCommandHelper.SetRegDword(RegistryHive.CurrentUser, cdm, "RotatingLockScreenOverlayEnabled", 0);
                    SystemCommandHelper.SetRegDword(RegistryHive.CurrentUser, cdm, "SubscribedContent-338387Enabled", 0);
                    return VerifyRegistryApply(
                        () => SystemCommandHelper.GetRegDword(RegistryHive.CurrentUser, cdm, "RotatingLockScreenOverlayEnabled") == 0,
                        "Lock Screen tips disabled.");
                },
                RevertWithResult = _ =>
                {
                    const string cdm = @"Software\Microsoft\Windows\CurrentVersion\ContentDeliveryManager";
                    SystemCommandHelper.SetRegDword(RegistryHive.CurrentUser, cdm, "RotatingLockScreenOverlayEnabled", 1);
                    SystemCommandHelper.SetRegDword(RegistryHive.CurrentUser, cdm, "SubscribedContent-338387Enabled", 1);
                    return VerifyRegistryRevert(
                        () => SystemCommandHelper.GetRegDword(RegistryHive.CurrentUser, cdm, "RotatingLockScreenOverlayEnabled") != 0,
                        "Lock Screen tips reverted.");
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
                BackupTargets =
                [
                    RegTarget(RegistryHive.CurrentUser, @"Software\Microsoft\Windows\CurrentVersion\Privacy", "TailoredExperiencesWithDiagnosticDataEnabled")
                ],
                CheckIsApplied = () => SystemCommandHelper.GetRegDword(RegistryHive.CurrentUser, @"Software\Microsoft\Windows\CurrentVersion\Privacy", "TailoredExperiencesWithDiagnosticDataEnabled") == 0,
                ApplyWithResult = _ =>
                {
                    SystemCommandHelper.SetRegDword(RegistryHive.CurrentUser, @"Software\Microsoft\Windows\CurrentVersion\Privacy", "TailoredExperiencesWithDiagnosticDataEnabled", 0);
                    return VerifyRegistryApply(
                        () => SystemCommandHelper.GetRegDword(RegistryHive.CurrentUser, @"Software\Microsoft\Windows\CurrentVersion\Privacy", "TailoredExperiencesWithDiagnosticDataEnabled") == 0,
                        "Tailored Experiences disabled.");
                },
                RevertWithResult = _ =>
                {
                    SystemCommandHelper.SetRegDword(RegistryHive.CurrentUser, @"Software\Microsoft\Windows\CurrentVersion\Privacy", "TailoredExperiencesWithDiagnosticDataEnabled", 1);
                    return VerifyRegistryRevert(
                        () => SystemCommandHelper.GetRegDword(RegistryHive.CurrentUser, @"Software\Microsoft\Windows\CurrentVersion\Privacy", "TailoredExperiencesWithDiagnosticDataEnabled") != 0,
                        "Tailored Experiences reverted.");
                }
            },
            new TweakItem
            {
                Id = "tele_activity_history",
                Category = TweakCategory.TelemetryAndAds,
                Risk = TweakRisk.Safe,
                Presets = AllPresets,
                ImpactFlags = TweakImpactFlags.AffectsSync,
                TitleVi = "Tắt Activity History (Lịch sử hoạt động)",
                TitleEn = "Disable Activity History",
                DescriptionVi = "Không lưu và không đồng bộ lịch sử ứng dụng/web lên Microsoft.",
                DescriptionEn = "Disables Activity Feed collection and cloud upload.",
                BackupTargets =
                [
                    RegTarget(RegistryHive.LocalMachine, @"SOFTWARE\Policies\Microsoft\Windows\System", "EnableActivityFeed"),
                    RegTarget(RegistryHive.LocalMachine, @"SOFTWARE\Policies\Microsoft\Windows\System", "PublishUserActivities"),
                    RegTarget(RegistryHive.LocalMachine, @"SOFTWARE\Policies\Microsoft\Windows\System", "UploadUserActivities")
                ],
                CheckIsApplied = () => SystemCommandHelper.GetRegDword(RegistryHive.LocalMachine, @"SOFTWARE\Policies\Microsoft\Windows\System", "EnableActivityFeed") == 0,
                ApplyWithResult = _ =>
                {
                    const string sys = @"SOFTWARE\Policies\Microsoft\Windows\System";
                    SystemCommandHelper.SetRegDword(RegistryHive.LocalMachine, sys, "EnableActivityFeed", 0);
                    SystemCommandHelper.SetRegDword(RegistryHive.LocalMachine, sys, "PublishUserActivities", 0);
                    SystemCommandHelper.SetRegDword(RegistryHive.LocalMachine, sys, "UploadUserActivities", 0);
                    return VerifyRegistryApply(
                        () => SystemCommandHelper.GetRegDword(RegistryHive.LocalMachine, sys, "EnableActivityFeed") == 0,
                        "Activity History disabled.");
                },
                RevertWithResult = _ =>
                {
                    const string sys = @"SOFTWARE\Policies\Microsoft\Windows\System";
                    SystemCommandHelper.DeleteRegValue(RegistryHive.LocalMachine, sys, "EnableActivityFeed");
                    SystemCommandHelper.DeleteRegValue(RegistryHive.LocalMachine, sys, "PublishUserActivities");
                    SystemCommandHelper.DeleteRegValue(RegistryHive.LocalMachine, sys, "UploadUserActivities");
                    return VerifyRegistryRevert(
                        () => SystemCommandHelper.GetRegDword(RegistryHive.LocalMachine, sys, "EnableActivityFeed") != 0,
                        "Activity History reverted.");
                }
            },
            new TweakItem
            {
                Id = "tele_bing_search",
                Category = TweakCategory.TelemetryAndAds,
                Risk = TweakRisk.Safe,
                Presets = GamingAndMax,
                ImpactFlags = TweakImpactFlags.AffectsSearch,
                TitleVi = "Tắt tìm kiếm Bing Web trong Start Menu",
                TitleEn = "Disable Bing Web Search in Start Menu",
                DescriptionVi = "Tìm kiếm trong Start chỉ tìm file/app trên máy, phản hồi cực nhanh.",
                DescriptionEn = "Disables Bing web results in Start Menu search for faster local search.",
                BackupTargets =
                [
                    RegTarget(RegistryHive.CurrentUser, @"Software\Policies\Microsoft\Windows\Explorer", "DisableSearchBoxSuggestions"),
                    RegTarget(RegistryHive.CurrentUser, @"Software\Microsoft\Windows\CurrentVersion\Search", "BingSearchEnabled")
                ],
                CheckIsApplied = () => SystemCommandHelper.GetRegDword(RegistryHive.CurrentUser, @"Software\Policies\Microsoft\Windows\Explorer", "DisableSearchBoxSuggestions") == 1,
                ApplyWithResult = _ =>
                {
                    SystemCommandHelper.SetRegDword(RegistryHive.CurrentUser, @"Software\Policies\Microsoft\Windows\Explorer", "DisableSearchBoxSuggestions", 1);
                    SystemCommandHelper.SetRegDword(RegistryHive.CurrentUser, @"Software\Microsoft\Windows\CurrentVersion\Search", "BingSearchEnabled", 0);
                    return VerifyRegistryApply(
                        () => SystemCommandHelper.GetRegDword(RegistryHive.CurrentUser, @"Software\Policies\Microsoft\Windows\Explorer", "DisableSearchBoxSuggestions") == 1,
                        "Bing Web Search disabled.");
                },
                RevertWithResult = _ =>
                {
                    SystemCommandHelper.DeleteRegValue(RegistryHive.CurrentUser, @"Software\Policies\Microsoft\Windows\Explorer", "DisableSearchBoxSuggestions");
                    SystemCommandHelper.SetRegDword(RegistryHive.CurrentUser, @"Software\Microsoft\Windows\CurrentVersion\Search", "BingSearchEnabled", 1);
                    return VerifyRegistryRevert(
                        () => SystemCommandHelper.GetRegDword(RegistryHive.CurrentUser, @"Software\Policies\Microsoft\Windows\Explorer", "DisableSearchBoxSuggestions") != 1,
                        "Bing Web Search reverted.");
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
                BackupTargets =
                [
                    RegTarget(RegistryHive.CurrentUser, @"Software\Microsoft\Siuf\Rules", "NumberOfSIUFInPeriod"),
                    RegTarget(RegistryHive.CurrentUser, @"Software\Microsoft\Siuf\Rules", "PeriodInNanoSeconds")
                ],
                CheckIsApplied = () => SystemCommandHelper.GetRegDword(RegistryHive.CurrentUser, @"Software\Microsoft\Siuf\Rules", "NumberOfSIUFInPeriod") == 0,
                ApplyWithResult = _ =>
                {
                    const string siuf = @"Software\Microsoft\Siuf\Rules";
                    SystemCommandHelper.SetRegDword(RegistryHive.CurrentUser, siuf, "NumberOfSIUFInPeriod", 0);
                    SystemCommandHelper.SetRegDword(RegistryHive.CurrentUser, siuf, "PeriodInNanoSeconds", 0);
                    return VerifyRegistryApply(
                        () => SystemCommandHelper.GetRegDword(RegistryHive.CurrentUser, siuf, "NumberOfSIUFInPeriod") == 0,
                        "Feedback prompts disabled.");
                },
                RevertWithResult = _ =>
                {
                    const string siuf = @"Software\Microsoft\Siuf\Rules";
                    SystemCommandHelper.DeleteRegValue(RegistryHive.CurrentUser, siuf, "NumberOfSIUFInPeriod");
                    SystemCommandHelper.DeleteRegValue(RegistryHive.CurrentUser, siuf, "PeriodInNanoSeconds");
                    SystemCommandHelper.DeleteRegKeyIfEmpty(RegistryHive.CurrentUser, siuf);
                    return VerifyRegistryRevert(
                        () => SystemCommandHelper.GetRegDword(RegistryHive.CurrentUser, siuf, "NumberOfSIUFInPeriod") != 0,
                        "Feedback prompts reverted.");
                }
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
                BackupTargets = [SvcTarget("DiagTrack")],
                CheckIsApplied = () => SystemCommandHelper.IsServiceDisabled("DiagTrack"),
                ApplyWithResult = _ => ApplyServiceDisable("DiagTrack"),
                RevertWithResult = _ => SystemCommandHelper.SetServiceStartupWithResult("DiagTrack", "auto")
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
                BackupTargets = [SvcTarget("dmwappushservice")],
                CheckIsApplied = () => SystemCommandHelper.IsServiceDisabled("dmwappushservice"),
                ApplyWithResult = _ => ApplyServiceDisable("dmwappushservice"),
                RevertWithResult = _ => SystemCommandHelper.SetServiceStartupWithResult("dmwappushservice", "demand", false)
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
                BackupTargets = [SvcTarget("SysMain")],
                CheckIsApplied = () => SystemCommandHelper.IsServiceDisabled("SysMain"),
                ApplyWithResult = _ => ApplyServiceDisable("SysMain"),
                RevertWithResult = _ => SystemCommandHelper.SetServiceStartupWithResult("SysMain", "auto")
            },
            new TweakItem
            {
                Id = "svc_wsearch",
                Category = TweakCategory.ServicesAndTasks,
                Risk = TweakRisk.Moderate,
                Presets = MaxOnly,
                ImpactFlags = TweakImpactFlags.AffectsSearch,
                TitleVi = "Tắt Windows Search Indexing (WSearch)",
                TitleEn = "Disable Windows Search Indexing (WSearch)",
                DescriptionVi = "Giảm tải CPU/Disk khi lập chỉ mục file nền (vẫn tìm được file nhưng chậm hơn chút).",
                DescriptionEn = "Disables background file indexing service to save CPU and disk I/O.",
                BackupTargets = [SvcTarget("WSearch")],
                CheckIsApplied = () => SystemCommandHelper.IsServiceDisabled("WSearch"),
                ApplyWithResult = _ => ApplyServiceDisable("WSearch"),
                RevertWithResult = _ => SystemCommandHelper.SetServiceStartupWithResult("WSearch", "auto")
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
                BackupTargets = [SvcTarget("MapsBroker")],
                CheckIsApplied = () => SystemCommandHelper.IsServiceDisabled("MapsBroker"),
                ApplyWithResult = _ => ApplyServiceDisable("MapsBroker"),
                RevertWithResult = _ => SystemCommandHelper.SetServiceStartupWithResult("MapsBroker", "demand", false)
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
                BackupTargets = [SvcTarget("Fax"), SvcTarget("RetailDemo")],
                CheckIsApplied = () => SystemCommandHelper.IsServiceDisabled("Fax") && SystemCommandHelper.IsServiceDisabled("RetailDemo"),
                ApplyWithResult = _ => CombineResults(
                    ApplyServiceDisable("Fax"),
                    ApplyServiceDisable("RetailDemo")),
                RevertWithResult = _ => CombineResults(
                    SystemCommandHelper.SetServiceStartupWithResult("Fax", "demand", false),
                    SystemCommandHelper.SetServiceStartupWithResult("RetailDemo", "demand", false))
            },
            new TweakItem
            {
                Id = "svc_xbox_net",
                Category = TweakCategory.ServicesAndTasks,
                Risk = TweakRisk.Moderate,
                Presets = MaxOnly,
                ImpactFlags = TweakImpactFlags.AffectsRunningSoftware,
                WatchedProcessNames = ["XboxPcApp", "GameBar"],
                TitleVi = "Tắt toàn bộ Xbox Services (XblAuth, GameSave, NetApi)",
                TitleEn = "Disable Xbox Background Services",
                DescriptionVi = "Tắt 4 dịch vụ Xbox chạy nền nếu máy không dùng Xbox Game Pass.",
                DescriptionEn = "Disables XblAuthManager, XblGameSave, XboxNetApiSvc, and XboxGipSvc.",
                BackupTargets =
                [
                    SvcTarget("XblAuthManager"),
                    SvcTarget("XblGameSave"),
                    SvcTarget("XboxNetApiSvc"),
                    SvcTarget("XboxGipSvc")
                ],
                CheckIsApplied = () => SystemCommandHelper.IsServiceDisabled("XblAuthManager") && SystemCommandHelper.IsServiceDisabled("XboxNetApiSvc"),
                ApplyWithResult = _ => CombineResults(
                    ApplyServiceDisable("XblAuthManager"),
                    ApplyServiceDisable("XblGameSave"),
                    ApplyServiceDisable("XboxNetApiSvc"),
                    ApplyServiceDisable("XboxGipSvc")),
                RevertWithResult = _ => CombineResults(
                    SystemCommandHelper.SetServiceStartupWithResult("XblAuthManager", "demand", false),
                    SystemCommandHelper.SetServiceStartupWithResult("XblGameSave", "demand", false),
                    SystemCommandHelper.SetServiceStartupWithResult("XboxNetApiSvc", "demand", false),
                    SystemCommandHelper.SetServiceStartupWithResult("XboxGipSvc", "demand", false))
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
                BackupTargets =
                [
                    SvcTarget("WerSvc"),
                    RegTarget(RegistryHive.LocalMachine, @"SOFTWARE\Policies\Microsoft\Windows\Windows Error Reporting", "Disabled")
                ],
                CheckIsApplied = () => SystemCommandHelper.IsServiceDisabled("WerSvc"),
                ApplyWithResult = _ =>
                {
                    var svcRes = ApplyServiceDisable("WerSvc");
                    SystemCommandHelper.SetRegDword(RegistryHive.LocalMachine, @"SOFTWARE\Policies\Microsoft\Windows\Windows Error Reporting", "Disabled", 1);
                    return svcRes;
                },
                RevertWithResult = _ =>
                {
                    var svcRes = SystemCommandHelper.SetServiceStartupWithResult("WerSvc", "demand", false);
                    SystemCommandHelper.DeleteRegValue(RegistryHive.LocalMachine, @"SOFTWARE\Policies\Microsoft\Windows\Windows Error Reporting", "Disabled");
                    return svcRes;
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
                BackupTargets =
                [
                    TaskTarget(@"\Microsoft\Windows\Customer Experience Improvement Program\Consolidator"),
                    TaskTarget(@"\Microsoft\Windows\Customer Experience Improvement Program\UsbCeip"),
                    TaskTarget(@"\Microsoft\Windows\Application Experience\Microsoft Compatibility Appraiser")
                ],
                CheckIsApplied = () => SystemCommandHelper.IsScheduledTaskDisabled(@"\Microsoft\Windows\Customer Experience Improvement Program\Consolidator"),
                ApplyWithResult = _ => CombineResults(
                    SystemCommandHelper.SetScheduledTaskEnabledWithResult(@"\Microsoft\Windows\Customer Experience Improvement Program\Consolidator", false),
                    SystemCommandHelper.SetScheduledTaskEnabledWithResult(@"\Microsoft\Windows\Customer Experience Improvement Program\UsbCeip", false),
                    SystemCommandHelper.SetScheduledTaskEnabledWithResult(@"\Microsoft\Windows\Application Experience\Microsoft Compatibility Appraiser", false)),
                RevertWithResult = _ => CombineResults(
                    SystemCommandHelper.SetScheduledTaskEnabledWithResult(@"\Microsoft\Windows\Customer Experience Improvement Program\Consolidator", true),
                    SystemCommandHelper.SetScheduledTaskEnabledWithResult(@"\Microsoft\Windows\Customer Experience Improvement Program\UsbCeip", true),
                    SystemCommandHelper.SetScheduledTaskEnabledWithResult(@"\Microsoft\Windows\Application Experience\Microsoft Compatibility Appraiser", true))
            },

            // ==================== 4. EXPLORER & UI (8) ====================
            new TweakItem
            {
                Id = "ui_win11_classic_menu",
                Category = TweakCategory.ExplorerAndUI,
                Risk = TweakRisk.Safe,
                Presets = AllPresets,
                CheckCompatibility = caps => FeatureCompatibilityService.Evaluate("ui_win11_classic_menu", caps),
                TitleVi = "Bật Menu chuột phải cổ điển (Windows 10 cho Win 11)",
                TitleEn = "Restore Classic Context Menu (Win 11)",
                DescriptionVi = "Hiển thị đầy đủ menu chuột phải ngay lập tức không cần bấm Show more options.",
                DescriptionEn = "Restores the full classic Windows 10 right-click context menu on Windows 11.",
                BackupTargets =
                [
                    RegTarget(RegistryHive.CurrentUser, @"Software\Classes\CLSID\{86ca1aa0-34aa-4e8b-a509-50c905bae2a2}\InprocServer32", "")
                ],
                CheckIsApplied = () => SystemCommandHelper.RegKeyExists(RegistryHive.CurrentUser, @"Software\Classes\CLSID\{86ca1aa0-34aa-4e8b-a509-50c905bae2a2}\InprocServer32"),
                ApplyWithResult = _ =>
                {
                    SystemCommandHelper.SetRegString(RegistryHive.CurrentUser, @"Software\Classes\CLSID\{86ca1aa0-34aa-4e8b-a509-50c905bae2a2}\InprocServer32", "", "");
                    return VerifyRegistryApply(
                        () => SystemCommandHelper.RegKeyExists(RegistryHive.CurrentUser, @"Software\Classes\CLSID\{86ca1aa0-34aa-4e8b-a509-50c905bae2a2}\InprocServer32"),
                        "Classic context menu enabled.");
                },
                RevertWithResult = _ =>
                {
                    const string inproc = @"Software\Classes\CLSID\{86ca1aa0-34aa-4e8b-a509-50c905bae2a2}\InprocServer32";
                    const string clsid = @"Software\Classes\CLSID\{86ca1aa0-34aa-4e8b-a509-50c905bae2a2}";
                    SystemCommandHelper.DeleteRegValue(RegistryHive.CurrentUser, inproc, "");
                    SystemCommandHelper.DeleteRegKeyIfEmpty(RegistryHive.CurrentUser, inproc);
                    SystemCommandHelper.DeleteRegKeyIfEmpty(RegistryHive.CurrentUser, clsid);
                    return VerifyRegistryRevert(
                        () => !SystemCommandHelper.RegKeyExists(RegistryHive.CurrentUser, inproc),
                        "Classic context menu reverted.");
                }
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
                BackupTargets =
                [
                    RegTarget(RegistryHive.CurrentUser, @"Software\Microsoft\Windows\CurrentVersion\Explorer\Advanced", "HideFileExt")
                ],
                CheckIsApplied = () => SystemCommandHelper.GetRegDword(RegistryHive.CurrentUser, @"Software\Microsoft\Windows\CurrentVersion\Explorer\Advanced", "HideFileExt") == 0,
                ApplyWithResult = _ =>
                {
                    SystemCommandHelper.SetRegDword(RegistryHive.CurrentUser, @"Software\Microsoft\Windows\CurrentVersion\Explorer\Advanced", "HideFileExt", 0);
                    return VerifyRegistryApply(
                        () => SystemCommandHelper.GetRegDword(RegistryHive.CurrentUser, @"Software\Microsoft\Windows\CurrentVersion\Explorer\Advanced", "HideFileExt") == 0,
                        "File extensions enabled.");
                },
                RevertWithResult = _ =>
                {
                    SystemCommandHelper.SetRegDword(RegistryHive.CurrentUser, @"Software\Microsoft\Windows\CurrentVersion\Explorer\Advanced", "HideFileExt", 1);
                    return VerifyRegistryRevert(
                        () => SystemCommandHelper.GetRegDword(RegistryHive.CurrentUser, @"Software\Microsoft\Windows\CurrentVersion\Explorer\Advanced", "HideFileExt") != 0,
                        "File extensions hidden.");
                }
            },
            new TweakItem
            {
                Id = "ui_show_hidden",
                Category = TweakCategory.ExplorerAndUI,
                Risk = TweakRisk.Safe,
                Presets = GamingAndMax,
                TitleVi = "Hiện file và thư mục ẩn",
                TitleEn = "Show Hidden Files & Folders",
                DescriptionVi = "Hiển thị các thư mục ẩn như AppData, ProgramData trong Explorer.",
                DescriptionEn = "Displays hidden files and folders in File Explorer.",
                BackupTargets =
                [
                    RegTarget(RegistryHive.CurrentUser, @"Software\Microsoft\Windows\CurrentVersion\Explorer\Advanced", "Hidden")
                ],
                CheckIsApplied = () => SystemCommandHelper.GetRegDword(RegistryHive.CurrentUser, @"Software\Microsoft\Windows\CurrentVersion\Explorer\Advanced", "Hidden") == 1,
                ApplyWithResult = _ =>
                {
                    SystemCommandHelper.SetRegDword(RegistryHive.CurrentUser, @"Software\Microsoft\Windows\CurrentVersion\Explorer\Advanced", "Hidden", 1);
                    return VerifyRegistryApply(
                        () => SystemCommandHelper.GetRegDword(RegistryHive.CurrentUser, @"Software\Microsoft\Windows\CurrentVersion\Explorer\Advanced", "Hidden") == 1,
                        "Hidden files shown.");
                },
                RevertWithResult = _ =>
                {
                    SystemCommandHelper.SetRegDword(RegistryHive.CurrentUser, @"Software\Microsoft\Windows\CurrentVersion\Explorer\Advanced", "Hidden", 2);
                    return VerifyRegistryRevert(
                        () => SystemCommandHelper.GetRegDword(RegistryHive.CurrentUser, @"Software\Microsoft\Windows\CurrentVersion\Explorer\Advanced", "Hidden") != 1,
                        "Hidden files reverted.");
                }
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
                BackupTargets =
                [
                    RegTarget(RegistryHive.CurrentUser, @"Software\Microsoft\Windows\CurrentVersion\Explorer\Advanced", "LaunchTo")
                ],
                CheckIsApplied = () => SystemCommandHelper.GetRegDword(RegistryHive.CurrentUser, @"Software\Microsoft\Windows\CurrentVersion\Explorer\Advanced", "LaunchTo") == 1,
                ApplyWithResult = _ =>
                {
                    SystemCommandHelper.SetRegDword(RegistryHive.CurrentUser, @"Software\Microsoft\Windows\CurrentVersion\Explorer\Advanced", "LaunchTo", 1);
                    return VerifyRegistryApply(
                        () => SystemCommandHelper.GetRegDword(RegistryHive.CurrentUser, @"Software\Microsoft\Windows\CurrentVersion\Explorer\Advanced", "LaunchTo") == 1,
                        "Explorer LaunchTo set to This PC.");
                },
                RevertWithResult = _ =>
                {
                    SystemCommandHelper.SetRegDword(RegistryHive.CurrentUser, @"Software\Microsoft\Windows\CurrentVersion\Explorer\Advanced", "LaunchTo", 2);
                    return VerifyRegistryRevert(
                        () => SystemCommandHelper.GetRegDword(RegistryHive.CurrentUser, @"Software\Microsoft\Windows\CurrentVersion\Explorer\Advanced", "LaunchTo") != 1,
                        "Explorer LaunchTo reverted.");
                }
            },
            new TweakItem
            {
                Id = "ui_disable_recent_docs",
                Category = TweakCategory.ExplorerAndUI,
                Risk = TweakRisk.Safe,
                Presets = GamingAndMax,
                TitleVi = "Ẩn file mở gần đây trong Quick Access",
                TitleEn = "Hide Recent Files & Frequent Folders",
                DescriptionVi = "Tắt hiển thị lịch sử file vừa mở và thư mục thường dùng trong Explorer.",
                DescriptionEn = "Disables showing recent files and frequent folders in Quick Access.",
                BackupTargets =
                [
                    RegTarget(RegistryHive.CurrentUser, @"Software\Microsoft\Windows\CurrentVersion\Explorer", "ShowRecent"),
                    RegTarget(RegistryHive.CurrentUser, @"Software\Microsoft\Windows\CurrentVersion\Explorer", "ShowFrequent")
                ],
                CheckIsApplied = () => SystemCommandHelper.GetRegDword(RegistryHive.CurrentUser, @"Software\Microsoft\Windows\CurrentVersion\Explorer", "ShowRecent") == 0,
                ApplyWithResult = _ =>
                {
                    SystemCommandHelper.SetRegDword(RegistryHive.CurrentUser, @"Software\Microsoft\Windows\CurrentVersion\Explorer", "ShowRecent", 0);
                    SystemCommandHelper.SetRegDword(RegistryHive.CurrentUser, @"Software\Microsoft\Windows\CurrentVersion\Explorer", "ShowFrequent", 0);
                    return VerifyRegistryApply(
                        () => SystemCommandHelper.GetRegDword(RegistryHive.CurrentUser, @"Software\Microsoft\Windows\CurrentVersion\Explorer", "ShowRecent") == 0,
                        "Recent files hidden.");
                },
                RevertWithResult = _ =>
                {
                    SystemCommandHelper.SetRegDword(RegistryHive.CurrentUser, @"Software\Microsoft\Windows\CurrentVersion\Explorer", "ShowRecent", 1);
                    SystemCommandHelper.SetRegDword(RegistryHive.CurrentUser, @"Software\Microsoft\Windows\CurrentVersion\Explorer", "ShowFrequent", 1);
                    return VerifyRegistryRevert(
                        () => SystemCommandHelper.GetRegDword(RegistryHive.CurrentUser, @"Software\Microsoft\Windows\CurrentVersion\Explorer", "ShowRecent") != 0,
                        "Recent files reverted.");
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
                BackupTargets =
                [
                    RegTarget(RegistryHive.CurrentUser, @"Software\Microsoft\Windows\CurrentVersion\Themes\Personalize", "AppsUseLightTheme"),
                    RegTarget(RegistryHive.CurrentUser, @"Software\Microsoft\Windows\CurrentVersion\Themes\Personalize", "SystemUsesLightTheme")
                ],
                CheckIsApplied = () => SystemCommandHelper.GetRegDword(RegistryHive.CurrentUser, @"Software\Microsoft\Windows\CurrentVersion\Themes\Personalize", "AppsUseLightTheme") == 0,
                ApplyWithResult = _ =>
                {
                    const string path = @"Software\Microsoft\Windows\CurrentVersion\Themes\Personalize";
                    SystemCommandHelper.SetRegDword(RegistryHive.CurrentUser, path, "AppsUseLightTheme", 0);
                    SystemCommandHelper.SetRegDword(RegistryHive.CurrentUser, path, "SystemUsesLightTheme", 0);
                    return VerifyRegistryApply(
                        () => SystemCommandHelper.GetRegDword(RegistryHive.CurrentUser, path, "AppsUseLightTheme") == 0,
                        "System Dark Mode enabled.");
                },
                RevertWithResult = _ =>
                {
                    const string path = @"Software\Microsoft\Windows\CurrentVersion\Themes\Personalize";
                    SystemCommandHelper.SetRegDword(RegistryHive.CurrentUser, path, "AppsUseLightTheme", 1);
                    SystemCommandHelper.SetRegDword(RegistryHive.CurrentUser, path, "SystemUsesLightTheme", 1);
                    return VerifyRegistryRevert(
                        () => SystemCommandHelper.GetRegDword(RegistryHive.CurrentUser, path, "AppsUseLightTheme") != 0,
                        "System Light Mode restored.");
                }
            },
            new TweakItem
            {
                Id = "ui_taskbar_clean",
                Category = TweakCategory.ExplorerAndUI,
                Risk = TweakRisk.Safe,
                Presets = GamingAndMax,
                ImpactFlags = TweakImpactFlags.AffectsSearch,
                TitleVi = "Làm gọn Taskbar (Ẩn Search, Task View, Chat)",
                TitleEn = "Clean Taskbar (Hide Search, Task View, Chat)",
                DescriptionVi = "Ẩn thanh tìm kiếm lớn, nút Task View và nút Chat trên Taskbar.",
                DescriptionEn = "Hides Search box, Task View button, and Chat icon from Taskbar.",
                BackupTargets =
                [
                    RegTarget(RegistryHive.CurrentUser, @"Software\Microsoft\Windows\CurrentVersion\Search", "SearchboxTaskbarMode"),
                    RegTarget(RegistryHive.CurrentUser, @"Software\Microsoft\Windows\CurrentVersion\Explorer\Advanced", "ShowTaskViewButton"),
                    RegTarget(RegistryHive.CurrentUser, @"Software\Microsoft\Windows\CurrentVersion\Explorer\Advanced", "TaskbarMn")
                ],
                CheckIsApplied = () => SystemCommandHelper.GetRegDword(RegistryHive.CurrentUser, @"Software\Microsoft\Windows\CurrentVersion\Search", "SearchboxTaskbarMode") == 0,
                ApplyWithResult = _ =>
                {
                    SystemCommandHelper.SetRegDword(RegistryHive.CurrentUser, @"Software\Microsoft\Windows\CurrentVersion\Search", "SearchboxTaskbarMode", 0);
                    SystemCommandHelper.SetRegDword(RegistryHive.CurrentUser, @"Software\Microsoft\Windows\CurrentVersion\Explorer\Advanced", "ShowTaskViewButton", 0);
                    SystemCommandHelper.SetRegDword(RegistryHive.CurrentUser, @"Software\Microsoft\Windows\CurrentVersion\Explorer\Advanced", "TaskbarMn", 0);
                    return VerifyRegistryApply(
                        () => SystemCommandHelper.GetRegDword(RegistryHive.CurrentUser, @"Software\Microsoft\Windows\CurrentVersion\Search", "SearchboxTaskbarMode") == 0,
                        "Taskbar cleaned.");
                },
                RevertWithResult = _ =>
                {
                    SystemCommandHelper.SetRegDword(RegistryHive.CurrentUser, @"Software\Microsoft\Windows\CurrentVersion\Search", "SearchboxTaskbarMode", 1);
                    SystemCommandHelper.SetRegDword(RegistryHive.CurrentUser, @"Software\Microsoft\Windows\CurrentVersion\Explorer\Advanced", "ShowTaskViewButton", 1);
                    SystemCommandHelper.SetRegDword(RegistryHive.CurrentUser, @"Software\Microsoft\Windows\CurrentVersion\Explorer\Advanced", "TaskbarMn", 1);
                    return VerifyRegistryRevert(
                        () => SystemCommandHelper.GetRegDword(RegistryHive.CurrentUser, @"Software\Microsoft\Windows\CurrentVersion\Search", "SearchboxTaskbarMode") != 0,
                        "Taskbar restored.");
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
                BackupTargets =
                [
                    RegTarget(RegistryHive.CurrentUser, @"Software\Microsoft\Windows\CurrentVersion\Themes\Personalize", "EnableTransparency"),
                    RegTarget(RegistryHive.CurrentUser, @"Software\Microsoft\Windows\CurrentVersion\Explorer\VisualEffects", "VisualFXSetting")
                ],
                CheckIsApplied = () => SystemCommandHelper.GetRegDword(RegistryHive.CurrentUser, @"Software\Microsoft\Windows\CurrentVersion\Themes\Personalize", "EnableTransparency") == 0,
                ApplyWithResult = _ =>
                {
                    SystemCommandHelper.SetRegDword(RegistryHive.CurrentUser, @"Software\Microsoft\Windows\CurrentVersion\Themes\Personalize", "EnableTransparency", 0);
                    SystemCommandHelper.SetRegDword(RegistryHive.CurrentUser, @"Software\Microsoft\Windows\CurrentVersion\Explorer\VisualEffects", "VisualFXSetting", 2);
                    return VerifyRegistryApply(
                        () => SystemCommandHelper.GetRegDword(RegistryHive.CurrentUser, @"Software\Microsoft\Windows\CurrentVersion\Themes\Personalize", "EnableTransparency") == 0,
                        "Visual Effects optimized.");
                },
                RevertWithResult = _ =>
                {
                    SystemCommandHelper.SetRegDword(RegistryHive.CurrentUser, @"Software\Microsoft\Windows\CurrentVersion\Themes\Personalize", "EnableTransparency", 1);
                    SystemCommandHelper.SetRegDword(RegistryHive.CurrentUser, @"Software\Microsoft\Windows\CurrentVersion\Explorer\VisualEffects", "VisualFXSetting", 0);
                    return VerifyRegistryRevert(
                        () => SystemCommandHelper.GetRegDword(RegistryHive.CurrentUser, @"Software\Microsoft\Windows\CurrentVersion\Themes\Personalize", "EnableTransparency") != 0,
                        "Visual Effects restored.");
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
                BackupTargets = [PowerTarget("Scheme")],
                CheckIsApplied = () =>
                {
                    var res = SystemCommandHelper.RunProcessResult(new ProcessRunRequest("powercfg.exe", "/getactivescheme", TimeoutMs: 5_000));
                    if (res.ExitCode != 0 || string.IsNullOrWhiteSpace(res.Output)) return false;

                    var guidMatch = GuidRegex().Match(res.Output);
                    if (guidMatch.Success)
                    {
                        var activeGuid = guidMatch.Value;
                        if (activeGuid.Equals(UltimatePowerGuid, StringComparison.OrdinalIgnoreCase))
                            return true;
                        lock (StateLock)
                        {
                            if (!string.IsNullOrWhiteSpace(_duplicatedUltimatePowerGuid) &&
                                activeGuid.Equals(_duplicatedUltimatePowerGuid, StringComparison.OrdinalIgnoreCase))
                                return true;
                        }
                    }

                    return res.Output.Contains("Ultimate Performance", StringComparison.OrdinalIgnoreCase);
                },
                ApplyWithResult = _ =>
                {
                    var listRes = SystemCommandHelper.RunProcessResult(new ProcessRunRequest("powercfg.exe", "/list", TimeoutMs: 5_000));
                    string? targetGuid = null;

                    if (!string.IsNullOrWhiteSpace(listRes.Output))
                    {
                        var existingGuids = ExtractGuids(listRes.Output);
                        if (existingGuids.Any(g => g.Equals(UltimatePowerGuid, StringComparison.OrdinalIgnoreCase)))
                        {
                            targetGuid = UltimatePowerGuid;
                        }
                        else
                        {
                            lock (StateLock)
                            {
                                if (!string.IsNullOrWhiteSpace(_duplicatedUltimatePowerGuid) &&
                                    existingGuids.Any(g => g.Equals(_duplicatedUltimatePowerGuid, StringComparison.OrdinalIgnoreCase)))
                                {
                                    targetGuid = _duplicatedUltimatePowerGuid;
                                }
                            }
                        }
                    }

                    if (targetGuid is null)
                    {
                        var dupRes = SystemCommandHelper.RunProcessResult(new ProcessRunRequest(
                            "powercfg.exe",
                            $"/duplicatescheme {UltimatePowerGuid}",
                            TimeoutMs: 5_000));

                        if (dupRes.ExitCode == 0)
                        {
                            var match = GuidRegex().Match(dupRes.Output ?? string.Empty);
                            if (match.Success)
                            {
                                targetGuid = match.Value;
                                lock (StateLock) _duplicatedUltimatePowerGuid = targetGuid;
                            }
                        }

                        if (targetGuid is null)
                        {
                            var afterList = SystemCommandHelper.RunProcessResult(new ProcessRunRequest("powercfg.exe", "/list", TimeoutMs: 5_000));
                            var beforeSet = new HashSet<string>(ExtractGuids(listRes.Output ?? string.Empty), StringComparer.OrdinalIgnoreCase);
                            var newGuid = ExtractGuids(afterList.Output ?? string.Empty).FirstOrDefault(g => !beforeSet.Contains(g));
                            targetGuid = newGuid ?? UltimatePowerGuid;
                            if (newGuid is not null)
                            {
                                lock (StateLock) _duplicatedUltimatePowerGuid = newGuid;
                            }
                        }
                    }

                    var setRes = SystemCommandHelper.RunProcessResult(new ProcessRunRequest("powercfg.exe", $"/setactive {targetGuid}", TimeoutMs: 5_000));
                    if (setRes.ExitCode != 0 && !targetGuid.Equals(UltimatePowerGuid, StringComparison.OrdinalIgnoreCase))
                    {
                        setRes = SystemCommandHelper.RunProcessResult(new ProcessRunRequest("powercfg.exe", $"/setactive {UltimatePowerGuid}", TimeoutMs: 5_000));
                    }

                    if (setRes.ExitCode != 0)
                        return new OperationResult(setRes.ToExecutionStatus(), string.IsNullOrWhiteSpace(setRes.Error) ? setRes.Output : setRes.Error, setRes.ExitCode, setRes.WasLongRunning);

                    return new OperationResult(ExecutionStatus.Success, $"Activated Ultimate Performance ({targetGuid}).", 0, setRes.WasLongRunning);
                },
                RevertWithResult = _ =>
                {
                    var res = SystemCommandHelper.RunProcessResult(new ProcessRunRequest("powercfg.exe", $"/setactive {BalancedPowerGuid}", TimeoutMs: 5_000));
                    return new OperationResult(
                        res.ToExecutionStatus(),
                        res.ExitCode == 0 ? "Restored Balanced power plan." : (string.IsNullOrWhiteSpace(res.Error) ? res.Output : res.Error),
                        res.ExitCode,
                        res.WasLongRunning);
                }
            },
            new TweakItem
            {
                Id = "perf_disable_hibernation",
                Category = TweakCategory.PerformanceAndNetwork,
                Risk = TweakRisk.Safe,
                Presets = GamingAndMax,
                TitleVi = "Tắt chế độ Ngủ đông (Hibernation) - Tiết kiệm dung lượng ổ hệ điều hành",
                TitleEn = "Disable Hibernation (Remove hiberfil.sys)",
                DescriptionVi = "Xóa file hiberfil.sys giúp giải phóng 3-12GB dung lượng phân vùng hệ điều hành ngay lập tức.",
                DescriptionEn = "Disables hibernation and deletes hiberfil.sys to reclaim several GB of system drive space.",
                BackupTargets = [PowerTarget("Hibernate")],
                CheckIsApplied = () => SystemCommandHelper.GetRegDword(RegistryHive.LocalMachine, @"SYSTEM\CurrentControlSet\Control\Power", "HibernateEnabled") == 0,
                ApplyWithResult = _ =>
                {
                    var res = SystemCommandHelper.RunProcessResult(new ProcessRunRequest("powercfg.exe", "/hibernate off", TimeoutMs: 10_000));
                    if (res.ExitCode != 0)
                        return new OperationResult(res.ToExecutionStatus(), string.IsNullOrWhiteSpace(res.Error) ? res.Output : res.Error, res.ExitCode, res.WasLongRunning);
                    return VerifyRegistryApply(
                        () => SystemCommandHelper.GetRegDword(RegistryHive.LocalMachine, @"SYSTEM\CurrentControlSet\Control\Power", "HibernateEnabled") == 0,
                        "Hibernation disabled.",
                        res);
                },
                RevertWithResult = _ =>
                {
                    var res = SystemCommandHelper.RunProcessResult(new ProcessRunRequest("powercfg.exe", "/hibernate on", TimeoutMs: 10_000));
                    return new OperationResult(
                        res.ToExecutionStatus(),
                        res.ExitCode == 0 ? "Hibernation enabled." : (string.IsNullOrWhiteSpace(res.Error) ? res.Output : res.Error),
                        res.ExitCode,
                        res.WasLongRunning);
                }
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
                BackupTargets =
                [
                    RegTarget(RegistryHive.LocalMachine, @"SYSTEM\CurrentControlSet\Control\Session Manager\Power", "HiberbootEnabled")
                ],
                CheckIsApplied = () => SystemCommandHelper.GetRegDword(RegistryHive.LocalMachine, @"SYSTEM\CurrentControlSet\Control\Session Manager\Power", "HiberbootEnabled") == 0,
                ApplyWithResult = _ =>
                {
                    SystemCommandHelper.SetRegDword(RegistryHive.LocalMachine, @"SYSTEM\CurrentControlSet\Control\Session Manager\Power", "HiberbootEnabled", 0);
                    return VerifyRegistryApply(
                        () => SystemCommandHelper.GetRegDword(RegistryHive.LocalMachine, @"SYSTEM\CurrentControlSet\Control\Session Manager\Power", "HiberbootEnabled") == 0,
                        "Fast Startup disabled.");
                },
                RevertWithResult = _ =>
                {
                    SystemCommandHelper.SetRegDword(RegistryHive.LocalMachine, @"SYSTEM\CurrentControlSet\Control\Session Manager\Power", "HiberbootEnabled", 1);
                    return VerifyRegistryRevert(
                        () => SystemCommandHelper.GetRegDword(RegistryHive.LocalMachine, @"SYSTEM\CurrentControlSet\Control\Session Manager\Power", "HiberbootEnabled") != 0,
                        "Fast Startup enabled.");
                }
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
                BackupTargets =
                [
                    RegTarget(RegistryHive.CurrentUser, @"System\GameConfigStore", "GameDVR_Enabled"),
                    RegTarget(RegistryHive.CurrentUser, @"Software\Microsoft\Windows\CurrentVersion\GameDVR", "AppCaptureEnabled"),
                    RegTarget(RegistryHive.LocalMachine, @"SOFTWARE\Policies\Microsoft\Windows\GameDVR", "AllowGameDVR")
                ],
                CheckIsApplied = () => SystemCommandHelper.GetRegDword(RegistryHive.CurrentUser, @"System\GameConfigStore", "GameDVR_Enabled") == 0,
                ApplyWithResult = _ =>
                {
                    SystemCommandHelper.SetRegDword(RegistryHive.CurrentUser, @"System\GameConfigStore", "GameDVR_Enabled", 0);
                    SystemCommandHelper.SetRegDword(RegistryHive.CurrentUser, @"Software\Microsoft\Windows\CurrentVersion\GameDVR", "AppCaptureEnabled", 0);
                    SystemCommandHelper.SetRegDword(RegistryHive.LocalMachine, @"SOFTWARE\Policies\Microsoft\Windows\GameDVR", "AllowGameDVR", 0);
                    return VerifyRegistryApply(
                        () => SystemCommandHelper.GetRegDword(RegistryHive.CurrentUser, @"System\GameConfigStore", "GameDVR_Enabled") == 0,
                        "Game DVR disabled.");
                },
                RevertWithResult = _ =>
                {
                    SystemCommandHelper.SetRegDword(RegistryHive.CurrentUser, @"System\GameConfigStore", "GameDVR_Enabled", 1);
                    SystemCommandHelper.SetRegDword(RegistryHive.CurrentUser, @"Software\Microsoft\Windows\CurrentVersion\GameDVR", "AppCaptureEnabled", 1);
                    SystemCommandHelper.DeleteRegValue(RegistryHive.LocalMachine, @"SOFTWARE\Policies\Microsoft\Windows\GameDVR", "AllowGameDVR");
                    return VerifyRegistryRevert(
                        () => SystemCommandHelper.GetRegDword(RegistryHive.CurrentUser, @"System\GameConfigStore", "GameDVR_Enabled") != 0,
                        "Game DVR reverted.");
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
                BackupTargets =
                [
                    RegTarget(RegistryHive.CurrentUser, @"Control Panel\Desktop", "MenuShowDelay")
                ],
                CheckIsApplied = () => SystemCommandHelper.GetRegString(RegistryHive.CurrentUser, @"Control Panel\Desktop", "MenuShowDelay") == "0",
                ApplyWithResult = _ =>
                {
                    SystemCommandHelper.SetRegString(RegistryHive.CurrentUser, @"Control Panel\Desktop", "MenuShowDelay", "0");
                    return VerifyRegistryApply(
                        () => SystemCommandHelper.GetRegString(RegistryHive.CurrentUser, @"Control Panel\Desktop", "MenuShowDelay") == "0",
                        "MenuShowDelay set to 0ms.");
                },
                RevertWithResult = _ =>
                {
                    SystemCommandHelper.SetRegString(RegistryHive.CurrentUser, @"Control Panel\Desktop", "MenuShowDelay", "400");
                    return VerifyRegistryRevert(
                        () => SystemCommandHelper.GetRegString(RegistryHive.CurrentUser, @"Control Panel\Desktop", "MenuShowDelay") != "0",
                        "MenuShowDelay restored to 400ms.");
                }
            },
            new TweakItem
            {
                Id = "perf_auto_end_tasks",
                Category = TweakCategory.PerformanceAndNetwork,
                Risk = TweakRisk.Safe,
                Presets = GamingAndMax,
                TitleVi = "Tự động đóng ứng dụng treo khi Shutdown",
                TitleEn = "Auto-End Hung Tasks on Shutdown",
                DescriptionVi = "Giảm thời gian chờ tắt máy khi có phần mềm phản hồi chậm.",
                DescriptionEn = "Automatically closes unresponsive apps during shutdown/restart.",
                BackupTargets =
                [
                    RegTarget(RegistryHive.CurrentUser, @"Control Panel\Desktop", "AutoEndTasks"),
                    RegTarget(RegistryHive.CurrentUser, @"Control Panel\Desktop", "WaitToKillAppTimeout")
                ],
                CheckIsApplied = () => SystemCommandHelper.GetRegString(RegistryHive.CurrentUser, @"Control Panel\Desktop", "AutoEndTasks") == "1",
                ApplyWithResult = _ =>
                {
                    SystemCommandHelper.SetRegString(RegistryHive.CurrentUser, @"Control Panel\Desktop", "AutoEndTasks", "1");
                    SystemCommandHelper.SetRegString(RegistryHive.CurrentUser, @"Control Panel\Desktop", "WaitToKillAppTimeout", "2000");
                    return VerifyRegistryApply(
                        () => SystemCommandHelper.GetRegString(RegistryHive.CurrentUser, @"Control Panel\Desktop", "AutoEndTasks") == "1",
                        "AutoEndTasks enabled.");
                },
                RevertWithResult = _ =>
                {
                    SystemCommandHelper.DeleteRegValue(RegistryHive.CurrentUser, @"Control Panel\Desktop", "AutoEndTasks");
                    SystemCommandHelper.SetRegString(RegistryHive.CurrentUser, @"Control Panel\Desktop", "WaitToKillAppTimeout", "20000");
                    return VerifyRegistryRevert(
                        () => SystemCommandHelper.GetRegString(RegistryHive.CurrentUser, @"Control Panel\Desktop", "AutoEndTasks") != "1",
                        "AutoEndTasks reverted.");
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
                BackupTargets =
                [
                    RegTarget(RegistryHive.LocalMachine, @"SOFTWARE\Microsoft\Windows NT\CurrentVersion\Multimedia\SystemProfile", "NetworkThrottlingIndex"),
                    RegTarget(RegistryHive.LocalMachine, @"SOFTWARE\Microsoft\Windows NT\CurrentVersion\Multimedia\SystemProfile", "SystemResponsiveness")
                ],
                CheckIsApplied = () => SystemCommandHelper.GetRegDword(RegistryHive.LocalMachine, @"SOFTWARE\Microsoft\Windows NT\CurrentVersion\Multimedia\SystemProfile", "SystemResponsiveness") == 0,
                ApplyWithResult = _ =>
                {
                    const string path = @"SOFTWARE\Microsoft\Windows NT\CurrentVersion\Multimedia\SystemProfile";
                    SystemCommandHelper.SetRegDword(RegistryHive.LocalMachine, path, "NetworkThrottlingIndex", unchecked((int)0xFFFFFFFF));
                    SystemCommandHelper.SetRegDword(RegistryHive.LocalMachine, path, "SystemResponsiveness", 0);
                    return VerifyRegistryApply(
                        () => SystemCommandHelper.GetRegDword(RegistryHive.LocalMachine, path, "SystemResponsiveness") == 0,
                        "Network throttling disabled.");
                },
                RevertWithResult = _ =>
                {
                    const string path = @"SOFTWARE\Microsoft\Windows NT\CurrentVersion\Multimedia\SystemProfile";
                    SystemCommandHelper.SetRegDword(RegistryHive.LocalMachine, path, "NetworkThrottlingIndex", 10);
                    SystemCommandHelper.SetRegDword(RegistryHive.LocalMachine, path, "SystemResponsiveness", 20);
                    return VerifyRegistryRevert(
                        () => SystemCommandHelper.GetRegDword(RegistryHive.LocalMachine, path, "SystemResponsiveness") != 0,
                        "Network throttling restored.");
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
                BackupTargets =
                [
                    RegTarget(RegistryHive.LocalMachine, @"SYSTEM\CurrentControlSet\Control\FileSystem", "NtfsDisableLastAccessUpdate")
                ],
                CheckIsApplied = () =>
                {
                    var (_, output, _) = SystemCommandHelper.RunProcess("fsutil.exe", "behavior query disablelastaccess", 5_000);
                    return output.Contains("= 1", StringComparison.OrdinalIgnoreCase) || output.Contains("= 3", StringComparison.OrdinalIgnoreCase);
                },
                ApplyWithResult = _ =>
                {
                    var query = SystemCommandHelper.RunProcessResult(new ProcessRunRequest("fsutil.exe", "behavior query disablelastaccess", TimeoutMs: 5_000));
                    var original = ParseFsutilDisableLastAccess(query.Output);
                    if (!string.IsNullOrWhiteSpace(original))
                    {
                        lock (StateLock) _savedNtfsLastAccessState = original;
                    }

                    var res = SystemCommandHelper.RunProcessResult(new ProcessRunRequest("fsutil.exe", "behavior set disablelastaccess 1", TimeoutMs: 5_000));
                    return new OperationResult(
                        res.ToExecutionStatus(),
                        res.ExitCode == 0 ? "NTFS disablelastaccess set to 1." : (string.IsNullOrWhiteSpace(res.Error) ? res.Output : res.Error),
                        res.ExitCode,
                        res.WasLongRunning);
                },
                RevertWithResult = _ =>
                {
                    string? restoreVal;
                    lock (StateLock)
                    {
                        restoreVal = _savedNtfsLastAccessState;
                    }

                    if (string.IsNullOrWhiteSpace(restoreVal))
                    {
                        var regVal = SystemCommandHelper.GetRegDword(
                            RegistryHive.LocalMachine,
                            @"SYSTEM\CurrentControlSet\Control\FileSystem",
                            "NtfsDisableLastAccessUpdate");
                        restoreVal = regVal.HasValue ? (regVal.Value & 0x3).ToString() : "2";
                    }

                    var res = SystemCommandHelper.RunProcessResult(new ProcessRunRequest("fsutil.exe", $"behavior set disablelastaccess {restoreVal}", TimeoutMs: 5_000));
                    return new OperationResult(
                        res.ToExecutionStatus(),
                        res.ExitCode == 0 ? $"NTFS disablelastaccess restored to {restoreVal}." : (string.IsNullOrWhiteSpace(res.Error) ? res.Output : res.Error),
                        res.ExitCode,
                        res.WasLongRunning);
                }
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
                BackupTargets =
                [
                    RegTarget(RegistryHive.LocalMachine, @"SOFTWARE\Policies\Microsoft\Windows\WindowsUpdate\AU", "NoAutoUpdate"),
                    RegTarget(RegistryHive.LocalMachine, @"SOFTWARE\Policies\Microsoft\Windows\WindowsUpdate\AU", "AUOptions")
                ],
                CheckIsApplied = () => SystemCommandHelper.GetRegDword(RegistryHive.LocalMachine, @"SOFTWARE\Policies\Microsoft\Windows\WindowsUpdate\AU", "NoAutoUpdate") == 1,
                ApplyWithResult = _ =>
                {
                    const string au = @"SOFTWARE\Policies\Microsoft\Windows\WindowsUpdate\AU";
                    SystemCommandHelper.SetRegDword(RegistryHive.LocalMachine, au, "NoAutoUpdate", 1);
                    SystemCommandHelper.SetRegDword(RegistryHive.LocalMachine, au, "AUOptions", 2);
                    return VerifyRegistryApply(
                        () => SystemCommandHelper.GetRegDword(RegistryHive.LocalMachine, au, "NoAutoUpdate") == 1,
                        "Automatic Windows Updates disabled.");
                },
                RevertWithResult = _ =>
                {
                    const string au = @"SOFTWARE\Policies\Microsoft\Windows\WindowsUpdate\AU";
                    SystemCommandHelper.DeleteRegValue(RegistryHive.LocalMachine, au, "NoAutoUpdate");
                    SystemCommandHelper.DeleteRegValue(RegistryHive.LocalMachine, au, "AUOptions");
                    SystemCommandHelper.DeleteRegKeyIfEmpty(RegistryHive.LocalMachine, au);
                    return VerifyRegistryRevert(
                        () => SystemCommandHelper.GetRegDword(RegistryHive.LocalMachine, au, "NoAutoUpdate") != 1,
                        "Automatic Windows Updates reverted.");
                }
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
                BackupTargets =
                [
                    RegTarget(RegistryHive.LocalMachine, @"SOFTWARE\Policies\Microsoft\Windows\WindowsUpdate", "ExcludeWUDriversInQualityUpdate")
                ],
                CheckIsApplied = () => SystemCommandHelper.GetRegDword(RegistryHive.LocalMachine, @"SOFTWARE\Policies\Microsoft\Windows\WindowsUpdate", "ExcludeWUDriversInQualityUpdate") == 1,
                ApplyWithResult = _ =>
                {
                    SystemCommandHelper.SetRegDword(RegistryHive.LocalMachine, @"SOFTWARE\Policies\Microsoft\Windows\WindowsUpdate", "ExcludeWUDriversInQualityUpdate", 1);
                    return VerifyRegistryApply(
                        () => SystemCommandHelper.GetRegDword(RegistryHive.LocalMachine, @"SOFTWARE\Policies\Microsoft\Windows\WindowsUpdate", "ExcludeWUDriversInQualityUpdate") == 1,
                        "Driver updates excluded.");
                },
                RevertWithResult = _ =>
                {
                    SystemCommandHelper.DeleteRegValue(RegistryHive.LocalMachine, @"SOFTWARE\Policies\Microsoft\Windows\WindowsUpdate", "ExcludeWUDriversInQualityUpdate");
                    return VerifyRegistryRevert(
                        () => SystemCommandHelper.GetRegDword(RegistryHive.LocalMachine, @"SOFTWARE\Policies\Microsoft\Windows\WindowsUpdate", "ExcludeWUDriversInQualityUpdate") != 1,
                        "Driver update exclusion reverted.");
                }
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
                BackupTargets =
                [
                    RegTarget(RegistryHive.LocalMachine, @"SOFTWARE\Policies\Microsoft\Windows\DeliveryOptimization", "DODownloadMode")
                ],
                CheckIsApplied = () => SystemCommandHelper.GetRegDword(RegistryHive.LocalMachine, @"SOFTWARE\Policies\Microsoft\Windows\DeliveryOptimization", "DODownloadMode") == 0,
                ApplyWithResult = _ =>
                {
                    SystemCommandHelper.SetRegDword(RegistryHive.LocalMachine, @"SOFTWARE\Policies\Microsoft\Windows\DeliveryOptimization", "DODownloadMode", 0);
                    return VerifyRegistryApply(
                        () => SystemCommandHelper.GetRegDword(RegistryHive.LocalMachine, @"SOFTWARE\Policies\Microsoft\Windows\DeliveryOptimization", "DODownloadMode") == 0,
                        "Delivery Optimization disabled.");
                },
                RevertWithResult = _ =>
                {
                    SystemCommandHelper.DeleteRegValue(RegistryHive.LocalMachine, @"SOFTWARE\Policies\Microsoft\Windows\DeliveryOptimization", "DODownloadMode");
                    return VerifyRegistryRevert(
                        () => SystemCommandHelper.GetRegDword(RegistryHive.LocalMachine, @"SOFTWARE\Policies\Microsoft\Windows\DeliveryOptimization", "DODownloadMode") != 0,
                        "Delivery Optimization reverted.");
                }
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
                BackupTargets =
                [
                    RegTarget(RegistryHive.LocalMachine, @"SOFTWARE\Microsoft\Windows\CurrentVersion\Policies\System", "ConsentPromptBehaviorAdmin")
                ],
                CheckIsApplied = () => SystemCommandHelper.GetRegDword(RegistryHive.LocalMachine, @"SOFTWARE\Microsoft\Windows\CurrentVersion\Policies\System", "ConsentPromptBehaviorAdmin") == 0,
                ApplyWithResult = _ =>
                {
                    SystemCommandHelper.SetRegDword(RegistryHive.LocalMachine, @"SOFTWARE\Microsoft\Windows\CurrentVersion\Policies\System", "ConsentPromptBehaviorAdmin", 0);
                    return VerifyRegistryApply(
                        () => SystemCommandHelper.GetRegDword(RegistryHive.LocalMachine, @"SOFTWARE\Microsoft\Windows\CurrentVersion\Policies\System", "ConsentPromptBehaviorAdmin") == 0,
                        "UAC prompt disabled.");
                },
                RevertWithResult = _ =>
                {
                    SystemCommandHelper.SetRegDword(RegistryHive.LocalMachine, @"SOFTWARE\Microsoft\Windows\CurrentVersion\Policies\System", "ConsentPromptBehaviorAdmin", 5);
                    return VerifyRegistryRevert(
                        () => SystemCommandHelper.GetRegDword(RegistryHive.LocalMachine, @"SOFTWARE\Microsoft\Windows\CurrentVersion\Policies\System", "ConsentPromptBehaviorAdmin") != 0,
                        "UAC prompt restored.");
                }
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
                BackupTargets =
                [
                    RegTarget(RegistryHive.LocalMachine, @"SOFTWARE\Policies\Microsoft\Windows\System", "EnableSmartScreen"),
                    RegTarget(RegistryHive.LocalMachine, @"SOFTWARE\Microsoft\Windows\CurrentVersion\Explorer", "SmartScreenEnabled")
                ],
                CheckIsApplied = () => SystemCommandHelper.GetRegDword(RegistryHive.LocalMachine, @"SOFTWARE\Policies\Microsoft\Windows\System", "EnableSmartScreen") == 0,
                ApplyWithResult = _ =>
                {
                    SystemCommandHelper.SetRegDword(RegistryHive.LocalMachine, @"SOFTWARE\Policies\Microsoft\Windows\System", "EnableSmartScreen", 0);
                    SystemCommandHelper.SetRegDword(RegistryHive.LocalMachine, @"SOFTWARE\Microsoft\Windows\CurrentVersion\Explorer", "SmartScreenEnabled", 0);
                    return VerifyRegistryApply(
                        () => SystemCommandHelper.GetRegDword(RegistryHive.LocalMachine, @"SOFTWARE\Policies\Microsoft\Windows\System", "EnableSmartScreen") == 0,
                        "SmartScreen disabled.");
                },
                RevertWithResult = _ =>
                {
                    SystemCommandHelper.DeleteRegValue(RegistryHive.LocalMachine, @"SOFTWARE\Policies\Microsoft\Windows\System", "EnableSmartScreen");
                    SystemCommandHelper.DeleteRegValue(RegistryHive.LocalMachine, @"SOFTWARE\Microsoft\Windows\CurrentVersion\Explorer", "SmartScreenEnabled");
                    return VerifyRegistryRevert(
                        () => SystemCommandHelper.GetRegDword(RegistryHive.LocalMachine, @"SOFTWARE\Policies\Microsoft\Windows\System", "EnableSmartScreen") != 0 &&
                              SystemCommandHelper.GetRegDword(RegistryHive.LocalMachine, @"SOFTWARE\Microsoft\Windows\CurrentVersion\Explorer", "SmartScreenEnabled") != 0,
                        "SmartScreen reverted.");
                }
            },
            new TweakItem
            {
                Id = "sec_disable_defender_policy",
                Category = TweakCategory.UpdateAndSecurity,
                Risk = TweakRisk.Advanced,
                Presets = MaxOnly,
                CheckCompatibility = caps => FeatureCompatibilityService.Evaluate("sec_disable_defender_policy", caps),
                TitleVi = "Tắt Windows Defender Antivirus (Policy)",
                TitleEn = "Disable Windows Defender (Policy)",
                DescriptionVi = "Tắt Defender qua Policy (lưu ý: cần tắt Tamper Protection trong Windows Security trước nếu Win 11 chặn).",
                DescriptionEn = "Sets Defender DisableAntiSpyware policy (requires Tamper Protection off on Win 11).",
                WarningVi = "CẢNH BÁO NGHIÊM TRỌNG: Tắt hoàn toàn trình diệt virus mặc định. Chỉ bật mục này nếu máy đã cài Antivirus khác hoặc máy chuyên dụng!",
                WarningEn = "CRITICAL WARNING: Disables built-in antivirus protection completely. Only use if another AV is installed!",
                BackupTargets =
                [
                    RegTarget(RegistryHive.LocalMachine, @"SOFTWARE\Policies\Microsoft\Windows Defender", "DisableAntiSpyware"),
                    RegTarget(RegistryHive.LocalMachine, @"SOFTWARE\Policies\Microsoft\Windows Defender\Real-Time Protection", "DisableRealtimeMonitoring")
                ],
                CheckIsApplied = () =>
                    SystemCommandHelper.GetRegDword(RegistryHive.LocalMachine, @"SOFTWARE\Policies\Microsoft\Windows Defender", "DisableAntiSpyware") == 1 &&
                    !DefenderStatusService.GetCurrentStatus().IsProtectionActive,
                ApplyWithResult = _ =>
                {
                    SystemCommandHelper.SetRegDword(RegistryHive.LocalMachine, @"SOFTWARE\Policies\Microsoft\Windows Defender", "DisableAntiSpyware", 1);
                    SystemCommandHelper.SetRegDword(RegistryHive.LocalMachine, @"SOFTWARE\Policies\Microsoft\Windows Defender\Real-Time Protection", "DisableRealtimeMonitoring", 1);

                    bool regOk = SystemCommandHelper.GetRegDword(RegistryHive.LocalMachine, @"SOFTWARE\Policies\Microsoft\Windows Defender", "DisableAntiSpyware") == 1;
                    if (!regOk)
                        return new OperationResult(ExecutionStatus.Failed, "Policy write blocked (check Tamper Protection or admin privileges).", -1);

                    var defenderReport = DefenderStatusService.GetCurrentStatus();
                    if (defenderReport.IsProtectionActive || defenderReport.IsTamperProtected)
                    {
                        return new OperationResult(
                            ExecutionStatus.Failed,
                            $"Policy written, but Defender remains active due to Tamper Protection / runtime state ({defenderReport.Summary}).",
                            -1);
                    }

                    return new OperationResult(ExecutionStatus.Success, "Defender policy applied.");
                },
                RevertWithResult = _ =>
                {
                    SystemCommandHelper.DeleteRegValue(RegistryHive.LocalMachine, @"SOFTWARE\Policies\Microsoft\Windows Defender", "DisableAntiSpyware");
                    SystemCommandHelper.DeleteRegValue(RegistryHive.LocalMachine, @"SOFTWARE\Policies\Microsoft\Windows Defender\Real-Time Protection", "DisableRealtimeMonitoring");
                    return VerifyRegistryRevert(
                        () => SystemCommandHelper.GetRegDword(RegistryHive.LocalMachine, @"SOFTWARE\Policies\Microsoft\Windows Defender", "DisableAntiSpyware") != 1,
                        "Defender policy reverted.");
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
                BackupTargets =
                [
                    RegTarget(RegistryHive.LocalMachine, @"SOFTWARE\Policies\Microsoft\MRT", "DontOfferThroughWUAU")
                ],
                CheckIsApplied = () => SystemCommandHelper.GetRegDword(RegistryHive.LocalMachine, @"SOFTWARE\Policies\Microsoft\MRT", "DontOfferThroughWUAU") == 1,
                ApplyWithResult = _ =>
                {
                    SystemCommandHelper.SetRegDword(RegistryHive.LocalMachine, @"SOFTWARE\Policies\Microsoft\MRT", "DontOfferThroughWUAU", 1);
                    return VerifyRegistryApply(
                        () => SystemCommandHelper.GetRegDword(RegistryHive.LocalMachine, @"SOFTWARE\Policies\Microsoft\MRT", "DontOfferThroughWUAU") == 1,
                        "MRT disabled.");
                },
                RevertWithResult = _ =>
                {
                    SystemCommandHelper.DeleteRegValue(RegistryHive.LocalMachine, @"SOFTWARE\Policies\Microsoft\MRT", "DontOfferThroughWUAU");
                    return VerifyRegistryRevert(
                        () => SystemCommandHelper.GetRegDword(RegistryHive.LocalMachine, @"SOFTWARE\Policies\Microsoft\MRT", "DontOfferThroughWUAU") != 1,
                        "MRT reverted.");
                }
            },

            // ==================== 7. GPU & GAMING (7) ====================
            new TweakItem
            {
                Id = "gpu_hags",
                Category = TweakCategory.PerformanceAndNetwork,
                Risk = TweakRisk.Safe,
                Presets = GamingAndMax,
                RequiresReboot = true,
                CheckCompatibility = caps => FeatureCompatibilityService.Evaluate("gpu_hags", caps),
                TitleVi = "Bật Hardware-Accelerated GPU Scheduling (HAGS)",
                TitleEn = "Enable Hardware-Accelerated GPU Scheduling",
                DescriptionVi = "Giảm độ trễ và tăng hiệu năng render GPU trên Windows 10/11 (cần khởi động lại).",
                DescriptionEn = "Reduces GPU scheduling latency on supported GPUs (requires reboot).",
                BackupTargets =
                [
                    RegTarget(RegistryHive.LocalMachine, @"SYSTEM\CurrentControlSet\Control\GraphicsDrivers", "HwSchMode")
                ],
                CheckIsApplied = () => SystemCommandHelper.GetRegDword(RegistryHive.LocalMachine, @"SYSTEM\CurrentControlSet\Control\GraphicsDrivers", "HwSchMode") == 2,
                ApplyWithResult = _ =>
                {
                    SystemCommandHelper.SetRegDword(RegistryHive.LocalMachine, @"SYSTEM\CurrentControlSet\Control\GraphicsDrivers", "HwSchMode", 2);
                    return VerifyRegistryApply(
                        () => SystemCommandHelper.GetRegDword(RegistryHive.LocalMachine, @"SYSTEM\CurrentControlSet\Control\GraphicsDrivers", "HwSchMode") == 2,
                        "HAGS enabled (reboot required).",
                        requiresReboot: true);
                },
                RevertWithResult = _ =>
                {
                    SystemCommandHelper.SetRegDword(RegistryHive.LocalMachine, @"SYSTEM\CurrentControlSet\Control\GraphicsDrivers", "HwSchMode", 1);
                    return VerifyRegistryRevert(
                        () => SystemCommandHelper.GetRegDword(RegistryHive.LocalMachine, @"SYSTEM\CurrentControlSet\Control\GraphicsDrivers", "HwSchMode") != 2,
                        "HAGS disabled (reboot required).",
                        requiresReboot: true);
                }
            },
            new TweakItem
            {
                Id = "gpu_disable_mpo",
                Category = TweakCategory.PerformanceAndNetwork,
                Risk = TweakRisk.Moderate,
                Presets = GamingAndMax,
                RequiresReboot = true,
                CheckCompatibility = caps => FeatureCompatibilityService.Evaluate("gpu_disable_mpo", caps),
                TitleVi = "Tắt Multiplane Overlay (MPO) - Sửa lỗi khựng/nháy màn hình",
                TitleEn = "Disable Multiplane Overlay (MPO)",
                DescriptionVi = "Khắc phục tình trạng tụt FPS, nháy màn hình hoặc đen màn hình khi Alt+Tab game.",
                DescriptionEn = "Fixes MPO-related stuttering, flickering, and Alt+Tab black screens.",
                BackupTargets =
                [
                    RegTarget(RegistryHive.LocalMachine, @"SOFTWARE\Microsoft\Windows\Dwm", "OverlayTestMode")
                ],
                CheckIsApplied = () => SystemCommandHelper.GetRegDword(RegistryHive.LocalMachine, @"SOFTWARE\Microsoft\Windows\Dwm", "OverlayTestMode") == 5,
                ApplyWithResult = _ =>
                {
                    SystemCommandHelper.SetRegDword(RegistryHive.LocalMachine, @"SOFTWARE\Microsoft\Windows\Dwm", "OverlayTestMode", 5);
                    return VerifyRegistryApply(
                        () => SystemCommandHelper.GetRegDword(RegistryHive.LocalMachine, @"SOFTWARE\Microsoft\Windows\Dwm", "OverlayTestMode") == 5,
                        "MPO disabled (reboot required).",
                        requiresReboot: true);
                },
                RevertWithResult = _ =>
                {
                    SystemCommandHelper.DeleteRegValue(RegistryHive.LocalMachine, @"SOFTWARE\Microsoft\Windows\Dwm", "OverlayTestMode");
                    return VerifyRegistryRevert(
                        () => SystemCommandHelper.GetRegDword(RegistryHive.LocalMachine, @"SOFTWARE\Microsoft\Windows\Dwm", "OverlayTestMode") != 5,
                        "MPO restored (reboot required).",
                        requiresReboot: true);
                }
            },
            new TweakItem
            {
                Id = "gpu_nvidia_telemetry",
                Category = TweakCategory.TelemetryAndAds,
                Risk = TweakRisk.Safe,
                Presets = AllPresets,
                ImpactFlags = TweakImpactFlags.AffectsRunningSoftware,
                WatchedProcessNames = ["NvTelemetryContainer", "nvcontainer"],
                CheckCompatibility = caps => FeatureCompatibilityService.Evaluate("gpu_nvidia_telemetry", caps),
                TitleVi = "Tắt NVIDIA Telemetry (NvTelemetryContainer)",
                TitleEn = "Disable NVIDIA Telemetry Service",
                DescriptionVi = "Vô hiệu hóa dịch vụ thu thập dữ liệu của driver NVIDIA nếu máy dùng card NVIDIA.",
                DescriptionEn = "Disables NVIDIA Telemetry Container service if present.",
                BackupTargets = [SvcTarget("NvTelemetryContainer")],
                CheckIsApplied = () => SystemCommandHelper.IsServiceDisabled("NvTelemetryContainer"),
                ApplyWithResult = _ => ApplyServiceDisable("NvTelemetryContainer"),
                RevertWithResult = _ => SystemCommandHelper.SetServiceStartupWithResult("NvTelemetryContainer", "auto")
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
                BackupTargets =
                [
                    RegTarget(RegistryHive.CurrentUser, @"Software\Microsoft\GameBar", "AutoGameModeEnabled")
                ],
                CheckIsApplied = () => SystemCommandHelper.GetRegDword(RegistryHive.CurrentUser, @"Software\Microsoft\GameBar", "AutoGameModeEnabled") == 1,
                ApplyWithResult = _ =>
                {
                    SystemCommandHelper.SetRegDword(RegistryHive.CurrentUser, @"Software\Microsoft\GameBar", "AutoGameModeEnabled", 1);
                    return VerifyRegistryApply(
                        () => SystemCommandHelper.GetRegDword(RegistryHive.CurrentUser, @"Software\Microsoft\GameBar", "AutoGameModeEnabled") == 1,
                        "Game Mode enabled.");
                },
                RevertWithResult = _ =>
                {
                    SystemCommandHelper.SetRegDword(RegistryHive.CurrentUser, @"Software\Microsoft\GameBar", "AutoGameModeEnabled", 0);
                    return VerifyRegistryRevert(
                        () => SystemCommandHelper.GetRegDword(RegistryHive.CurrentUser, @"Software\Microsoft\GameBar", "AutoGameModeEnabled") != 1,
                        "Game Mode disabled.");
                }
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
                BackupTargets =
                [
                    RegTarget(RegistryHive.LocalMachine, @"SOFTWARE\Microsoft\Windows NT\CurrentVersion\Multimedia\SystemProfile\Tasks\Games", "GPU Priority"),
                    RegTarget(RegistryHive.LocalMachine, @"SOFTWARE\Microsoft\Windows NT\CurrentVersion\Multimedia\SystemProfile\Tasks\Games", "Priority"),
                    RegTarget(RegistryHive.LocalMachine, @"SOFTWARE\Microsoft\Windows NT\CurrentVersion\Multimedia\SystemProfile\Tasks\Games", "Scheduling Category"),
                    RegTarget(RegistryHive.LocalMachine, @"SOFTWARE\Microsoft\Windows NT\CurrentVersion\Multimedia\SystemProfile\Tasks\Games", "SFIO Priority")
                ],
                CheckIsApplied = () => SystemCommandHelper.GetRegDword(RegistryHive.LocalMachine, @"SOFTWARE\Microsoft\Windows NT\CurrentVersion\Multimedia\SystemProfile\Tasks\Games", "GPU Priority") == 8,
                ApplyWithResult = _ =>
                {
                    const string g = @"SOFTWARE\Microsoft\Windows NT\CurrentVersion\Multimedia\SystemProfile\Tasks\Games";
                    SystemCommandHelper.SetRegDword(RegistryHive.LocalMachine, g, "GPU Priority", 8);
                    SystemCommandHelper.SetRegDword(RegistryHive.LocalMachine, g, "Priority", 6);
                    SystemCommandHelper.SetRegString(RegistryHive.LocalMachine, g, "Scheduling Category", "High");
                    SystemCommandHelper.SetRegString(RegistryHive.LocalMachine, g, "SFIO Priority", "High");
                    return VerifyRegistryApply(
                        () => SystemCommandHelper.GetRegDword(RegistryHive.LocalMachine, g, "GPU Priority") == 8,
                        "MMCSS Games priority optimized.");
                },
                RevertWithResult = _ =>
                {
                    const string g = @"SOFTWARE\Microsoft\Windows NT\CurrentVersion\Multimedia\SystemProfile\Tasks\Games";
                    SystemCommandHelper.SetRegDword(RegistryHive.LocalMachine, g, "GPU Priority", 2);
                    SystemCommandHelper.SetRegDword(RegistryHive.LocalMachine, g, "Priority", 2);
                    SystemCommandHelper.SetRegString(RegistryHive.LocalMachine, g, "Scheduling Category", "Medium");
                    SystemCommandHelper.DeleteRegValue(RegistryHive.LocalMachine, g, "SFIO Priority");
                    return VerifyRegistryRevert(
                        () => SystemCommandHelper.GetRegDword(RegistryHive.LocalMachine, g, "GPU Priority") == 2,
                        "MMCSS Games priority restored.");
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
                BackupTargets =
                [
                    RegTarget(RegistryHive.CurrentUser, @"System\GameConfigStore", "GameDVR_FSEBehaviorMode"),
                    RegTarget(RegistryHive.CurrentUser, @"System\GameConfigStore", "GameDVR_DXGIHonorFSEWindowsCompatible")
                ],
                CheckIsApplied = () => SystemCommandHelper.GetRegDword(RegistryHive.CurrentUser, @"System\GameConfigStore", "GameDVR_FSEBehaviorMode") == 2,
                ApplyWithResult = _ =>
                {
                    SystemCommandHelper.SetRegDword(RegistryHive.CurrentUser, @"System\GameConfigStore", "GameDVR_FSEBehaviorMode", 2);
                    SystemCommandHelper.SetRegDword(RegistryHive.CurrentUser, @"System\GameConfigStore", "GameDVR_DXGIHonorFSEWindowsCompatible", 1);
                    return VerifyRegistryApply(
                        () => SystemCommandHelper.GetRegDword(RegistryHive.CurrentUser, @"System\GameConfigStore", "GameDVR_FSEBehaviorMode") == 2,
                        "Fullscreen Optimizations disabled.");
                },
                RevertWithResult = _ =>
                {
                    SystemCommandHelper.DeleteRegValue(RegistryHive.CurrentUser, @"System\GameConfigStore", "GameDVR_FSEBehaviorMode");
                    SystemCommandHelper.SetRegDword(RegistryHive.CurrentUser, @"System\GameConfigStore", "GameDVR_DXGIHonorFSEWindowsCompatible", 0);
                    return VerifyRegistryRevert(
                        () => SystemCommandHelper.GetRegDword(RegistryHive.CurrentUser, @"System\GameConfigStore", "GameDVR_FSEBehaviorMode") != 2,
                        "Fullscreen Optimizations restored.");
                }
            },
            new TweakItem
            {
                Id = "gpu_disable_dynamictick",
                Category = TweakCategory.PerformanceAndNetwork,
                Risk = TweakRisk.Moderate,
                Presets = MaxOnly,
                RequiresReboot = true,
                TitleVi = "Tắt Dynamic Tick (Ổn định Timer cho Gaming/Audio)",
                TitleEn = "Disable Dynamic Tick (bcdedit)",
                DescriptionVi = "Giữ xung nhịp timer ổn định, giảm micro-stutter trên PC cắm điện.",
                DescriptionEn = "Disables Windows dynamic timer tick for consistent frame pacing.",
                BackupTargets = [PowerTarget("DynamicTick")],
                CheckIsApplied = () =>
                {
                    var (_, output, _) = SystemCommandHelper.RunProcess("bcdedit.exe", "/enum {current}", 5_000);
                    return output.Contains("disabledynamictick", StringComparison.OrdinalIgnoreCase) &&
                           output.Contains("Yes", StringComparison.OrdinalIgnoreCase);
                },
                ApplyWithResult = _ =>
                {
                    var res = SystemCommandHelper.RunProcessResult(new ProcessRunRequest("bcdedit.exe", "/set disabledynamictick yes", TimeoutMs: 5_000));
                    if (res.ExitCode != 0)
                        return new OperationResult(res.ToExecutionStatus(), string.IsNullOrWhiteSpace(res.Error) ? res.Output : res.Error, res.ExitCode, res.WasLongRunning);
                    return new OperationResult(ExecutionStatus.RebootRequired, "disabledynamictick set to yes (reboot required).", res.ExitCode, res.WasLongRunning);
                },
                RevertWithResult = _ =>
                {
                    var res = SystemCommandHelper.RunProcessResult(new ProcessRunRequest("bcdedit.exe", "/deletevalue disabledynamictick", TimeoutMs: 5_000));
                    if (res.ExitCode != 0 &&
                        !res.Error.Contains("not found", StringComparison.OrdinalIgnoreCase) &&
                        !res.Output.Contains("not found", StringComparison.OrdinalIgnoreCase))
                    {
                        return new OperationResult(res.ToExecutionStatus(), string.IsNullOrWhiteSpace(res.Error) ? res.Output : res.Error, res.ExitCode, res.WasLongRunning);
                    }
                    return new OperationResult(ExecutionStatus.RebootRequired, "disabledynamictick removed (reboot required).", 0, res.WasLongRunning);
                }
            }
        ];
    }

    private static BackupTargetSpec RegTarget(RegistryHive hive, string subKey, string valueName) =>
        new(BackupDomain.Registry, Hive: hive, View: RegistryView.Registry64, SubKey: subKey, ValueName: valueName);

    private static BackupTargetSpec SvcTarget(string serviceName) =>
        new(BackupDomain.Service, TargetName: serviceName);

    private static BackupTargetSpec TaskTarget(string taskPath) =>
        new(BackupDomain.ScheduledTask, TargetName: taskPath);

    private static BackupTargetSpec PowerTarget(string targetName) =>
        new(BackupDomain.Power, TargetName: targetName);

    private static OperationResult ApplyServiceDisable(string serviceName)
    {
        var res = SystemCommandHelper.SetServiceStartupWithResult(serviceName, "disabled", stopNow: true);
        if (!res.IsSuccessOrReboot)
            return res;

        var qcRes = SystemCommandHelper.RunProcessResult(new ProcessRunRequest("sc.exe", $"qc \"{serviceName}\"", TimeoutMs: 10_000));
        if (qcRes.ExitCode == 0 && !string.IsNullOrWhiteSpace(qcRes.Output) &&
            !qcRes.Output.Contains("DISABLED", StringComparison.OrdinalIgnoreCase))
        {
            return new OperationResult(ExecutionStatus.Failed, $"Service '{serviceName}' StartType verification failed.", -1, res.WasLongRunning);
        }

        return res;
    }

    private static OperationResult RemoveAppxBatch(string[] patterns, AppxRemovalScope scope)
    {
        var errors = new List<string>();
        bool anyLong = false;
        foreach (var pattern in patterns)
        {
            var res = SystemCommandHelper.RemoveAppxPackage(pattern, scope);
            if (res.WasLongRunning) anyLong = true;
            if (!res.IsSuccessOrReboot)
                errors.Add($"{pattern}: {res.Message}");
        }

        if (errors.Count > 0)
            return new OperationResult(ExecutionStatus.Failed, string.Join("; ", errors), -1, anyLong);

        return new OperationResult(ExecutionStatus.Success, $"Removed {patterns.Length} AppX pattern(s) ({scope}).", 0, anyLong);
    }

    private static OperationResult VerifyRegistryApply(
        Func<bool> checkApplied,
        string successMsg,
        ProcessExecutionResult? cmdRes = null,
        bool requiresReboot = false)
    {
        if (cmdRes is not null && (cmdRes.Cancelled || cmdRes.TimedOut || (cmdRes.ExitCode != 0 && cmdRes.ExitCode != 3010 && cmdRes.ExitCode != 1641)))
        {
            return new OperationResult(
                cmdRes.ToExecutionStatus(),
                string.IsNullOrWhiteSpace(cmdRes.Error) ? cmdRes.Output : cmdRes.Error,
                cmdRes.ExitCode,
                cmdRes.WasLongRunning);
        }

        if (!checkApplied())
        {
            return new OperationResult(
                ExecutionStatus.Failed,
                "Post-action verification failed (value did not persist).",
                -1,
                cmdRes?.WasLongRunning ?? false);
        }

        bool needsReboot = requiresReboot || cmdRes?.ExitCode is 3010 or 1641;
        return new OperationResult(
            needsReboot ? ExecutionStatus.RebootRequired : ExecutionStatus.Success,
            successMsg,
            needsReboot ? 3010 : 0,
            cmdRes?.WasLongRunning ?? false);
    }

    private static OperationResult VerifyRegistryRevert(
        Func<bool> checkReverted,
        string successMsg,
        ProcessExecutionResult? cmdRes = null,
        bool requiresReboot = false)
    {
        if (cmdRes is not null && (cmdRes.Cancelled || cmdRes.TimedOut || (cmdRes.ExitCode != 0 && cmdRes.ExitCode != 3010 && cmdRes.ExitCode != 1641)))
        {
            return new OperationResult(
                cmdRes.ToExecutionStatus(),
                string.IsNullOrWhiteSpace(cmdRes.Error) ? cmdRes.Output : cmdRes.Error,
                cmdRes.ExitCode,
                cmdRes.WasLongRunning);
        }

        if (!checkReverted())
        {
            return new OperationResult(
                ExecutionStatus.Failed,
                "Post-revert verification failed.",
                -1,
                cmdRes?.WasLongRunning ?? false);
        }

        bool needsReboot = requiresReboot || cmdRes?.ExitCode is 3010 or 1641;
        return new OperationResult(
            needsReboot ? ExecutionStatus.RebootRequired : ExecutionStatus.Success,
            successMsg,
            needsReboot ? 3010 : 0,
            cmdRes?.WasLongRunning ?? false);
    }

    private static OperationResult CombineResults(params OperationResult[] results)
    {
        var failed = results.Where(r => r.Status == ExecutionStatus.Failed).ToList();
        if (failed.Count > 0)
        {
            return new OperationResult(
                ExecutionStatus.Failed,
                string.Join("; ", failed.Select(f => f.Message)),
                failed[0].ExitCode,
                results.Any(r => r.WasLongRunning));
        }

        if (results.Any(r => r.Status == ExecutionStatus.RebootRequired))
        {
            return new OperationResult(ExecutionStatus.RebootRequired, "Completed (reboot required).", 3010, results.Any(r => r.WasLongRunning));
        }

        return new OperationResult(ExecutionStatus.Success, "Completed.", 0, results.Any(r => r.WasLongRunning));
    }

    private static string? ParseFsutilDisableLastAccess(string? output)
    {
        if (string.IsNullOrWhiteSpace(output)) return null;
        var match = FsutilValueRegex().Match(output);
        return match.Success ? match.Groups[1].Value : null;
    }

    private static IEnumerable<string> ExtractGuids(string text)
    {
        foreach (Match m in GuidRegex().Matches(text))
            yield return m.Value;
    }

    [GeneratedRegex(@"[0-9a-fA-F]{8}-[0-9a-fA-F]{4}-[0-9a-fA-F]{4}-[0-9a-fA-F]{4}-[0-9a-fA-F]{12}")]
    private static partial Regex GuidRegex();

    [GeneratedRegex(@"=\s*([0-3])\b")]
    private static partial Regex FsutilValueRegex();
}
