using System.Collections.ObjectModel;
using Avalonia.Media;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using libQBAvalonia.Attributes;
using libQBAvalonia.DialogServices;
using libQBAvalonia.Localization;
using QBDrumMap.Class.MapModels;
using QBDrumMap.Contracts.Services;
using QBDrumMap.Models;
using QBDrumMap.Services;
using QBDrumMap.Views;

namespace QBDrumMap.ViewModels;

[DIPage<SettingPage>]
public partial class SettingViewModel : ViewModelBase
{
    #region Fields

    private readonly ISettingService _settingService;
    private readonly IDialogService _dialog;

    [ObservableProperty]
    private ObservableCollection<PartNameAlias> _selectedPartNameDictionaryEntries = new();

    [ObservableProperty]
    private PartNameAlias _selectedPartNameDictionaryEntry;

    #endregion

    #region Properties

    public ISettingService Setting
    {
        get
        {
            return _settingService;
        }
    }

    public IReadOnlyList<Pages> StartUpPageChoices { get; } =
    [
        Pages.PluginPage,
        Pages.PartsPage,
        Pages.ArticulationsPage,
        Pages.ExportPage,
        Pages.ConvertMidiPage
    ];

    public ObservableCollection<PartNameAlias> PartNameDictionary => Setting.PartNameDictionary;

    public string SelectedLanguageCode
    {
        get
        {
            return Setting.Language;
        }
        set
        {
            if (!string.IsNullOrEmpty(value))
            {
                Setting.Language = value;
            }

            OnPropertyChanged();
        }
    }

    public string SelectedAccentColor
    {
        get
        {
            return Setting.ThemeColor;
        }
        set
        {
            // 選択欄は画面を離れる際などにnullを書き戻すため、設定へは反映しない
            if (!string.IsNullOrEmpty(value))
            {
                Setting.ThemeColor = value;
            }

            OnPropertyChanged();
        }
    }

    public Dictionary<string, Brush> AccentColors { get; set; }

    private static readonly Dictionary<string, string> DisplayNameOverrides = new()
    {
        ["zh-TW"] = "繁體中文",
        ["zh-CN"] = "简体中文",
        ["ko-KR"] = "한국어",
        ["es-ES"] = "Español",
        ["pt-BR"] = "Português (Brasil)",
        ["de-DE"] = "Deutsch",
        ["fr-FR"] = "Français",
    };

    private static readonly string[] BuiltInOrder = { "ja-JP", "en-US" };

    public IReadOnlyList<object> AvailableLanguages
    {
        get
        {
            var languages = LocalizationManager.Instance.AvailableLanguages
                .Select(l =>
                {
                    return DisplayNameOverrides.TryGetValue(l.Code, out var name)
                        ? new LanguageInfo { Code = l.Code, DisplayName = name, IsBuiltIn = l.IsBuiltIn }
                        : l;
                })
                .ToList();

            var builtIn = BuiltInOrder
                .Select(code =>
                {
                    return languages.FirstOrDefault(l => l.Code == code);
                })
                .Where(l => l != null)
                .ToList();

            var external = languages
                .Where(l => l.IsBuiltIn == false)
                .OrderBy(l => l.DisplayName, StringComparer.Ordinal)
                .ToList();

            var result = new List<object>();

            if (builtIn.Count > 0)
            {
                result.Add(LanguageGroupHeaderItem.BuiltIn);
                result.AddRange(builtIn);
            }

            if (external.Count > 0)
            {
                result.Add(LanguageGroupHeaderItem.LanguagePacks);
                result.AddRange(external);
            }

            return result;
        }
    }

    #endregion

    #region ctor

    public SettingViewModel(ISettingService settingService, IDialogService dialog)
    {
        _settingService = settingService;
        _dialog = dialog;
        AccentColors = ThemeSelectorService.AccentColors
            .OrderBy(x => x.Key, StringComparer.Ordinal)
            .ToDictionary(x => x.Key, x => (Brush)new SolidColorBrush(x.Value));
    }

    #endregion

    #region Commands

    [RelayCommand]
    private async Task SelectCubaseInstallPathAsync()
    {
        var result = await _dialog.ShowSelectFolderDialog(
            Text("Setting_CubaseInstallPath", "Cubase Install Path"),
            Setting.CubaseInstallPath);

        if (!string.IsNullOrWhiteSpace(result))
        {
            Setting.CubaseInstallPath = result;
        }
    }

    [RelayCommand]
    private void AddPartNameDictionaryEntry()
    {
        var entry = new PartNameAlias
        {
            CanonicalName = string.Empty,
            Aliases = string.Empty
        };

        PartNameDictionary.Add(entry);
        SelectedPartNameDictionaryEntry = entry;
    }

    [RelayCommand]
    private async Task DeleteSelectedPartNameDictionaryEntriesAsync()
    {
        var targets = GetEffectiveSelection().ToArray();
        if (targets.Length == 0)
        {
            return;
        }

        string names = string.Join(", ", targets.Select(x => x.CanonicalName));
        string message = string.Format(
            Text("Message_Command_Delete", "Delete {0}: {1}?"),
            NameText("PartNameAlias", "Part Name Alias"),
            names);

        if (await _dialog.ShowConfirmAsync(message, Text("Title_Command_Delete", "Delete")) != true)
        {
            return;
        }

        foreach (var entry in targets)
        {
            PartNameDictionary.Remove(entry);
        }

        SelectedPartNameDictionaryEntries.Clear();
        SelectedPartNameDictionaryEntry = null;
    }

    [RelayCommand]
    private async Task ResetPartNameDictionaryAsync()
    {
        string message = string.Format(
            Text("Message_Command_Reset", "Reset {0} to its defaults? Your changes will be lost."),
            NameText("PartNameAlias", "Part Name Alias"));

        if (await _dialog.ShowConfirmAsync(message, Text("Title_Command_Reset", "Reset")) != true)
        {
            return;
        }

        SelectedPartNameDictionaryEntries.Clear();
        SelectedPartNameDictionaryEntry = null;
        Setting.ResetPartNameDictionary();
    }

    private IReadOnlyList<PartNameAlias> GetEffectiveSelection()
    {
        if (SelectedPartNameDictionaryEntries != null && SelectedPartNameDictionaryEntries.Count > 0)
        {
            return SelectedPartNameDictionaryEntries.ToList();
        }

        if (SelectedPartNameDictionaryEntry != null)
        {
            return [SelectedPartNameDictionaryEntry];
        }

        return [];
    }

    private static string Text(string key, string fallback)
        => LocalizationManager.Instance[$"QBDrumMap.Resources.{key}"] ?? fallback;

    private static string NameText(string key, string fallback)
        => LocalizationManager.Instance[$"QBDrumMap.Name.{key}"] ?? fallback;

    protected override void Dispose(bool disposing)
    {
        if (disposing)
        {
            SelectedPartNameDictionaryEntries.Clear();
        }

        base.Dispose(disposing);
    }

    #endregion
}
