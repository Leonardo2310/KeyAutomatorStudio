using System.Globalization;
using System.Windows.Data;
namespace KeyAutomatorStudio.UI.Converters;
public sealed class InverseBoolean : IValueConverter
{
    public object Convert(object value, Type type, object parameter, CultureInfo culture) => value is false;
    public object ConvertBack(object value, Type type, object parameter, CultureInfo culture) => throw new NotSupportedException();
}
