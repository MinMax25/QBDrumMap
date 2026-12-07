#nullable enable

using System.Globalization;
using Avalonia.Data.Converters;
using Avalonia.Media.Imaging;

namespace QBDrumMap.Converters;

public class FlagConverter : IValueConverter
{
    public object? Convert(object? value, Type targetType, object? parameter, CultureInfo culture)
    {
        if (value is not string cultureName)
        {
            return null;
        }

        if (FlagImageProvider.Resolve(cultureName) is not string path)
        {
            return null;
        }

        return new Bitmap(path);
    }

    public object? ConvertBack(object? value, Type targetType, object? parameter, CultureInfo culture)
    {
        throw new NotSupportedException();
    }
}
