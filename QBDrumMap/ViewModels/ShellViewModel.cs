using System.Collections.ObjectModel;
using System.Diagnostics;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Controls.ApplicationLifetimes;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using libQBAvalonia.Attributes;
using libQBAvalonia.DialogServices;
using libQBAvalonia.Localization;
using libQBAvalonia.WindowServices;
using libQBAvalonia.UndoRedo;
using QBDrumMap.Class.MapModels;
using QBDrumMap.Contracts.Services;
using QBDrumMap.Contracts.Views;
using QBDrumMap.Services;
using QBDrumMap.Views;

namespace QBDrumMap.ViewModels;

[DIWindow<IShellWindow, ShellWindow>]
public partial class ShellViewModel : ViewModelBase
{
    #region Fields

    [ObservableProperty]
    private NavMenuItem _selectedMenuItem;

    [ObservableProperty]
    private NavMenuItem _selectedOptionItem;

    [ObservableProperty]
    private string _title;

    [ObservableProperty]
    private bool _isPaneOpen;

    private bool _isSyncingSelection;
    private string _currentPath;

    [ObservableProperty]
    private bool _isFileOperationInProgress;

    private readonly INavigationService _navigation;
    private readonly IDialogService _dialog;
    private readonly IWindowService _windowService;
    private readonly ISettingService _settingService;
    private readonly MapData _mapData;
    private readonly IUndoManager _undoManager;
    private readonly IMidiService _midiService;

    #endregion

    #region Properties

    public Func<bool> CommitActiveEditsHandler { get; set; }

    public string AboutCaption
    {
        get
        {
            var format = LocalizationManager.Instance.Require(() => QBDrumMap.Resources.MenuHelpAboutCaption);
            return string.Format(format, AppName);
        }
    }

    private string AppName
    {
        get
        {
            return typeof(App).Assembly.GetName().Name;
        }
    }

    public ObservableCollection<NavMenuItem> MenuItems { get; } =
    [
        NavMenuItem.CreateSeparator(),
        NavMenuItem.Create("QBDrumMap.Resources.Title_PluginPage", Resources.Title_PluginPage, "QBDrumMapPluginIcon", typeof(PluginViewModel)),
        NavMenuItem.CreateSeparator(),
        NavMenuItem.Create("QBDrumMap.Resources.Parts_Title", "Parts", "QBDrumMapPartsIcon", typeof(PartsViewModel)),
        NavMenuItem.Create("QBDrumMap.Resources.Title_ArticulationsPage", Resources.Title_ArticulationsPage, "QBDrumMapArticulationsIcon", typeof(ArticulationsViewModel)),
        NavMenuItem.CreateSeparator(),
        NavMenuItem.Create("QBDrumMap.Resources.Title_ExportPage", Resources.Title_ExportPage, "QBDrumMapExportIcon", typeof(ExportViewModel)),
        NavMenuItem.CreateSeparator(),
        NavMenuItem.Create("QBDrumMap.Resources.Title_ConvertMidiPage", Resources.Title_ConvertMidiPage, "QBDrumMapConvertMidiIcon", typeof(ConvertMidiViewModel)),
        NavMenuItem.CreateSeparator()
    ];

    public ObservableCollection<NavMenuItem> OptionMenuItems { get; } =
    [
        NavMenuItem.Create("QBDrumMap.Resources.Setting_PageTitle", Resources.Setting_PageTitle, "QBDrumMapSettingsIcon", typeof(SettingViewModel))
    ];

    #endregion

    #region ctor

    public ShellViewModel(
        INavigationService navigation,
        IDialogService dialog,
        IWindowService windowService,
        ISettingService settingService,
        MapData mapData,
        IUndoManager undoManager,
        IMidiService midiService = null)
    {
        _navigation = navigation;
        _dialog = dialog;
        _windowService = windowService;
        _settingService = settingService;
        _mapData = mapData;
        _undoManager = undoManager;
        _midiService = midiService;

        if (_settingService.IsOpenTheLastFileOpened && File.Exists(_settingService.LastOpenedFilePath))
        {
            var loadTask = Task.Run(async () => await _mapData.LoadAsync(_settingService.LastOpenedFilePath));
            if (loadTask.GetAwaiter().GetResult())
            {
                _currentPath = _settingService.LastOpenedFilePath;
            }
            else
            {
                _settingService.LastOpenedFilePath = string.Empty;
            }
        }
        else
        {
            _settingService.LastOpenedFilePath = string.Empty;
        }

        UpdateDocumentTitle();
        _navigation.Navigated += OnNavigated;
        LocalizationManager.Instance.PropertyChanged += OnLocalizationChanged;
    }

    #endregion

    #region Methods

    #region Property Change Handler

