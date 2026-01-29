using System.Globalization;
using System.Windows;
using System.Windows.Data;
using System.Windows.Media;

namespace Zapdos;

/// <summary>
/// Converts flow status string to background color.
/// Receiving -> Green
/// No data -> Yellow
/// Others -> White
/// </summary>
public class StatusToBackgroundConverter : IValueConverter
{
    private static readonly SolidColorBrush ReceivingBrush = new(Color.FromRgb(200, 230, 201)); // Light green (#C8E6C9)
    private static readonly SolidColorBrush NoDataBrush = new(Color.FromRgb(255, 248, 225));    // Balanced light yellow (#FFF8E1)
    private static readonly SolidColorBrush DefaultBrush = new(Colors.White);

    public object Convert(object value, Type targetType, object parameter, CultureInfo culture)
    {
        if (value is string status)
        {
            if (string.Equals(status, "Recebendo", StringComparison.OrdinalIgnoreCase))
                return ReceivingBrush;

            if (string.Equals(status, "Sem dados", StringComparison.OrdinalIgnoreCase))
                return NoDataBrush;
        }
        return DefaultBrush;
    }

    public object ConvertBack(object value, Type targetType, object parameter, CultureInfo culture)
    {
        throw new NotImplementedException();
    }
}

/// <summary>
/// Inverts a boolean value.
/// </summary>
public class InverseBoolConverter : IValueConverter
{
    public object Convert(object value, Type targetType, object parameter, CultureInfo culture)
    {
        if (value is bool b)
            return !b;
        return true;
    }

    public object ConvertBack(object value, Type targetType, object parameter, CultureInfo culture)
    {
        if (value is bool b)
            return !b;
        return false;
    }
}

/// <summary>
/// Converts flow status to display text.
/// </summary>
public class StatusToTextConverter : IValueConverter
{
    public object Convert(object value, Type targetType, object parameter, CultureInfo culture)
    {
        if (value is string status)
            return $"Status: {status}";
        return "Status: --";
    }

    public object ConvertBack(object value, Type targetType, object parameter, CultureInfo culture)
    {
        throw new NotImplementedException();
    }
}

/// <summary>
/// Converts boolean to Visibility.
/// </summary>
public class BoolToVisibilityConverter : IValueConverter
{
    public object Convert(object value, Type targetType, object parameter, CultureInfo culture)
    {
        if (value is bool b && b)
            return Visibility.Visible;
        return Visibility.Collapsed;
    }

    public object ConvertBack(object value, Type targetType, object parameter, CultureInfo culture)
    {
        if (value is Visibility v)
            return v == Visibility.Visible;
        return false;
    }
}
