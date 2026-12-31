using System.Collections.ObjectModel;
using System.Globalization;
using CommunityToolkit.Mvvm.ComponentModel;
using libQBAvalonia.Attributes;
using libQBAvalonia.Enums;
using libQBAvalonia.Settings;
using QBDrumMap.Class.Cubase;
using QBDrumMap.Class.Enums;
using QBDrumMap.Class.MapModels;
using QBDrumMap.Contracts.Services;
using QBDrumMap.Models;

namespace QBDrumMap.Services;

[DISingleton<ISettingService>]
public partial class SettingService : ObservableObject, ISettingService
{
    #region Fields

    private readonly ISettingStore<AppSettings> SettingStore;

    private readonly IThemeSelectorService ThemeSelector;

    private readonly IMidiService _midiService;

    public const string DefaultLanguage = "en-US";

    private bool isLoaded;

    private bool _isExtendedProgramChange;

    [ObservableProperty]
    private BaseTheme baseTheme = BaseTheme.Dark;

    [ObservableProperty]
    private string themeColor = "Steel";

    [ObservableProperty]
    private string language = DefaultLanguage;

    [ObservableProperty]
    private Pages startUpPage = Pages.PluginPage;

    [ObservableProperty]
    private bool useArticulationPitchName = true;

    [ObservableProperty]
    private bool useArticulation = true;

    [ObservableProperty]
    private bool isOpenTheLastFileOpened = true;

    [ObservableProperty]
    private bool isPartScoreViewExtended;

    [ObservableProperty]
    private bool isPartComparisonPaneOpen;

    [ObservableProperty]
    private double partComparisonPaneWidth = 440;

    [ObservableProperty]
    private string lastOpenedFilePath = string.Empty;

    [ObservableProperty]
    private string lastImportFilePath = string.Empty;

    [ObservableProperty]
    private string lastConvertMidiFilePath = string.Empty;

    [ObservableProperty]
    private string exportStudioOneDefaultPath = string.Empty;

    [ObservableProperty]
    private string exportCubaseDefaultPath = string.Empty;

    [ObservableProperty]
    private string exportReaperDefaultPath = string.Empty;

    [ObservableProperty]
    private string exportTextDefaultPath = string.Empty;

    [ObservableProperty]
    private string exportCubaseBaseOnDefaultPath = string.Empty;

    [ObservableProperty]
    private string exportNoteMapperDefaultPath = string.Empty;

    [ObservableProperty]
    private string exportQBDrummerDefaultPath = string.Empty;

    [ObservableProperty]
    private MIDIFormat convertMIDIFormat = MIDIFormat.Format1;

    [ObservableProperty]
    private string cubaseInstallPath = string.Empty;

    [ObservableProperty]
    private string midiInDevice = string.Empty;

    [ObservableProperty]
    private int midiInFixedPitch = -1;

    [ObservableProperty]
    private ObservableCollection<PartNameAlias> partNameDictionary = new();

    public string SearchArticulationFilter { get; set; } = string.Empty;

    public bool IsExtendedProgramChange
    {
        get => _isExtendedProgramChange;
        set => SetProperty(ref _isExtendedProgramChange, value);
    }

    #endregion

    #region ctor

    public SettingService(
        ISettingStore<AppSettings> settingStore,
        IThemeSelectorService themeSelectorService,
        IMidiService midiService = null)
    {
        SettingStore = settingStore;
        ThemeSelector = themeSelectorService;
        _midiService = midiService;
    }

    #endregion

    #region Methods

    #region Property Change Handler

    partial void OnBaseThemeChanged(BaseTheme value)
    {
        ThemeSelector?.SetTheme(value, ThemeColor);
    }

    partial void OnThemeColorChanged(string value)
    {
        ThemeSelector?.SetTheme(BaseTheme, value);
    }

    partial void OnLanguageChanged(string value)
    {
        ApplyLanguage(value);
        CubaseScore.Initialize(CubaseInstallPath, value);
    }

    partial void OnMidiInDeviceChanged(string value)
    {
        if (_midiService != null)
        {
            _midiService.MidiInDevice = value ?? string.Empty;
        }
    }

    partial void OnMidiInFixedPitchChanged(int value)
    {
        if (_midiService != null)
        {
            _midiService.MidiInFixedPitch = value;
        }
    }

