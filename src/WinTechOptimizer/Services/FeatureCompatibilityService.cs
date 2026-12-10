using WinTechOptimizer.Models;

namespace WinTechOptimizer.Services;

public static class FeatureCompatibilityService
{
    public static CompatibilityResult Evaluate(string tweakId, SystemCapabilities caps)
    {
        return tweakId switch
        {
            "gpu_hags" => CheckHags(caps),
            "gpu_disable_mpo" => CheckMpo(caps),
            "ui_win11_classic_menu" => CheckWin11Only(
                caps,
                "Menu chuột phải cổ điển chỉ áp dụng cho Windows 11 (Build >= 22000).",
                "Classic Context Menu is only applicable to Windows 11 (Build >= 22000)."),
            "ui_taskbar_win11_align" or "ui_taskbar_win11_chat" => CheckWin11Only(
                caps,
                "Tinh chỉnh Taskbar này chỉ hỗ trợ Windows 11 (Build >= 22000).",
                "This Taskbar tweak is only supported on Windows 11 (Build >= 22000)."),
            "gpu_nvidia_telemetry" => CheckNvidiaTelemetry(caps),
            "bloat_cortana" => CheckCortana(caps),
            "bloat_copilot" => CheckCopilot(caps),
            "sec_disable_defender_policy" => CheckDefenderPolicy(caps),
            _ => CompatibilityResult.Ok()
        };
    }

    public static CompatibilityResult Evaluate(TweakItem item, SystemCapabilities caps)
    {
        if (item.CheckCompatibility is not null)
            return item.CheckCompatibility(caps);

        return Evaluate(item.Id, caps);
    }

    public static void RefreshCatalogCompatibility(IEnumerable<TweakItem> tweaks, SystemCapabilities caps, IReadOnlyCollection<string>? runningProcessNames = null)
    {
        var runningSet = runningProcessNames is null
            ? null
            : new HashSet<string>(runningProcessNames, StringComparer.OrdinalIgnoreCase);

        foreach (var tweak in tweaks)
        {
            tweak.Compatibility = Evaluate(tweak, caps);

            if (runningSet is not null && tweak.WatchedProcessNames.Length > 0)
            {
                tweak.IsWatchedSoftwareRunning = tweak.WatchedProcessNames.Any(p => runningSet.Contains(p));
            }
            else
            {
                tweak.IsWatchedSoftwareRunning = false;
            }
        }
    }

    private static CompatibilityResult CheckHags(SystemCapabilities caps)
    {
        if (caps.OsBuildNumber < 19041)
        {
            return new CompatibilityResult(
                CompatibilityStatus.Unsupported,
                $"HAGS yêu cầu Windows 10 2004+ (Build >= 19041). Hiện tại: Build {caps.OsBuildNumber}.",
                $"HAGS requires Windows 10 2004+ (Build >= 19041). Current: Build {caps.OsBuildNumber}.");
        }

        if (caps.HasBasicDisplayOnly)
        {
            return new CompatibilityResult(
                CompatibilityStatus.Unsupported,
                "Không thể bật HAGS khi hệ thống chỉ có Microsoft Basic Display Adapter (chưa cài driver GPU).",
                "HAGS cannot be enabled on Microsoft Basic Display Adapter (install a GPU driver first).");
        }

        if (caps.IsVirtualMachine)
        {
            return new CompatibilityResult(
                CompatibilityStatus.Unsupported,
                "HAGS không được hỗ trợ trên GPU ảo hóa (Virtual Machine).",
                "HAGS is not supported on virtual machine display adapters.");
        }

        if (!caps.SupportsHags && caps.WddmVersion is < 2.7)
        {
            return new CompatibilityResult(
                CompatibilityStatus.Unsupported,
                $"HAGS yêu cầu driver GPU hỗ trợ WDDM >= 2.7 (phát hiện WDDM {caps.WddmVersion:0.0}).",
                $"HAGS requires a WDDM >= 2.7 GPU driver (detected WDDM {caps.WddmVersion:0.0}).");
        }

        if (!caps.SupportsHags)
        {
            return new CompatibilityResult(
                CompatibilityStatus.Unsupported,
                "GPU / driver hiện tại không đáp ứng điều kiện hỗ trợ HAGS (WDDM 2.7+).",
                "Current GPU / driver does not meet HAGS prerequisites (WDDM 2.7+).");
        }

        return CompatibilityResult.Ok();
    }

