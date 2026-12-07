using System.Globalization;
using Avalonia.Data.Converters;
using QBDrumMap.Class;

namespace QBDrumMap.Converters;

public class GetArticulationNameConverter : IValueConverter, IMultiValueConverter
{
    public object Convert(object value, Type targetType, object parameter, CultureInfo culture)
    {
        if (value is not int id || id == 0)
        {
            return string.Empty;
        }

        if (parameter is ModelBase model && model.Owner != null)
        {
            return model.Owner.Parts.SelectMany(x => x.Articulations).FirstOrDefault(x => x.ID == id)?.Name ?? string.Empty;
        }

        return string.Empty;
    }

    public object Convert(IList<object> values, Type targetType, object parameter, CultureInfo culture)
    {
        if (values == null || values.Count < 2 || values[0] is not int id || id == 0 || values[1] is not ModelBase model || model.Owner == null)
        {
            return string.Empty;
        }

        return model.Owner.Parts.SelectMany(x => x.Articulations).FirstOrDefault(x => x.ID == id)?.Name ?? string.Empty;
    }

    public object ConvertBack(object value, Type targetType, object parameter, CultureInfo culture)
    {
        throw new NotImplementedException();
    }
}
