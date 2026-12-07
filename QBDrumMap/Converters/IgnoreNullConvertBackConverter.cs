#nullable enable

using System.Globalization;
using Avalonia.Data;
using Avalonia.Data.Converters;

namespace QBDrumMap.Converters;

// ComboBoxは初期化・ItemsSource更新時に一時的にSelectedValueをnullへ戻す。
// その値をモデルへ書き戻すとDirty誤判定を招くため、null書き戻しだけを無視する。
// 空文字列など実在するキーはそのまま通す。
public class IgnoreNullConvertBackConverter : IValueConverter
{
    public object? Convert(object? value, Type targetType, object? parameter, CultureInfo culture)
    {
        return value;
    }

    public object? ConvertBack(object? value, Type targetType, object? parameter, CultureInfo culture)
    {
        return value ?? BindingOperations.DoNothing;
    }
}