    partial void OnCubaseInstallPathChanged(string value)
    {
        CubaseScore.Initialize(value, Language);
    }

    #endregion

    #region General

    public SettingLoadReport Load()
    {
        var result = SettingStore.Load();
        var settings = result.Settings;

        string invalidLanguage = null;
        string unavailableLanguage = null;
        var language = settings.Language;
        if (!IsValidLanguageCode(language))
        {
            invalidLanguage = language;
            language = DefaultLanguage;
        }
        else if (!IsAvailableLanguage(language))
        {
            unavailableLanguage = language;
            language = DefaultLanguage;
        }

        BaseTheme = settings.BaseTheme;
        // 一覧にない値を残すと選択欄がnullを書き戻すため、画面へ渡す前に正規化する
        ThemeColor = ThemeSelectorService.NormalizeAccentColor(settings.ThemeColor);
        Language = language;
        // 旧テンプレート設定も実際の移行後のページへ引き継ぐ。
        StartUpPage = settings.StartUpPage switch
        {
            Pages.Page1 => Pages.PluginPage,
            Pages.Page2 => Pages.PartsPage,
            Pages.Page3 => Pages.ArticulationsPage,
            Pages.Page4 => Pages.ExportPage,
            Pages.Page5 => Pages.ConvertMidiPage,
            _ => settings.StartUpPage
        };
        UseArticulationPitchName = settings.UseArticulationPitchName;
        UseArticulation = settings.UseArticulation;
        IsOpenTheLastFileOpened = settings.IsOpenTheLastFileOpened;
        IsPartScoreViewExtended = settings.IsPartScoreViewExtended;
        IsPartComparisonPaneOpen = settings.IsPartComparisonPaneOpen;
        // 手書きの設定ファイルで壊れた値が入っても、表示できる幅にする
        PartComparisonPaneWidth = double.IsFinite(settings.PartComparisonPaneWidth) && settings.PartComparisonPaneWidth > 0
            ? settings.PartComparisonPaneWidth
            : 440;
        LastOpenedFilePath = settings.LastOpenedFilePath ?? string.Empty;
        LastImportFilePath = settings.LastImportFilePath ?? string.Empty;
        LastConvertMidiFilePath = settings.LastConvertMidiFilePath ?? string.Empty;
        ExportStudioOneDefaultPath = settings.ExportStudioOneDefaultPath ?? string.Empty;
        ExportCubaseDefaultPath = settings.ExportCubaseDefaultPath ?? string.Empty;
        ExportReaperDefaultPath = settings.ExportReaperDefaultPath ?? string.Empty;
        ExportTextDefaultPath = settings.ExportTextDefaultPath ?? string.Empty;
        ExportCubaseBaseOnDefaultPath = settings.ExportCubaseBaseOnDefaultPath ?? string.Empty;
        ExportNoteMapperDefaultPath = settings.ExportNoteMapperDefaultPath ?? string.Empty;
        ExportQBDrummerDefaultPath = settings.ExportQBDrummerDefaultPath ?? string.Empty;
        ConvertMIDIFormat = settings.ConvertMIDIFormat;
        CubaseInstallPath = settings.CubaseInstallPath ?? string.Empty;
        MidiInDevice = settings.MidiInDevice ?? string.Empty;
        MidiInFixedPitch = settings.MidiInFixedPitch;

        PartNameDictionary.Clear();
        if (settings.PartNameDictionary != null)
        {
            foreach (var item in settings.PartNameDictionary)
            {
                PartNameDictionary.Add(new PartNameAlias
                {
                    CanonicalName = item.CanonicalName ?? string.Empty,
                    Aliases = item.Aliases ?? string.Empty
                });
            }
        }
        SeedDefaultPartNameDictionaryIfEmpty();

        ApplyLanguage(Language);
        CubaseScore.Initialize(CubaseInstallPath, Language);

        ThemeSelector?.SetTheme(BaseTheme, ThemeColor);

        isLoaded = true;

        return new SettingLoadReport(result.BackupPath, invalidLanguage, unavailableLanguage,
            libQBAvalonia.Localization.LocalizationManager.Instance.LanguagePackErrors);
    }

    public void ResetPartNameDictionary()
    {
        PartNameDictionary.Clear();
        foreach (var item in PartNameAlias.DefaultEntries)
        {
            PartNameDictionary.Add(new PartNameAlias
            {
                CanonicalName = item.CanonicalName,
                Aliases = item.Aliases
            });
        }
    }

