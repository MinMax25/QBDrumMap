using System.Collections.ObjectModel;
using System.ComponentModel;
using Avalonia.Collections;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using libQBAvalonia.Attributes;
using libQBAvalonia.DialogServices;
using libQBAvalonia.Localization;
using libQBAvalonia.UndoRedo;
using QBDrumMap.Class.Enums;
using QBDrumMap.Class.MapModels;
using QBDrumMap.Contracts.Services;
using QBDrumMap.Extensions;

namespace QBDrumMap.ViewModels.Controls;

public partial class KitPanelViewModel : ViewModelBase
{
    private readonly MapData _mapData;
    private readonly IDialogService _dialog;
    private readonly IUndoManager _undoManager;
    private readonly ISettingService _settingService;
    private readonly IMidiService _midiService;
    private bool _isPageActive = true;
    private readonly KitPitchesPanelFactory _kitPitchesPanelFactory;
    private bool _sameKit;

    [ObservableProperty]
    private Plugin _plugin;

    [ObservableProperty]
    private ObservableCollection<Kit> _selectedKits = new();

    [ObservableProperty]
    private Kit _selectedKit;

    [ObservableProperty]
    private bool _isExpandedKitList;

    [ObservableProperty]
    private bool _isContentEnabled;

    [ObservableProperty]
    private KitPitchesPanelViewModel _contentViewModel;

    public ObservableCollection<Kit> Kits => Plugin?.Kits;

    public DataGridCollectionView KitsView { get; }

    public IReadOnlyList<int> ControlValues => UtilMap.ControlValues;

    public IReadOnlyList<PluginType> KitTypeChoices { get; } = Enum.GetValues<PluginType>();

    public IReadOnlyList<MIDIChannel> MidiChannelChoices { get; } = Enum.GetValues<MIDIChannel>();

    public IReadOnlyDictionary<int, string> NoteNames => UtilMap.NoteNames;

    public ObservableCollection<string> MidiInDevices => _midiService.MidiInDevices;

    public ObservableCollection<string> MidiOutDevices => _midiService.MidiOutDevices;

    public string MidiInDevState => ConnectionText(_midiService.MidiInDevState);

    public string MidiOutDevState => ConnectionText(_midiService.MidiOutDevState);

    public int SoundCheckVelocity
    {
        get => _midiService.SoundCheckVelocity;
        set
        {
            if (_midiService.SoundCheckVelocity != value)
            {
                _midiService.SoundCheckVelocity = value;
                OnPropertyChanged();
            }
        }
    }

    public bool FixedPitchEnabled
    {
        get => _midiService.FixedPitchEnabled;
        set
        {
            if (_midiService.FixedPitchEnabled != value)
            {
                _midiService.FixedPitchEnabled = value;
                OnPropertyChanged();
            }
        }
    }

    public string MidiInDevice
    {
        get => _settingService.MidiInDevice;
        set
        {
            string normalized = value ?? string.Empty;
            if (_settingService.MidiInDevice != normalized)
            {
                _settingService.MidiInDevice = normalized;
                OnPropertyChanged();
                OnPropertyChanged(nameof(MidiInDevState));
            }
        }
    }

    public int MidiInFixedPitch
    {
        get => _settingService.MidiInFixedPitch;
        set
        {
            if (_settingService.MidiInFixedPitch != value)
            {
                _settingService.MidiInFixedPitch = value;
                OnPropertyChanged();
            }
        }
    }

    public KitPanelViewModel(
        MapData mapData,
        IDialogService dialog,
        IUndoManager undoManager,
        ISettingService settingService,
        IMidiService midiService,
        KitPitchesPanelFactory kitPitchesPanelFactory,
        Plugin plugin = null)
    {
        _mapData = mapData;
        _dialog = dialog;
        _undoManager = undoManager;
        _settingService = settingService;
        _midiService = midiService;
        _kitPitchesPanelFactory = kitPitchesPanelFactory;
        Plugin = plugin;

        if (Plugin != null)
        {
            Plugin.PropertyChanged += OnPluginPropertyChanged;
            KitsView = new DataGridCollectionView(Plugin.Kits);
            KitsView.SortDescriptions.Add(DataGridSortDescription.FromPath(nameof(Kit.DisplayOrder)));
        }

        _midiService.MidiOutDevice = Plugin?.MidiOutDevice ?? string.Empty;

        ContentViewModel = _kitPitchesPanelFactory.Create(null, false);
        IsExpandedKitList = Plugin != null;
        IsCommandEnabled = !_mapData.EditState;

        _midiService.PropertyChanged += OnMidiServicePropertyChanged;
        _mapData.EditStateChanged += OnMapDataEditStateChanged;
        PropertyChanged += OnSelfPropertyChanged;
        LocalizationManager.Instance.PropertyChanged += OnLanguageChanged;
    }

    [RelayCommand]
    private async Task DeleteSelectedKitsAsync()
    {
        var targets = GetEffectiveSelection().ToArray();
        if (targets.Length == 0)
        {
            return;
        }

        string names = string.Join("', '", targets.Select(x => x.Name));
        string message = string.Format(
            Text("Message_Command_Delete", "Delete {0}: {1}?"),
            NameText("Kit", "Kit"),
            names);

        if (await _dialog.ShowConfirmAsync(message, Text("Title_Command_Delete", "Delete")) != true)
        {
            return;
        }

        foreach (var k in targets)
        {
            k.Pitches.Clear();
            Plugin?.Kits.Remove(k);
        }

        SelectedKits.Clear();
        SelectedKit = null;
    }