    partial void OnSelectedMenuItemChanged(NavMenuItem value)
    {
        NavigateBySelection(value);
    }

    partial void OnSelectedOptionItemChanged(NavMenuItem value)
    {
        NavigateBySelection(value);
    }

    #endregion

    #region Command

    [RelayCommand]
    private void TogglePane()
    {
        IsPaneOpen = !IsPaneOpen;
    }

    [RelayCommand]
    private async Task ShowAboutAsync()
    {
        await _windowService.ShowWindowWithCallbackAsync<About, AboutViewModel, object>();
    }

    [RelayCommand]
    private void ShowDocument()
    {
        string baseDir = AppDomain.CurrentDomain.BaseDirectory;
        string language = string.IsNullOrEmpty(_settingService.Language) ? "en-US" : _settingService.Language;

        string path = language switch
        {
            "ja-JP" => Path.Combine(baseDir, "Resources", "Document", "Manual", "ja", "index.html"),
            "en-US" => Path.Combine(baseDir, "Resources", "Document", "Manual", "en", "index.html"),
            _ => Path.Combine(baseDir, "Languages", language, "Manual", "index.html")
        };

        if (File.Exists(path) == false)
        {
            path = Path.Combine(baseDir, "Resources", "Document", "Manual", "en", "index.html");
        }

        if (File.Exists(path) == false)
        {
            return;
        }

        Process.Start(new ProcessStartInfo(path)
        {
            UseShellExecute = true
        });
    }

    private const string QbdFilter = "QB DrumMap (*.qbd)|*.qbd";

    [RelayCommand]
    private async Task NewFileAsync()
    {
        if (IsFileOperationInProgress)
        {
            return;
        }
        if (!TryCommitActiveEdits())
        {
            return;
        }
        IsFileOperationInProgress = true;
        try
        {
            if (!await ConfirmUnsavedChangesAsync())
            {
                return;
            }
            _mapData.Initialize();
            _undoManager.Clear();
            _currentPath = null;
            _settingService.LastOpenedFilePath = string.Empty;
            UpdateDocumentTitle();
        }
        finally
        {
            IsFileOperationInProgress = false;
        }
    }

    [RelayCommand]
    private async Task OpenFileAsync()
    {
        if (IsFileOperationInProgress)
        {
            return;
        }
        if (!TryCommitActiveEdits())
        {
            return;
        }
        IsFileOperationInProgress = true;
        try
        {
            if (!await ConfirmUnsavedChangesAsync())
            {
                return;
            }
            string path = await _dialog.ShowOpenFileDialog(Text("Common_OpenFile", "Open File"), QbdFilter, _currentPath);
            if (string.IsNullOrWhiteSpace(path))
            {
                return;
            }
            if (!await _mapData.LoadAsync(path))
            {
                Trace.TraceError($"[ShellViewModel] OpenFileAsync failed ('{path}'): {_mapData.LastError}");
                Debug.WriteLine($"[ShellViewModel] OpenFileAsync failed ('{path}'): {_mapData.LastError}");
                await _dialog.ShowErrorAsync(Text("Error_FileIO", "File IO Error"));
                return;
            }
            _currentPath = path;
            _settingService.LastOpenedFilePath = path;
            _undoManager.Clear();
            UpdateDocumentTitle();
        }
        finally
        {
            IsFileOperationInProgress = false;
        }
    }

    [RelayCommand]
    private async Task SaveFileAsync()
    {
        if (IsFileOperationInProgress)
        {
            return;
        }
        if (!TryCommitActiveEdits())
        {
            return;
        }
        IsFileOperationInProgress = true;
        try
        {
            await SaveCoreAsync();
        }
        finally
        {
            IsFileOperationInProgress = false;
        }
    }

    public async Task<bool> ConfirmCloseAsync()
    {
        if (IsFileOperationInProgress)
        {
            return false;
        }
        if (!TryCommitActiveEdits())
        {
            return false;
        }
        IsFileOperationInProgress = true;
        try
        {
            return await ConfirmUnsavedChangesAsync();
        }
        finally
        {
            IsFileOperationInProgress = false;
        }
    }