    private void SeedDefaultPartNameDictionaryIfEmpty()
    {
        if (PartNameDictionary.Count > 0)
        {
            return;
        }

        ResetPartNameDictionary();
    }

    public static bool IsValidLanguageCode(string languageCode)
    {
        if (string.IsNullOrWhiteSpace(languageCode))
        {
            return false;
        }

        if (libQBAvalonia.Localization.LocalizationManager.Instance.AvailableLanguages
            .Any(l => string.Equals(l.Code, languageCode, StringComparison.OrdinalIgnoreCase)))
        {
            return true;
        }

        try
        {
            CultureInfo.GetCultureInfo(languageCode, predefinedOnly: true);
            return true;
        }
        catch (CultureNotFoundException)
        {
            return false;
        }
    }

    public static bool IsAvailableLanguage(string languageCode)
    {
        return libQBAvalonia.Localization.LocalizationManager.Instance.AvailableLanguages
            .Any(l => string.Equals(l.Code, languageCode, StringComparison.OrdinalIgnoreCase));
    }

    public static void ApplyLanguage(string cultureCode)
    {
        var culture = new CultureInfo(cultureCode);

        QBDrumMap.Resources.Culture = culture;
        QBDrumMap.Name.Culture = culture;

        Thread.CurrentThread.CurrentCulture = culture;
        Thread.CurrentThread.CurrentUICulture = culture;

        // Avalonia's system fallback may choose Yu Gothic UI before Meiryo UI for Japanese glyphs.
        // Keep the existing font policy for other languages.
        if (Avalonia.Application.Current is { } application)
        {
            application.Resources["ContentControlThemeFontFamily"] = new Avalonia.Media.FontFamily(
                culture.TwoLetterISOLanguageName == "ja" ? "Meiryo UI" : "Segoe UI, Meiryo UI");
        }

        libQBAvalonia.Localization.LocalizationManager.Instance.SetCulture(cultureCode);
    }

    public void Save()
    {
        if (!isLoaded)
        {
            return;
        }

        var settings = new AppSettings
        {
            BaseTheme = BaseTheme,
            ThemeColor = ThemeColor,
            Language = Language,
            StartUpPage = StartUpPage,
            UseArticulationPitchName = UseArticulationPitchName,
            UseArticulation = UseArticulation,
            IsOpenTheLastFileOpened = IsOpenTheLastFileOpened,
            IsPartScoreViewExtended = IsPartScoreViewExtended,
            IsPartComparisonPaneOpen = IsPartComparisonPaneOpen,
            PartComparisonPaneWidth = PartComparisonPaneWidth,
            LastOpenedFilePath = LastOpenedFilePath ?? string.Empty,
            LastImportFilePath = LastImportFilePath ?? string.Empty,
            LastConvertMidiFilePath = LastConvertMidiFilePath ?? string.Empty,
            ExportStudioOneDefaultPath = ExportStudioOneDefaultPath ?? string.Empty,
            ExportCubaseDefaultPath = ExportCubaseDefaultPath ?? string.Empty,
            ExportReaperDefaultPath = ExportReaperDefaultPath ?? string.Empty,
            ExportTextDefaultPath = ExportTextDefaultPath ?? string.Empty,
            ExportCubaseBaseOnDefaultPath = ExportCubaseBaseOnDefaultPath ?? string.Empty,
            ExportNoteMapperDefaultPath = ExportNoteMapperDefaultPath ?? string.Empty,
            ExportQBDrummerDefaultPath = ExportQBDrummerDefaultPath ?? string.Empty,
            ConvertMIDIFormat = ConvertMIDIFormat,
            CubaseInstallPath = CubaseInstallPath ?? string.Empty,
            MidiInDevice = MidiInDevice ?? string.Empty,
            MidiInFixedPitch = MidiInFixedPitch,
            PartNameDictionary = PartNameDictionary
                .Select(item => new PartNameAliasSetting
                {
                    CanonicalName = item.CanonicalName ?? string.Empty,
                    Aliases = item.Aliases ?? string.Empty
                })
                .ToList()
        };

        SettingStore.Save(settings);
    }

    #endregion

    #region Dispose

    public void Dispose()
    {
    }

    #endregion

    #endregion
}
