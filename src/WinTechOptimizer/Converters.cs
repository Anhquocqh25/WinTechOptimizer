using System.Globalization;
using System.Windows;
using System.Windows.Data;
using System.Windows.Media;
using WinTechOptimizer.Models;
using WinTechOptimizer.Services;

namespace WinTechOptimizer;

public sealed class BoolToAppliedTextConverter : IValueConverter
{
    public object Convert(object value, Type targetType, object parameter, CultureInfo culture)
        => value is true ? Loc.Instance.T("Đã bật", "Applied") : Loc.Instance.T("Mặc định", "Default");

    public object ConvertBack(object value, Type targetType, object parameter, CultureInfo culture) => throw new NotSupportedException();
}

public sealed class BoolToActionTextConverter : IValueConverter
{
    public object Convert(object value, Type targetType, object parameter, CultureInfo culture)
        => value is true ? Loc.Instance.T("Hoàn tác", "Revert") : Loc.Instance.T("Áp dụng", "Apply");

    public object ConvertBack(object value, Type targetType, object parameter, CultureInfo culture) => throw new NotSupportedException();
}

public sealed class BoolToAppliedBgConverter : IValueConverter
{
    public object Convert(object value, Type targetType, object parameter, CultureInfo culture)
        => value is true
            ? new SolidColorBrush(Color.FromRgb(236, 253, 245)) // #ECFDF5
            : new SolidColorBrush(Color.FromRgb(243, 244, 246)); // #F3F4F6

    public object ConvertBack(object value, Type targetType, object parameter, CultureInfo culture) => throw new NotSupportedException();
}

public sealed class BoolToAppliedFgConverter : IValueConverter
{
    public object Convert(object value, Type targetType, object parameter, CultureInfo culture)
        => value is true
            ? new SolidColorBrush(Color.FromRgb(4, 120, 87))   // #047857
            : new SolidColorBrush(Color.FromRgb(107, 114, 128)); // #6B7280

    public object ConvertBack(object value, Type targetType, object parameter, CultureInfo culture) => throw new NotSupportedException();
}

public sealed class RiskToBgConverter : IValueConverter
{
    public object Convert(object value, Type targetType, object parameter, CultureInfo culture) => value switch
    {
        TweakRisk.Safe => new SolidColorBrush(Color.FromRgb(239, 246, 255)),     // #EFF6FF
        TweakRisk.Moderate => new SolidColorBrush(Color.FromRgb(255, 251, 235)), // #FFFBEB
        TweakRisk.Advanced => new SolidColorBrush(Color.FromRgb(254, 242, 242)), // #FEF2F2
        _ => new SolidColorBrush(Color.FromRgb(243, 244, 246))
    };

    public object ConvertBack(object value, Type targetType, object parameter, CultureInfo culture) => throw new NotSupportedException();
}

public sealed class RiskToFgConverter : IValueConverter
{
    public object Convert(object value, Type targetType, object parameter, CultureInfo culture) => value switch
    {
        TweakRisk.Safe => new SolidColorBrush(Color.FromRgb(29, 78, 216)),     // #1D4ED8
        TweakRisk.Moderate => new SolidColorBrush(Color.FromRgb(180, 83, 9)),  // #B45309
        TweakRisk.Advanced => new SolidColorBrush(Color.FromRgb(185, 28, 28)), // #B91C1C
        _ => new SolidColorBrush(Color.FromRgb(75, 85, 99))
    };

    public object ConvertBack(object value, Type targetType, object parameter, CultureInfo culture) => throw new NotSupportedException();
}

public sealed class InverseBoolConverter : IValueConverter
{
    public object Convert(object value, Type targetType, object parameter, CultureInfo culture) => value is false;
    public object ConvertBack(object value, Type targetType, object parameter, CultureInfo culture) => throw new NotSupportedException();
}

public sealed class BoolToVisibilityConverter : IValueConverter
{
    public object Convert(object value, Type targetType, object parameter, CultureInfo culture)
        => value is true ? Visibility.Visible : Visibility.Collapsed;
    public object ConvertBack(object value, Type targetType, object parameter, CultureInfo culture) => throw new NotSupportedException();
}

public sealed class CompatibilityToBgConverter : IValueConverter
{
    public object Convert(object value, Type targetType, object parameter, CultureInfo culture) => value switch
    {
        CompatibilityResult { Status: CompatibilityStatus.Unsupported } => new SolidColorBrush(Color.FromRgb(254, 242, 242)),
        CompatibilityResult { Status: CompatibilityStatus.Warning } => new SolidColorBrush(Color.FromRgb(255, 251, 235)),
        _ => new SolidColorBrush(Color.FromRgb(243, 244, 246))
    };

    public object ConvertBack(object value, Type targetType, object parameter, CultureInfo culture) => throw new NotSupportedException();
}

