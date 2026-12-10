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