    private async Task<bool> ConfirmUnsavedChangesAsync()
    {
        bool isModified;
        try
        {
            isModified = _mapData.IsModified();
        }
        catch (Exception ex)
        {
            Trace.TraceError($"[ShellViewModel] IsModified failed: {ex}");
            Debug.WriteLine($"[ShellViewModel] IsModified failed: {ex}");
            await _dialog.ShowErrorAsync(Text("Error_FileIO", "File IO Error"));
            return false;
        }

        if (!isModified)
        {
            return true;
        }
        var options = new ThreeButtonDialogOptions
        {
            Title = DialogTextProvider.ConfirmTitle(),
            Message = Text("Confirm_UnsavedChanges", "There are unsaved changes. Save them before continuing?"),
            Icon = GenericDialogOptions.Create(DialogType.Confirm, "").Icon,
            IconColor = Avalonia.Media.Brushes.DodgerBlue,
            FirstButtonText = Text("Button_Save", "Save"),
            SecondButtonText = Text("Button_DontSave", "Don't Save"),
            ThirdButtonText = Text("Button_UnsavedCancel", "Cancel"),
            DefaultButton = ThreeButtonDialogResult.First
        };
        var result = await _dialog.ShowThreeButtonDialogAsync(options);
        return result switch
        {
            ThreeButtonDialogResult.First => await SaveCoreAsync(),
            ThreeButtonDialogResult.Second => true,
            _ => false
        };
    }

    private async Task<bool> SaveCoreAsync()
    {
        if (_mapData.HasError())
        {
            await _dialog.ShowAlertAsync(Text("Confirm_SaveHasError", "Correct the errors before saving."));
            return false;
        }
        string path = await _dialog.ShowSaveFileDialog(Text("Common_SaveFile", "Save File"), QbdFilter, _currentPath);
        if (string.IsNullOrWhiteSpace(path))
        {
            return false;
        }
        if (string.IsNullOrEmpty(Path.GetExtension(path)))
        {
            path += ".qbd";
        }
        if (!await _mapData.SaveAsync(path))
        {
            Trace.TraceError($"[ShellViewModel] SaveCoreAsync failed ('{path}'): {_mapData.LastError}");
            Debug.WriteLine($"[ShellViewModel] SaveCoreAsync failed ('{path}'): {_mapData.LastError}");
            await _dialog.ShowErrorAsync(Text("Error_FileIO", "File IO Error"));
            return false;
        }
        _currentPath = path;
        _settingService.LastOpenedFilePath = path;
        UpdateDocumentTitle();
        return true;
    }

    private bool TryCommitActiveEdits()
    {
        return CommitActiveEditsHandler == null || CommitActiveEditsHandler();
    }

    private static string Text(string key, string fallback)
        => LocalizationManager.Instance[$"QBDrumMap.Resources.{key}"] ?? fallback;

    private void UpdateDocumentTitle()
        => Title = string.IsNullOrEmpty(_currentPath) ? AppName : $"{AppName} ({Path.GetFileNameWithoutExtension(_currentPath)})";

    [RelayCommand]
    private void Close()
    {
        if (Application.Current?.ApplicationLifetime is IClassicDesktopStyleApplicationLifetime desktop
            && desktop.MainWindow is Window mainWindow)
        {
            _windowService.CloseWindow(mainWindow);
        }
    }

    [RelayCommand]
    private void Undo()
    {
        if (IsFileOperationInProgress)
        {
            return;
        }

        _undoManager.Undo();
    }

    [RelayCommand]
    private void Redo()
    {
        if (IsFileOperationInProgress)
        {
            return;
        }

        _undoManager.Redo();
    }

    #endregion

    #region EventHandler

    private void OnLocalizationChanged(object sender, System.ComponentModel.PropertyChangedEventArgs e)
    {
        OnPropertyChanged(nameof(AboutCaption));
    }

    private void OnNavigated(object sender, string viewModelName)
    {
        _isSyncingSelection = true;
        try
        {
            SelectedMenuItem = MenuItems.FirstOrDefault(i => viewModelName == i.TargetPageType?.FullName);
            SelectedOptionItem = OptionMenuItems.FirstOrDefault(i => viewModelName == i.TargetPageType?.FullName);
        }
        finally
        {
            _isSyncingSelection = false;
        }
    }

    #endregion

    #region General

    private void NavigateBySelection(NavMenuItem item)
    {
        if (_isSyncingSelection || item?.TargetPageType == null)
        {
            return;
        }

        if (_midiService == null)
        {
            _navigation.NavigateTo(item.TargetPageType.FullName);
            return;
        }

        // 移動先のPlugin画面が有効に戻せるように、移動の前に無効にする
        bool wasEnabled = _midiService.MidiThruEnabled;
        _midiService.MidiThruEnabled = false;
        if (!_navigation.NavigateTo(item.TargetPageType.FullName))
        {
            // 表示中のページは変わらないため、元の状態を保つ
            _midiService.MidiThruEnabled = wasEnabled;
        }
    }

    #endregion

    #region Dispose

    protected override void Dispose(bool disposing)
    {
        if (disposing)
        {
            _navigation.Navigated -= OnNavigated;
            LocalizationManager.Instance.PropertyChanged -= OnLocalizationChanged;
        }

        base.Dispose(disposing);
    }

    #endregion

    #endregion
}
