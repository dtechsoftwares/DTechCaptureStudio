using System.Globalization;
using System.Windows.Data;

namespace DTechCaptureStudio.App.Converters;

/// <summary>Turns true into false and back, for enabling controls while something is not running.</summary>
public sealed class InverseBooleanConverter : IValueConverter
{
    public object Convert(object value, Type targetType, object parameter, CultureInfo culture) => value is not true;

    public object ConvertBack(object value, Type targetType, object parameter, CultureInfo culture) => value is not true;
}
