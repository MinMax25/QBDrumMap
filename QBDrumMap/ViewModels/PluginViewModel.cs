using System.Collections.ObjectModel;
using System.ComponentModel;
using Avalonia.Collections;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using libQBAvalonia.Attributes;
using libQBAvalonia.DialogServices;
using libQBAvalonia.Localization;
using libQBAvalonia.UndoRedo;
using QBDrumMap.Class.MapModels;
using QBDrumMap.ViewModels.Controls;
using QBDrumMap.Views;

namespace QBDrumMap.ViewModels;

[DIPage<PluginPage>(CacheMode = PageCacheMode.Enabled)]
public partial class PluginViewModel : ViewModelBase
{
    private readonly MapData _mapData;
    private readonly IDialogService _dialog;
    private readonly IUndoManager _undoManager;
    private readonly KitPanelFactory _kitPanelFactory;
    private bool _isAway;

    [ObservableProperty]
    private ObservableCollection<Plugin> _selectedPlugins = new();

    [ObservableProperty]
    private Plugin _selectedPlugin;

    [ObservableProperty]
    private bool _isContentEnabled;

    [ObservableProperty]
    private KitPanelViewModel _contentViewModel;

    public ObservableCollection<Plugin> Plugins => _mapData.Plugins;

    public DataGridCollectionView PluginsView { get; }

    public PluginViewModel(
        MapData mapData,
        IDialogService dialog,
        IUndoManager undoManager,
        KitPanelFactory kitPanelFactory)
    {
        _mapData = mapData;
        _dialog = dialog;
        _undoManager = undoManager;
        _kitPanelFactory = kitPanelFactory;

        PluginsView = new DataGridCollectionView(Plugins);
        PluginsView.SortDescriptions.Add(DataGridSortDescription.FromPath(nameof(Plugin.DisplayOrder)));
        InitializeData();
        ContentViewModel = _kitPanelFactory.Create(null);

        _mapData.Loaded += OnMapDataLoaded;
        _mapData.Saved += OnMapDataSaved;
        _mapData.EditStateChanged += OnMapDataEditStateChanged;
        PropertyChanged += OnSelfPropertyChanged;
    }

    [RelayCommand]
    private async Task DeleteSelectedPluginsAsync()
    {
        var targets = GetEffectiveSelection().ToArray();
        if (targets.Length == 0)
        {
            return;
        }

        string names = string.Join("', '", targets.Select(x => x.Name));
        string message = string.Format(
            Text("Message_Command_Delete", "Delete {0}: {1}?"),
            NameText("Plugin", "Plugin"),
            names);

        if (await _dialog.ShowConfirmAsync(message, Text("Title_Command_Delete", "Delete")) != true)
        {
            return;
        }

        foreach (var item in targets)
        {
            item.Kits.Clear();
            Plugins.Remove(item);
        }

        SelectedPlugins.Clear();
        SelectedPlugin = null;
    }

    [RelayCommand]
    private void Add()
    {
        int id = _mapData.NewPluginID();
        string name = $"Plugin{id}";
        while (Plugins.Any(x => x.Name == name))
        {
            id = _mapData.NewPluginID();
            name = $"Plugin{id}";
        }

        var plugin = new Plugin
        {
            ID = id,
            Name = name
        };

        Plugins.AddItem(plugin, x => x.DisplayOrder, PluginsView.Refresh);
        SelectedPlugin = plugin;
    }

    [RelayCommand]
    private void MoveTop() => Plugins.MoveTop(GetEffectiveSelection(), x => x.DisplayOrder, PluginsView.Refresh);

    [RelayCommand]
    private void MoveUp() => Plugins.MoveUp(GetEffectiveSelection(), x => x.DisplayOrder, PluginsView.Refresh);

    [RelayCommand]
    private void MoveDown() => Plugins.MoveDown(GetEffectiveSelection(), x => x.DisplayOrder, PluginsView.Refresh);

    [RelayCommand]
    private void MoveBottom() => Plugins.MoveBottom(GetEffectiveSelection(), x => x.DisplayOrder, PluginsView.Refresh);

    private ObservableCollection<Plugin> GetEffectiveSelection()
    {
        if (SelectedPlugins != null && SelectedPlugins.Count > 0)
        {
            return SelectedPlugins;
        }

        if (SelectedPlugin != null)
        {
            return new ObservableCollection<Plugin> { SelectedPlugin };
        }

        return new ObservableCollection<Plugin>();
    }

    partial void OnSelectedPluginChanged(Plugin oldValue, Plugin newValue)
    {
        oldValue?.UnregisterUndoManager();
        newValue?.RegisterUndoManager(_undoManager);

        IsCommandEnabled = !_mapData.EditState;
        IsContentEnabled = newValue != null;

        if (newValue != ContentViewModel?.Plugin)
        {
            ContentViewModel?.Dispose();
        }

        ContentViewModel = _kitPanelFactory.Create(newValue);
        if (_isAway)
        {
            ContentViewModel.Deactivate();
        }
    }

    public override void OnNavigatedTo(object parameter)
    {
        _isAway = false;
        ContentViewModel?.Activate();
    }

    public override void OnNavigatedFrom()
    {
        _isAway = true;
        ContentViewModel?.Deactivate();
    }

    private void OnSelfPropertyChanged(object sender, PropertyChangedEventArgs e)
    {
        if (e.PropertyName == nameof(IsEditing))
        {
            _mapData.SetEditState(this, IsEditing);
        }
    }

    private void OnMapDataEditStateChanged(object sender, PropertyChangedEventArgs e)
    {
        if (e.PropertyName == nameof(MapData.EditState))
        {
            IsCommandEnabled = !_mapData.EditState;
        }
    }

    private void OnMapDataLoaded(object sender, DrumMapIOEventArgs e)
    {
        InitializeData();
    }

    private void OnMapDataSaved(object sender, DrumMapIOEventArgs e)
    {
        PluginsView.Refresh();
    }

    private void InitializeData()
    {
        SelectedPlugins.Clear();
        SelectedPlugin = null;

        _mapData.SetEditState(this, false);
    }

    private static string Text(string key, string fallback)
        => LocalizationManager.Instance[$"QBDrumMap.Resources.{key}"] ?? fallback;

    private static string NameText(string key, string fallback)
        => LocalizationManager.Instance[$"QBDrumMap.Name.{key}"] ?? fallback;

    protected override void Dispose(bool disposing)
    {
        if (disposing)
        {
            _mapData.SetEditState(this, false);
            ContentViewModel?.Dispose();
            _mapData.Loaded -= OnMapDataLoaded;
            _mapData.Saved -= OnMapDataSaved;
            _mapData.EditStateChanged -= OnMapDataEditStateChanged;
            PropertyChanged -= OnSelfPropertyChanged;
            SelectedPlugins.Clear();
        }

        base.Dispose(disposing);
    }
}
