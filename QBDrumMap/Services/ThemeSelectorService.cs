using Avalonia;
using Avalonia.Controls;
using Avalonia.Media;
using Avalonia.Styling;
using Avalonia.Themes.Fluent;
using libQBAvalonia.Attributes;
using libQBAvalonia.Enums;
using QBDrumMap.Contracts.Services;

namespace QBDrumMap.Services;

[DISingleton<IThemeSelectorService>]
public class ThemeSelectorService : IThemeSelectorService
{
    public const string DefaultAccentColor = "Steel";

    // WPF版の設定を引き継げるように、名称と色はWPF版（MahApps.Metro）の23色に合わせる
    public static IReadOnlyDictionary<string, Color> AccentColors { get; } = new Dictionary<string, Color>
    {
        ["Amber"] = Color.Parse("#F0A30A"),
        ["Blue"] = Color.Parse("#0078D7"),
        ["Brown"] = Color.Parse("#825A2C"),
        ["Cobalt"] = Color.Parse("#0050EF"),
        ["Crimson"] = Color.Parse("#A20025"),
        ["Cyan"] = Color.Parse("#1BA1E2"),
        ["Emerald"] = Color.Parse("#008A00"),
        ["Green"] = Color.Parse("#60A917"),
        ["Indigo"] = Color.Parse("#6A00FF"),
        ["Lime"] = Color.Parse("#A4C400"),
        ["Magenta"] = Color.Parse("#D80073"),
        ["Mauve"] = Color.Parse("#76608A"),
        ["Olive"] = Color.Parse("#6D8764"),
        ["Orange"] = Color.Parse("#FA6800"),
        ["Pink"] = Color.Parse("#F472D0"),
        ["Purple"] = Color.Parse("#6459DF"),
        ["Red"] = Color.Parse("#E51400"),
        ["Sienna"] = Color.Parse("#A0522D"),
        ["Steel"] = Color.Parse("#647687"),
        ["Taupe"] = Color.Parse("#87794E"),
        ["Teal"] = Color.Parse("#00ABA9"),
        ["Violet"] = Color.Parse("#AA00FF"),
        ["Yellow"] = Color.Parse("#FEDE06"),
    };

    #region Methods

    public static string NormalizeAccentColor(string colorname)
    {
        return colorname != null && AccentColors.ContainsKey(colorname) ? colorname : DefaultAccentColor;
    }

    public void SetTheme(BaseTheme theme, string colorname)
    {
        var application = Application.Current;
        if (application == null)
        {
            return;
        }

        application.RequestedThemeVariant = theme == BaseTheme.Dark ? ThemeVariant.Dark : ThemeVariant.Light;

        var color = AccentColors[NormalizeAccentColor(colorname)];

        var fluent = application.Styles.OfType<FluentTheme>().FirstOrDefault();
        if (fluent == null)
        {
            return;
        }

        application.Resources["QBNavSelectedBackground"] = new SolidColorBrush(Color.FromArgb(55, color.R, color.G, color.B));

        fluent.Palettes[ThemeVariant.Light] = new ColorPaletteResources { Accent = color };
        fluent.Palettes[ThemeVariant.Dark] = new ColorPaletteResources { Accent = color };
    }

    #endregion
}