public sealed class CompatibilityToBorderConverter : IValueConverter
{
    public object Convert(object value, Type targetType, object parameter, CultureInfo culture) => value switch
    {
        CompatibilityResult { Status: CompatibilityStatus.Unsupported } => new SolidColorBrush(Color.FromRgb(252, 165, 165)),
        CompatibilityResult { Status: CompatibilityStatus.Warning } => new SolidColorBrush(Color.FromRgb(252, 211, 77)),
        _ => new SolidColorBrush(Color.FromRgb(229, 231, 235))
    };

    public object ConvertBack(object value, Type targetType, object parameter, CultureInfo culture) => throw new NotSupportedException();
}

public sealed class CompatibilityToFgConverter : IValueConverter
{
    public object Convert(object value, Type targetType, object parameter, CultureInfo culture) => value switch
    {
        CompatibilityResult { Status: CompatibilityStatus.Unsupported } => new SolidColorBrush(Color.FromRgb(185, 28, 28)),
        CompatibilityResult { Status: CompatibilityStatus.Warning } => new SolidColorBrush(Color.FromRgb(180, 83, 9)),
        _ => new SolidColorBrush(Color.FromRgb(75, 85, 99))
    };

    public object ConvertBack(object value, Type targetType, object parameter, CultureInfo culture) => throw new NotSupportedException();
}

public sealed class ExecutionStatusToVisibilityConverter : IValueConverter
{
    public object Convert(object value, Type targetType, object parameter, CultureInfo culture)
        => value is ExecutionStatus st && st != ExecutionStatus.Success ? Visibility.Visible : Visibility.Collapsed;

    public object ConvertBack(object value, Type targetType, object parameter, CultureInfo culture) => throw new NotSupportedException();
}

public sealed class ExecutionStatusToTextConverter : IValueConverter
{
    public object Convert(object value, Type targetType, object parameter, CultureInfo culture) => value switch
    {
        ExecutionStatus.Failed => Loc.Instance.T("Thất bại", "Failed"),
        ExecutionStatus.Skipped => Loc.Instance.T("Đã bỏ qua", "Skipped"),
        ExecutionStatus.RebootRequired => Loc.Instance.T("Cần Reboot", "Reboot Required"),
        ExecutionStatus.Cancelled => Loc.Instance.T("Đã hủy", "Cancelled"),
        _ => string.Empty
    };

    public object ConvertBack(object value, Type targetType, object parameter, CultureInfo culture) => throw new NotSupportedException();
}

public sealed class ExecutionStatusToBgConverter : IValueConverter
{
    public object Convert(object value, Type targetType, object parameter, CultureInfo culture) => value switch
    {
        ExecutionStatus.Failed => new SolidColorBrush(Color.FromRgb(254, 242, 242)),
        ExecutionStatus.RebootRequired => new SolidColorBrush(Color.FromRgb(255, 251, 235)),
        ExecutionStatus.Skipped => new SolidColorBrush(Color.FromRgb(241, 245, 249)),
        ExecutionStatus.Cancelled => new SolidColorBrush(Color.FromRgb(243, 244, 246)),
        _ => new SolidColorBrush(Color.FromRgb(236, 253, 245))
    };

    public object ConvertBack(object value, Type targetType, object parameter, CultureInfo culture) => throw new NotSupportedException();
}

public sealed class ExecutionStatusToFgConverter : IValueConverter
{
    public object Convert(object value, Type targetType, object parameter, CultureInfo culture) => value switch
    {
        ExecutionStatus.Failed => new SolidColorBrush(Color.FromRgb(185, 28, 28)),
        ExecutionStatus.RebootRequired => new SolidColorBrush(Color.FromRgb(180, 83, 9)),
        ExecutionStatus.Skipped => new SolidColorBrush(Color.FromRgb(71, 85, 105)),
        ExecutionStatus.Cancelled => new SolidColorBrush(Color.FromRgb(107, 114, 128)),
        _ => new SolidColorBrush(Color.FromRgb(4, 120, 87))
    };

    public object ConvertBack(object value, Type targetType, object parameter, CultureInfo culture) => throw new NotSupportedException();
}

public sealed class AppxScopeBoolConverter : IValueConverter
{
    public object Convert(object value, Type targetType, object parameter, CultureInfo culture)
    {
        if (value is not AppxRemovalScope scope || parameter is not string target) return false;
        return Enum.TryParse<AppxRemovalScope>(target, out var expected) && scope == expected;
    }

    public object ConvertBack(object value, Type targetType, object parameter, CultureInfo culture)
    {
        if (value is true && parameter is string target && Enum.TryParse<AppxRemovalScope>(target, out var parsed))
            return parsed;
        return Binding.DoNothing;
    }
}

public sealed class NullToVisibilityConverter : IValueConverter
{
    public object Convert(object value, Type targetType, object parameter, CultureInfo culture)
        => value is not null ? Visibility.Visible : Visibility.Collapsed;

    public object ConvertBack(object value, Type targetType, object parameter, CultureInfo culture) => throw new NotSupportedException();
}
