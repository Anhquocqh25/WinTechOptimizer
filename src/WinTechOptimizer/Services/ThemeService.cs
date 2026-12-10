using System.Windows;
using System.Windows.Media;

namespace WinTechOptimizer.Services;

public static class ThemeService
{
    public static bool IsDark { get; private set; }

    public static void ApplyTheme(bool dark)
    {
        IsDark = dark;
        var res = Application.Current.Resources;

        if (dark)
        {
            SetBrush(res, "BgPrimary", "#18181B");
            SetBrush(res, "BgSidebar", "#202024");
            SetBrush(res, "BgCard", "#242429");
            SetBrush(res, "BgCardHover", "#2E2E35");
            SetBrush(res, "BorderSubtle", "#34343D");
            SetBrush(res, "AccentBlue", "#60A5FA");
            SetBrush(res, "AccentBlueHover", "#3B82F6");
            SetBrush(res, "AccentBlueSoft", "#1E293B");
            SetBrush(res, "AccentGreen", "#34D399");
            SetBrush(res, "AccentRed", "#F87171");
            SetBrush(res, "TextPrimary", "#F4F4F5");
            SetBrush(res, "TextSecondary", "#A1A1AA");
            SetBrush(res, "LogBg", "#111114");
            SetBrush(res, "LogFg", "#D4D4D8");
            SetBrush(res, "WarningBg", "#2D1B1E");
            SetBrush(res, "WarningBorder", "#7F1D1D");
            SetBrush(res, "WarningFg", "#FCA5A5");
        }
        else
        {
            SetBrush(res, "BgPrimary", "#F3F4F6");
            SetBrush(res, "BgSidebar", "#F9FAFB");
            SetBrush(res, "BgCard", "#FFFFFF");
            SetBrush(res, "BgCardHover", "#F3F4F6");
            SetBrush(res, "BorderSubtle", "#E5E7EB");
            SetBrush(res, "AccentBlue", "#0067C0");
            SetBrush(res, "AccentBlueHover", "#005A9E");
            SetBrush(res, "AccentBlueSoft", "#EBF3FC");
            SetBrush(res, "AccentGreen", "#059669");
            SetBrush(res, "AccentRed", "#DC2626");
            SetBrush(res, "TextPrimary", "#111827");
            SetBrush(res, "TextSecondary", "#6B7280");
            SetBrush(res, "LogBg", "#F8FAFC");
            SetBrush(res, "LogFg", "#334155");
            SetBrush(res, "WarningBg", "#FEF2F2");
            SetBrush(res, "WarningBorder", "#FCA5A5");
            SetBrush(res, "WarningFg", "#B91C1C");
        }
    }

    private static void SetBrush(ResourceDictionary res, string key, string hex)
    {
        var color = (Color)ColorConverter.ConvertFromString(hex);
        res[key] = new SolidColorBrush(color);
    }
}
