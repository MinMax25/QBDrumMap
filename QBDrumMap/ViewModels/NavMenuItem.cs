using System.ComponentModel;
using Avalonia;
using Avalonia.Media;
using CommunityToolkit.Mvvm.ComponentModel;
using libQBAvalonia.Localization;

namespace QBDrumMap.ViewModels;

public partial class NavMenuItem : ObservableObject
{
    private readonly string _localizationKey;

    private readonly string _fallback;

    public bool IsSeparator { get; }

    public bool IsItem => !IsSeparator;

    private readonly string _iconKey;

    public Geometry Icon
    {
        get
        {
            if (Application.Current is { } app && _iconKey is { } key &&
                app.TryGetResource(key, app.ActualThemeVariant, out var icon))
            {
                return (Geometry)icon;
            }

            return null;
        }
    }

    public Type TargetPageType { get; }

    public string Label => LocalizationManager.Instance[_localizationKey] ?? _fallback;

    private NavMenuItem(bool isSeparator, string localizationKey, string fallback, string iconKey, Type targetPageType)
    {
        IsSeparator = isSeparator;
        _localizationKey = localizationKey;
        _fallback = fallback;
        _iconKey = iconKey;
        TargetPageType = targetPageType;

        if (!isSeparator)
        {
            LocalizationManager.Instance.PropertyChanged += OnLocalizationChanged;
        }
    }

    public static NavMenuItem CreateSeparator()
    {
        return new NavMenuItem(true, string.Empty, string.Empty, default, null);
    }

    public static NavMenuItem Create(string localizationKey, string fallback, string iconKey, Type targetPageType)
    {
        return new NavMenuItem(false, localizationKey, fallback, iconKey, targetPageType);
    }

    private void OnLocalizationChanged(object sender, PropertyChangedEventArgs e)
    {
        OnPropertyChanged(nameof(Label));
    }
}