    private static CompatibilityResult CheckMpo(SystemCapabilities caps)
    {
        if (caps.OsBuildNumber < 19041)
        {
            return new CompatibilityResult(
                CompatibilityStatus.Unsupported,
                $"Tắt MPO yêu cầu Windows 10 2004+ (Build >= 19041). Hiện tại: Build {caps.OsBuildNumber}.",
                $"Disabling MPO requires Windows 10 2004+ (Build >= 19041). Current: Build {caps.OsBuildNumber}.");
        }

        if (caps.HasBasicDisplayOnly)
        {
            return new CompatibilityResult(
                CompatibilityStatus.Unsupported,
                "Không áp dụng MPO khi hệ thống chỉ đang dùng Microsoft Basic Display Adapter.",
                "MPO tweak is not applicable with Microsoft Basic Display Adapter only.");
        }

        return CompatibilityResult.Ok();
    }

    private static CompatibilityResult CheckWin11Only(SystemCapabilities caps, string reasonVi, string reasonEn)
    {
        if (caps.OsBuildNumber < 22000)
            return new CompatibilityResult(CompatibilityStatus.Unsupported, reasonVi, reasonEn);

        return CompatibilityResult.Ok();
    }

    private static CompatibilityResult CheckNvidiaTelemetry(SystemCapabilities caps)
    {
        if (!caps.HasNvidiaGpu)
        {
            return new CompatibilityResult(
                CompatibilityStatus.Unsupported,
                "Không phát hiện GPU NVIDIA trên hệ thống.",
                "No NVIDIA GPU detected on this system.");
        }

        if (!caps.ExistingServices.Contains("NvTelemetryContainer"))
        {
            return new CompatibilityResult(
                CompatibilityStatus.Unsupported,
                "Dịch vụ NvTelemetryContainer không tồn tại trên máy (có thể driver sạch không cài Telemetry).",
                "NvTelemetryContainer service is not installed on this system.");
        }

        return CompatibilityResult.Ok();
    }

    private static CompatibilityResult CheckCortana(SystemCapabilities caps)
    {
        if (caps.OsBuildNumber >= 22621)
        {
            return new CompatibilityResult(
                CompatibilityStatus.Warning,
                "Windows 11 22H2+ đã gỡ bỏ Cortana mặc định; tinh chỉnh chỉ ghi Policy dự phòng.",
                "Windows 11 22H2+ already deprecated Cortana; this tweak applies policy only.");
        }

        return CompatibilityResult.Ok();
    }

    private static CompatibilityResult CheckCopilot(SystemCapabilities caps)
    {
        if (caps.OsBuildNumber < 19045)
        {
            return new CompatibilityResult(
                CompatibilityStatus.Unsupported,
                $"Windows Copilot yêu cầu Windows 10 22H2 (19045+) hoặc Windows 11 (22621+). Hiện tại: Build {caps.OsBuildNumber}.",
                $"Windows Copilot requires Windows 10 22H2 (19045+) or Windows 11 (22621+). Current: Build {caps.OsBuildNumber}.");
        }

        if (caps.OsBuildNumber < 22621)
        {
            return new CompatibilityResult(
                CompatibilityStatus.Warning,
                "Trên Windows 10 22H2, Copilot chỉ khả dụng nếu đã bật bản cập nhật tính năng tương ứng.",
                "On Windows 10 22H2, Copilot policy applies only if the Copilot update is installed.");
        }

        return CompatibilityResult.Ok();
    }

    private static CompatibilityResult CheckDefenderPolicy(SystemCapabilities caps)
    {
        if (caps.IsDefenderTamperProtected)
        {
            return new CompatibilityResult(
                CompatibilityStatus.Warning,
                "Tamper Protection đang BẬT: Windows sẽ bỏ qua hoặc chặn ghi policy tắt Defender cho đến khi bạn tắt Tamper Protection trong Windows Security.",
                "Tamper Protection is ON: Windows will ignore or block Defender disable policies until Tamper Protection is turned off in Windows Security.");
        }

        return CompatibilityResult.Ok();
    }
}