    [RelayCommand]
    private void Add()
    {
        if (Plugin == null)
        {
            return;
        }

        int count = Plugin.Kits.Count + 1;
        int id = _mapData.NewKitID();
        string name = $"{Plugin.Name} Kit{count}";
        var allKits = _mapData.Plugins.SelectMany(x => x.Kits).ToList();
        while (allKits.Any(x => x.Name == name))
        {
            count++;
            name = $"{Plugin.Name} Kit{count}";
        }

        var kit = new Kit
        {
            ID = id,
            Name = name
        };

        foreach (var p in Enumerable.Range(0, 128))
        {
            kit.Pitches.Add(new KitPitch { Pitch = p, DisplayOrder = p + 1 });
        }

        Plugin.Kits.AddItem(kit, x => x.DisplayOrder, KitsView.Refresh);
        SelectedKit = kit;
    }

    [RelayCommand]
    private void MoveTop() => Plugin?.Kits.MoveTop(GetEffectiveSelection(), x => x.DisplayOrder, KitsView.Refresh);

    [RelayCommand]
    private void MoveUp() => Plugin?.Kits.MoveUp(GetEffectiveSelection(), x => x.DisplayOrder, KitsView.Refresh);

    [RelayCommand]
    private void MoveDown() => Plugin?.Kits.MoveDown(GetEffectiveSelection(), x => x.DisplayOrder, KitsView.Refresh);

    [RelayCommand]
    private void MoveBottom() => Plugin?.Kits.MoveBottom(GetEffectiveSelection(), x => x.DisplayOrder, KitsView.Refresh);

    [RelayCommand]
    private void ClearMidiInDevice()
    {
        MidiInDevice = string.Empty;
    }

    [RelayCommand]
    private void ClearMidiOutDevice()
    {
        if (Plugin != null)
        {
            Plugin.MidiOutDevice = string.Empty;
        }
    }

    private ObservableCollection<Kit> GetEffectiveSelection()
    {
        if (SelectedKits != null && SelectedKits.Count > 0)
        {
            return SelectedKits;
        }

        if (SelectedKit != null)
        {
            return new ObservableCollection<Kit> { SelectedKit };
        }

        return new ObservableCollection<Kit>();
    }

    // Plugin画面の表示時。選択中のKitがあればMIDI Thruを有効に戻し、
    // 他の画面の試聴で音源の状態が変わっていればKitも戻す
    public void Activate()
    {
        _isPageActive = true;
        bool hasKit = Plugin != null && SelectedKit != null && Plugin.Kits.Contains(SelectedKit);
        if (hasKit)
        {
            _midiService.RestoreProgram(Plugin, SelectedKit);
        }

        _midiService.MidiThruEnabled = hasKit;
    }

    // 他の画面を表示している間
    public void Deactivate() => _isPageActive = false;

    partial void OnSelectedKitChanged(Kit oldValue, Kit newValue)
    {
        oldValue?.UnregisterUndoManager();
        newValue?.RegisterUndoManager(_undoManager);

        IsCommandEnabled = !_mapData.EditState;
        IsContentEnabled = SelectedKit != null;

        if (SelectedKit != ContentViewModel?.Kit)
        {
            ContentViewModel?.Dispose();
        }

        ContentViewModel = _kitPitchesPanelFactory.Create(SelectedKit, _sameKit);
        _sameKit = true;

        // Undoなどで非表示中に選択が変わっても、MIDI Thruは有効にしない
        if (!_isPageActive)
        {
            _midiService.MidiThruEnabled = false;
        }

        if (newValue != null)
        {
            _midiService.SendProgramChange(Plugin, newValue);
        }
    }

    private void OnPluginPropertyChanged(object sender, PropertyChangedEventArgs e)
    {
        if (e.PropertyName == nameof(Plugin.MidiOutDevice))
        {
            _midiService.MidiOutDevice = Plugin?.MidiOutDevice ?? string.Empty;
        }
    }

    private void OnMidiServicePropertyChanged(object sender, PropertyChangedEventArgs e)
    {
        switch (e.PropertyName)
        {
            case nameof(IMidiService.MidiInDevState):
                OnPropertyChanged(nameof(MidiInDevState));
                break;
            case nameof(IMidiService.MidiOutDevState):
                OnPropertyChanged(nameof(MidiOutDevState));
                break;
            case nameof(IMidiService.SoundCheckVelocity):
                OnPropertyChanged(nameof(SoundCheckVelocity));
                break;
            case nameof(IMidiService.FixedPitchEnabled):
                OnPropertyChanged(nameof(FixedPitchEnabled));
                break;
        }
    }

    private void OnLanguageChanged(object sender, PropertyChangedEventArgs e)
    {
        OnPropertyChanged(nameof(MidiInDevState));
        OnPropertyChanged(nameof(MidiOutDevState));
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

    private static string Text(string key, string fallback)
        => LocalizationManager.Instance[$"QBDrumMap.Resources.{key}"] ?? fallback;

    private static string NameText(string key, string fallback)
        => LocalizationManager.Instance[$"QBDrumMap.Name.{key}"] ?? fallback;

    private static string ConnectionText(string state)
        => state switch
        {
            "Connected" => Text("MidiState_Connected", state),
            "Not Connected" => Text("MidiState_NotConnected", state),
            _ => state
        };

    protected override void Dispose(bool disposing)
    {
        if (disposing)
        {
            if (Plugin != null)
            {
                Plugin.PropertyChanged -= OnPluginPropertyChanged;
            }
            _midiService.PropertyChanged -= OnMidiServicePropertyChanged;
            LocalizationManager.Instance.PropertyChanged -= OnLanguageChanged;
            _mapData.SetEditState(this, false);
            ContentViewModel?.Dispose();
            _mapData.EditStateChanged -= OnMapDataEditStateChanged;
            PropertyChanged -= OnSelfPropertyChanged;
            SelectedKit?.UnregisterUndoManager();
        }

        base.Dispose(disposing);
    }
}
