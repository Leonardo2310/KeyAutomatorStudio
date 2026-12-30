using System.Globalization;
using System.Windows;
using System.Windows.Data;

namespace KeyAutomatorStudio.UI.Converters;

public sealed class PageVisibility : IValueConverter
{
    public object Convert(object value, Type target, object parameter, CultureInfo culture) =>
        value.ToString() == parameter.ToString() ? Visibility.Visible : Visibility.Collapsed;
    public object ConvertBack(object value, Type target, object parameter, CultureInfo culture) =>
        throw new NotSupportedException();
}
