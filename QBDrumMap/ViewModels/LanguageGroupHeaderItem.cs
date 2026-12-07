#nullable enable

using System.ComponentModel;
using libQBAvalonia.Localization;

namespace QBDrumMap.ViewModels;

public sealed class LanguageGroupHeaderItem : INotifyPropertyChanged
{
    public static readonly LanguageGroupHeaderItem BuiltIn = new("QBDrumMap.Resources.BuiltInLanguages");

    public static readonly LanguageGroupHeaderItem LanguagePacks = new("QBDrumMap.Resources.LanguagePacks");

    public event PropertyChangedEventHandler? PropertyChanged;

    private readonly string _key;

    private LanguageGroupHeaderItem(string key)
    {
        _key = key;

        LocalizationManager.Instance.PropertyChanged += (sender, e) =>
        {
            PropertyChanged?.Invoke(this, new PropertyChangedEventArgs(nameof(DisplayName)));
        };
    }

    public string Code => string.Empty;

    public bool IsSelectable => false;

    public string DisplayName
    {
        get
        {
            return LocalizationManager.Instance[_key] ?? _key;
        }
    }
}
