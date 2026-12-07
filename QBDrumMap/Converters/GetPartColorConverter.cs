using System.Globalization;
using Avalonia.Data.Converters;
using Avalonia.Media;
using QBDrumMap.Class.MapModels;
using QBDrumMap.Class.StudioOne;

namespace QBDrumMap.Converters;

public class GetPartColorConverter : IValueConverter
{
    public object Convert(object value, Type targetType, object parameter, CultureInfo culture)
    {
        if (value is Articulation articulation && articulation.Owner != null)
        {
            var col = articulation.Owner.Parts.FirstOrDefault(x => x.Articulations.Any(a => a.ID == articulation.ID))?.Color;
            return new SolidColorBrush(StudioOneColorConverter.GetStudioOneColor(col));
        }

        if (value is ArticulationMapItem item && item.Owner != null)
        {
            var col = item.Owner.Parts.FirstOrDefault(x => x.Articulations.Any(a => a.ID == item.ID))?.Color;
            return new SolidColorBrush(StudioOneColorConverter.GetStudioOneColor(col));
        }

        return new SolidColorBrush(StudioOneColorConverter.GetStudioOneColor(null));
    }

    public object ConvertBack(object value, Type targetType, object parameter, CultureInfo culture)
    {
        throw new NotImplementedException();
    }
}
