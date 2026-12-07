using System.Globalization;
using Avalonia.Data.Converters;
using QBDrumMap.Class.MapModels;

namespace QBDrumMap.Converters;

public class GetPartNameConverter : IValueConverter
{
    public object Convert(object value, Type targetType, object parameter, CultureInfo culture)
    {
        if (value is Articulation articulation && articulation.Owner != null)
        {
            return articulation.Owner.Parts.FirstOrDefault(x => x.Articulations.Any(a => a.ID == articulation.ID))?.Name ?? string.Empty;
        }

        if (value is ArticulationMapItem item && item.Owner != null)
        {
            return item.Owner.Parts.FirstOrDefault(x => x.Articulations.Any(a => a.ID == item.ID))?.Name ?? string.Empty;
        }

        return string.Empty;
    }

    public object ConvertBack(object value, Type targetType, object parameter, CultureInfo culture)
    {
        throw new NotImplementedException();
    }
}
