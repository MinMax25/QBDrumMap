using System.Collections.ObjectModel;
using System.ComponentModel;
using System.Diagnostics;
using System.IO;
using Avalonia.Collections;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using libQBAvalonia.Attributes;
using libQBAvalonia.DialogServices;
using libQBAvalonia.Localization;
using libQBAvalonia.UndoRedo;
using libQBAvalonia.WindowServices;
using QBDrumMap.Class.Cubase;
using QBDrumMap.Class.MapModels;
using QBDrumMap.Class.StudioOne;
using QBDrumMap.Contracts.Services;
using QBDrumMap.Extensions;
using QBDrumMap.Utilities;
using QBDrumMap.Views;
using QBDrumMap.Views.Controls;

namespace QBDrumMap.ViewModels.Controls;

public partial class KitPitchesPanelViewModel : ViewModelBase
{
    private readonly MapData _mapData;
    private readonly IDialogService _dialog;
    private readonly IWindowService _windowService;
    private readonly IUndoManager _undoManager;
    private readonly ISettingService _settingService;
    private readonly IMidiService _midiService;
    private readonly bool _sameKit;

    [ObservableProperty]
    private bool _isSorted;

    [ObservableProperty]
    private Kit _kit;

    [ObservableProperty]
    private DataGridCollectionView _pitchesView;

    [ObservableProperty]
    private string _filterName = string.Empty;

    [ObservableProperty]
    private string _filterArticulation = string.Empty;

    [ObservableProperty]
    private ObservableCollection<KitPitch> _selectedPitches = new();

    [ObservableProperty]
    private KitPitch _selectedPitch;

    [ObservableProperty]
    private Kit _articulationSource;

    public bool IsExtendedProgramChange
    {
        get => _settingService.IsExtendedProgramChange;
        set
        {
            if (_settingService.IsExtendedProgramChange != value)
            {
                _settingService.IsExtendedProgramChange = value;
                OnPropertyChanged();
            }
        }
    }

    public IReadOnlyList<int> ControlValues => UtilMap.ControlValues;

    public IReadOnlyDictionary<int, string> ProgramNumbers => UtilMap.ProgramNumbers;

    public IReadOnlyList<Separator> SeparatorChoices { get; } = Enum.GetValues<Separator>();

    public IEnumerable<Kit> BaseOnComboSource =>
        _mapData.Plugins
            .OrderBy(x => x.DisplayOrder)
            .SelectMany(x => x.Kits.OrderBy(k => k.DisplayOrder))
            .ToArray();

    public KitPitchesPanelViewModel(
        MapData mapData,
        IDialogService dialog,
        IWindowService windowService,
        IUndoManager undoManager,
        ISettingService settingService,
        IMidiService midiService,
        Kit kit,
        bool sameKit,
        bool enableMidiThru = true)
    {
        _mapData = mapData;
        _dialog = dialog;
        _windowService = windowService;
        _undoManager = undoManager;
        _settingService = settingService;
        _midiService = midiService;
        Kit = kit;
        _sameKit = sameKit;

        IsExtendedProgramChange &= _sameKit;

        if (Kit != null)
        {
            PitchesView = new DataGridCollectionView(Kit.Pitches);
            PitchesView.SortDescriptions.Add(DataGridSortDescription.FromPath(nameof(KitPitch.DisplayOrder)));
        }

        SetIsCommandEnabled();

        _mapData.EditStateChanged += OnMapDataEditStateChanged;
        PropertyChanged += OnSelfPropertyChanged;

        // 非表示中は一時的にも有効にしない(MIDI入力は別スレッドから届く)
        _midiService.MidiThruEnabled = enableMidiThru && Kit != null;
    }

    [RelayCommand]
    private void SendNoteOn(object value)
    {
        if (value is KitPitch pitch)
        {
            _midiService.SendNoteOn(pitch.Pitch);
        }
    }

    [RelayCommand]
    private void SendNoteOff(object value)
    {
        if (value is KitPitch pitch)
        {
            _midiService.SendNoteOff(pitch.Pitch);
        }
    }

    [RelayCommand]
    private async Task ClearSelectedPitchesAsync()
    {
        var targets = GetEffectiveSelection().ToArray();
        if (targets.Length == 0)
        {
            return;
        }

        string message = string.Format(
            Text("Message_Command_Clear", "Clear {0}?"),
            NameText("KitPitch", "Pitch"));

        if (await _dialog.ShowConfirmAsync(message, Text("Title_Command_Clear", "Clear")) != true)
        {
            return;
        }

        foreach (var item in targets)
        {
            item.Name = null;
            item.ArticulationID = 0;
            item.Separator = Separator.None;
        }
    }

    [RelayCommand]
    private async Task ClearArticulationAsync(object value)
    {
        if (value is not KitPitch pitch)
        {
            return;
        }

        string message = string.Format(
            Text("Message_Command_Clear", "Clear {0}?"),
            NameText("Articulation", "Articulation"));

        if (await _dialog.ShowConfirmAsync(message, Text("Title_Command_Clear", "Clear")) != true)
        {
            return;
        }

        pitch.ArticulationID = 0;
    }

    [RelayCommand]
    private async Task ImportAsync()
    {
        if (Kit == null)
        {
            return;
        }

        string filter = $"{Text("FileType_DrumMap", "Drum Map")} (*.pitchlist;*.drm;*.tsv)|*.pitchlist;*.drm;*.tsv";
        string path = await _dialog.ShowOpenFileDialog(
            Text("ImportDrumMap", "Import DrumMap"),
            filter,
            _settingService.LastImportFilePath);

        if (string.IsNullOrWhiteSpace(path))
        {
            return;
        }

        _settingService.LastImportFilePath = path;
        await TryIOFunctionAsync(
            Text("ButtonImport", "Import"),
            () =>
            {
                string extension = Path.GetExtension(path);
                switch (extension.ToLowerInvariant())
                {
                    case ".pitchlist":
                        ImportPitchlist(path);
                        break;
                    case ".drm":
                        ImportDrm(path);
                        break;
                    case ".tsv":
                        ImportTSVText(path);
                        break;
                    default:
                        throw new ArgumentException("File Extension is Invalid!");
                }
            },
            Path.GetFileName(path));
    }

    [RelayCommand]
    private void MoveTop() => Kit?.Pitches.MoveTop(GetEffectiveSelection(), x => x.DisplayOrder, PitchesView.Refresh);

    [RelayCommand]
    private void MoveUp() => Kit?.Pitches.MoveUp(GetEffectiveSelection(), x => x.DisplayOrder, PitchesView.Refresh);

    [RelayCommand]
    private void MoveDown() => Kit?.Pitches.MoveDown(GetEffectiveSelection(), x => x.DisplayOrder, PitchesView.Refresh);

    [RelayCommand]
    private void MoveBottom() => Kit?.Pitches.MoveBottom(GetEffectiveSelection(), x => x.DisplayOrder, PitchesView.Refresh);

    [RelayCommand]
    private async Task SearchArticulationAsync(object value)
    {
        if (value is not KitPitch pitch || Kit == null)
        {
            return;
        }

        SelectedPitch = pitch;

        Articulation selected = null;
        await _windowService.ShowWindowWithCallbackAsync<SearchArticulation, SearchArticulationViewModel, Articulation>(
            resultCallback: result => selected = result);

        if (selected == null)
        {
            return;
        }

        bool hasMany = !string.IsNullOrWhiteSpace(pitch.Name) && Kit.Pitches.Count(x => x.Name == pitch.Name) > 1;
        string message = Text("ArticulationAutomaticFill", "Do you want to set articulation automatically?");

        if (hasMany && await _dialog.ShowConfirmAsync(message, NameText("Articulation", "Articulation")) == true)
        {
            foreach (var kitPitch in Kit.Pitches.Where(x => x.Name == pitch.Name))
            {
                kitPitch.ArticulationID = selected.ID;
            }
        }
        else
        {
            pitch.ArticulationID = selected.ID;
        }
    }

    [RelayCommand]
    private async Task ShowArticulationMapAsync()
    {
        if (Kit == null)
        {
            return;
        }

        await _windowService.ShowWindowWithCallbackAsync<ArticulationMapView, ArticulationMapViewModel, object>(
            parameter: Kit);
    }

    [RelayCommand]
    private async Task ResetOrdrByPitchAsync()
    {
        if (Kit == null)
        {
            return;
        }

        if (await _dialog.ShowConfirmAsync(
            Text("ResetOrderByPitchConfirm", "May I sort by pitch?"),
            Text("ResetOrderByPitch", "Reset Order By Pitch")) != true)
        {
            return;
        }

        foreach (var kitPitch in Kit.Pitches.ToArray())
        {
            kitPitch.DisplayOrder = kitPitch.Pitch + 1;
        }

        PitchesView.Refresh();
    }

    [RelayCommand]
    private async Task CompressForwardAsync()
    {
        if (Kit == null)
        {
            return;
        }

        if (await _dialog.ShowConfirmAsync(
            Text("CompressForwardConfirm", "Stuff blank lines back?"),
            Text("CompressForward", "Compress Forward")) != true)
        {
            return;
        }

        int count = 1;
        var pitches = Kit.Pitches.OrderBy(x => x.DisplayOrder).ToArray();

        foreach (var kitPitch in pitches.Where(x => !string.IsNullOrWhiteSpace(x.Name)))
        {
            kitPitch.DisplayOrder = count++;
        }

        foreach (var kitPitch in pitches.Where(x => string.IsNullOrWhiteSpace(x.Name)))
        {
            kitPitch.DisplayOrder = count++;
        }

        PitchesView.Refresh();
    }

    [RelayCommand]
    private async Task ExportStudioOneAsync()
    {
        if (Kit == null)
        {
            return;
        }

        string title = string.Format(Text("Title_ExportFormat", "Export {0}"), "Studio One");
        var path = await _dialog.ShowSelectFolderDialog(title, _settingService.ExportStudioOneDefaultPath);
        if (string.IsNullOrWhiteSpace(path))
        {
            return;
        }

        _settingService.ExportStudioOneDefaultPath = path;
        var pitchList = _mapData.GetStudioOnePitchList(Kit.Name, _settingService.UseArticulationPitchName, _settingService.UseArticulation);

        await TryIOFunctionAsync(title, () =>
        {
            string filePath = ResolveSingleExportFile(path, pitchList.Title, ".pitchlist");
            pitchList.Save(filePath);
            return filePath;
        });
    }

    [RelayCommand]
    private async Task ExportCubaseAsync()
    {
        if (Kit == null)
        {
            return;
        }

        string title = string.Format(Text("Title_ExportFormat", "Export {0}"), "Cubase");
        var path = await _dialog.ShowSelectFolderDialog(title, _settingService.ExportCubaseDefaultPath);
        if (string.IsNullOrWhiteSpace(path))
        {
            return;
        }

        _settingService.ExportCubaseDefaultPath = path;
        var cubase = _mapData.GetCubaseDrumMap(Kit.Name, null, _settingService.UseArticulationPitchName, _settingService.UseArticulation);

        await TryIOFunctionAsync(title, () =>
        {
            string filePath = ResolveSingleExportFile(path, Kit.Name, ".drm");
            cubase.Save(filePath);
            return filePath;
        });
    }

    [RelayCommand]
    private async Task ExportTextAsync()
    {
        if (Kit == null)
        {
            return;
        }

        string title = string.Format(Text("Title_ExportFormat", "Export {0}"), ".tsv");
        var path = await _dialog.ShowSelectFolderDialog(title, _settingService.ExportTextDefaultPath);
        if (string.IsNullOrWhiteSpace(path))
        {
            return;
        }

        _settingService.ExportTextDefaultPath = path;
        var sb = _mapData.GetText(Kit.Name);

        await TryIOFunctionAsync(title, () =>
        {
            string filePath = ResolveSingleExportFile(path, Kit.Name, ".tsv");
            File.WriteAllText(filePath, sb.ToString());
            return filePath;
        });
    }

    private string ResolveSingleExportFile(string baseDir, string kitName, string extension)
    {
        var batch = new SafeOutputBatch(baseDir);
        var orderedKits = _mapData.Plugins
            .OrderBy(p => p.DisplayOrder)
            .ThenBy(p => p.ID)
            .SelectMany(p => p.Kits.OrderBy(k => k.DisplayOrder).ThenBy(k => k.ID))
            .ToArray();

        batch.ReserveExactFileNames(baseDir, orderedKits.Select(k => k.Name), extension);
        foreach (var modelKit in orderedKits)
        {
            batch.ResolveFile(baseDir, modelKit.Name, extension, checkFileSystem: false);
        }

        return batch.ResolveFile(baseDir, kitName, extension, checkFileSystem: true);
    }

    [RelayCommand]
    private async Task CopyArticulationAsync()
    {
        if (Kit == null)
        {
            return;
        }

        if (ArticulationSource == null)
        {
            await _dialog.ShowErrorAsync(
                Text("ContextKitPitchesArticulationSourceIsEmpty", "Select Articulation Source Kit"),
                Text("ContextKitPitchesCopyArticulation", "Copy Articulation"));
            return;
        }

        if (await _dialog.ShowConfirmAsync(
            Text("PasteConfirm", "Are you sure you want to run the paste?"),
            Text("ContextKitPitchesCopyArticulation", "Copy Articulation")) != true)
        {
            return;
        }

        foreach (var pitch in Enumerable.Range(0, 128))
        {
            var destPitch = Kit.Pitches.FirstOrDefault(x => x.Pitch == pitch);
            var srcPitch = ArticulationSource.Pitches.FirstOrDefault(x => x.Pitch == pitch);
            if (destPitch == null || srcPitch == null)
            {
                continue;
            }

            if (!string.IsNullOrWhiteSpace(destPitch.Name))
            {
                destPitch.ArticulationID = srcPitch.ArticulationID;
                destPitch.Separator = srcPitch.Separator;
            }
            else
            {
                destPitch.ArticulationID = 0;
                destPitch.Separator = Separator.None;
            }
        }
    }

    [RelayCommand]
    private async Task AutoAssignArticulationAsync()
    {
        if (Kit == null)
        {
            return;
        }

        if (await _dialog.ShowConfirmAsync(
            Text("AutoAssignArticulationConfirm", "Automatically assign articulations for this kit based on the map data?"),
            Text("ContextKitPitchesAutoAssignArticulation", "Auto Assign Articulation")) != true)
        {
            return;
        }

        var dictionary = _settingService.PartNameDictionary is { Count: > 0 }
            ? (IEnumerable<PartNameAlias>)_settingService.PartNameDictionary
            : PartNameAlias.DefaultEntries;
        var (assignedCount, skippedCount) = _mapData.AutoAssignArticulations(Kit, dictionary);

        await _dialog.ShowInformationAsync(
            string.Format(
                Text("AutoAssignArticulationResult", "{0} pitch(es) assigned. {1} pitch(es) skipped (no confident match found)."),
                assignedCount,
                skippedCount),
            Text("ContextKitPitchesAutoAssignArticulation", "Auto Assign Articulation"));
    }

    [RelayCommand]
    private async Task ClearArticulationAndSeparatorAsync()
    {
        if (Kit == null)
        {
            return;
        }

        if (await _dialog.ShowConfirmAsync(
            Text("ClearArticulationAndSeparatorConfirm", "Are you sure you want to clear the articulation and separator for all pitches in this kit?"),
            Text("ContextKitPitchesClearArticulationAndSeparator", "Clear Articulation And Separator")) != true)
        {
            return;
        }

        foreach (var pitch in Kit.Pitches)
        {
            pitch.ArticulationID = 0;
            pitch.Separator = Separator.None;
        }
    }

    private ObservableCollection<KitPitch> GetEffectiveSelection()
    {
        if (SelectedPitches != null && SelectedPitches.Count > 0)
        {
            return SelectedPitches;
        }

        if (SelectedPitch != null)
        {
            return new ObservableCollection<KitPitch> { SelectedPitch };
        }

        return new ObservableCollection<KitPitch>();
    }

    partial void OnSelectedPitchChanged(KitPitch oldValue, KitPitch newValue)
    {
        oldValue?.UnregisterUndoManager();
        newValue?.RegisterUndoManager(_undoManager);

        if (_midiService.MidiInFixedPitch > 0)
        {
            _midiService.SetSoundCheckPitch(newValue?.Pitch ?? -1);
        }
    }

    private void OnSelfPropertyChanged(object sender, PropertyChangedEventArgs e)
    {
        switch (e.PropertyName)
        {
            case nameof(IsEditing):
                _mapData.SetEditState(this, IsEditing);
                break;
            case nameof(FilterName):
            case nameof(FilterArticulation):
                SetIsCommandEnabled();
                RefreshPitchFilter();
                break;
            case nameof(IsSorted):
                if (!IsSorted && PitchesView != null && PitchesView.SortDescriptions.Count == 0)
                {
                    PitchesView.SortDescriptions.Add(DataGridSortDescription.FromPath(nameof(KitPitch.DisplayOrder)));
                }
                SetIsCommandEnabled();
                break;
        }
    }

    private void OnMapDataEditStateChanged(object sender, PropertyChangedEventArgs e)
    {
        if (e.PropertyName == nameof(MapData.EditState))
        {
            SetIsCommandEnabled();
        }
    }

    private void SetIsCommandEnabled()
    {
        IsCommandEnabled =
            !IsSorted && !_mapData.EditState
            && !HasActivePitchFilter;
    }

    private bool HasActivePitchFilter => TextFilter.IsActive(FilterName) || TextFilter.IsActive(FilterArticulation);

    private void RefreshPitchFilter()
    {
        if (PitchesView == null)
        {
            return;
        }

        Func<object, bool> filter = HasActivePitchFilter ? FilterPitches : null;
        if (PitchesView.Filter != filter)
        {
            PitchesView.Filter = filter;
        }
        else if (filter != null)
        {
            PitchesView.Refresh();
        }
    }

    private bool FilterPitches(object obj)
    {
        if (obj is not KitPitch kitPitch)
        {
            return true;
        }

        if (!TextFilter.Matches(kitPitch.Name, FilterName))
        {
            return false;
        }

        if (!TextFilter.IsActive(FilterArticulation))
        {
            return true;
        }

        var articulation = _mapData.Articulations.FirstOrDefault(a => a.ID == kitPitch.ArticulationID);
        return articulation != null && TextFilter.Matches(articulation.Name, FilterArticulation);
    }

    public void ImportPitchlist(string path)
    {
        if (Kit == null)
        {
            return;
        }

        if (StudioOne.Load(path) is not PitchList pitchlist)
        {
            throw new InvalidDataException("Invalid PitchList file.");
        }

        Kit.Name = TruncateName(pitchlist.Title);

        foreach (var item in Kit.Pitches.ToArray())
        {
            if (pitchlist.Items.FirstOrDefault(x => x.Pitch == item.Pitch) is PitchName pitchName)
            {
                item.Name = TruncateName(pitchName.Name);
                item.ArticulationID = 0;
                item.Separator = Separator.None;
                item.DisplayOrder = pitchlist.Items.IndexOf(pitchName) + 1;
            }
            else
            {
                item.Name = string.Empty;
                item.ArticulationID = 0;
                item.Separator = Separator.None;
                item.DisplayOrder = 1000 + item.Pitch;
            }
        }

        int i = 1;
        foreach (var kitPitch in Kit.Pitches.OrderBy(x => x.DisplayOrder).ToArray())
        {
            kitPitch.DisplayOrder = i++;
        }

        PitchesView.Refresh();
    }

    public void ImportDrm(string path)
    {
        if (Kit == null)
        {
            return;
        }

        if (CubaseDrumMap.Load(path) is not CubaseDrumMap drm)
        {
            throw new InvalidDataException("Invalid Cubase DrumMap file.");
        }

        Kit.Name = TruncateName(drm.Name);

        foreach (var item in Kit.Pitches.ToArray())
        {
            if (drm.Map.Items.FirstOrDefault(x => x.INote == item.Pitch) is MapItem mi)
            {
                item.Name = TruncateName(mi.Name);
                item.ArticulationID = 0;
                item.Separator = Separator.None;
                item.DisplayOrder = drm.Order.IndexOf(item.Pitch) + 1;
            }
            else
            {
                item.Name = string.Empty;
                item.ArticulationID = 0;
                item.Separator = Separator.None;
                item.DisplayOrder = 1000 + item.Pitch;
            }
        }

        int i = 1;
        foreach (var kitPitch in Kit.Pitches.OrderBy(x => x.DisplayOrder).ToArray())
        {
            kitPitch.DisplayOrder = i++;
        }

        PitchesView.Refresh();
    }

    public void ImportTSVText(string path)
    {
        if (Kit == null)
        {
            return;
        }

        Kit.Name = TruncateName(Path.GetFileNameWithoutExtension(path));
        var text = File.ReadAllText(path);
        var lines = text.Split(new[] { "\r\n", "\n" }, StringSplitOptions.RemoveEmptyEntries);

        if (lines.Length == 0)
        {
            throw new InvalidDataException("TSV file is empty.");
        }

        var header = lines[0].Split('\t');
        if (!header.SequenceEqual(new[] { "Pitch", "Note", "Name", "Articulation", "Separator" }))
        {
            throw new InvalidDataException("Invalid TSV header.");
        }

        foreach (var kitPitch in Kit.Pitches.ToArray())
        {
            kitPitch.DisplayOrder = 999;
        }

        int order = 1;
        foreach (var line in lines.Skip(1))
        {
            var items = line.Split('\t');
            if (items.Length != 5)
            {
                throw new InvalidDataException("Invalid TSV column count.");
            }

            if (!int.TryParse(items[0], out int pitch))
            {
                throw new InvalidDataException("Invalid Pitch value in TSV.");
            }

            var name = TruncateName(items[2]);
            var articulationName = items[3];
            var separatorName = items[4];

            if (string.IsNullOrWhiteSpace(name))
            {
                articulationName = string.Empty;
                separatorName = string.Empty;
            }

            int articulationID = 0;
            if (_mapData.Parts.SelectMany(a => a.Articulations).FirstOrDefault(a => a.Name == articulationName) is Articulation articulation)
            {
                articulationID = articulation.ID;
            }

            Separator separator = Separator.None;
            if (Enum.TryParse<Separator>(separatorName, out var sep))
            {
                separator = sep;
            }

            if (Kit.Pitches.FirstOrDefault(x => x.Pitch == pitch) is not KitPitch targetPitch)
            {
                throw new InvalidDataException($"Pitch {pitch} not found in kit.");
            }

            targetPitch.Name = name;
            targetPitch.ArticulationID = articulationID;
            targetPitch.Separator = separator;
            targetPitch.DisplayOrder = order++;
        }

        order = 1;
        foreach (var kitPitch in Kit.Pitches.OrderBy(x => x.DisplayOrder).ThenBy(x => x.Pitch).ToArray())
        {
            kitPitch.DisplayOrder = order++;
        }

        PitchesView.Refresh();
    }

    private static string TruncateName(string value)
    {
        if (string.IsNullOrEmpty(value))
        {
            return string.Empty;
        }

        return value.Length <= ExModel.NAME_MAX_LENGTH ? value : value.Substring(0, ExModel.NAME_MAX_LENGTH);
    }

    private async Task TryIOFunctionAsync(string title, Action action, string filePath)
    {
        await TryIOFunctionAsync(title, () =>
        {
            action.Invoke();
            return filePath;
        });
    }

    private async Task TryIOFunctionAsync(string title, Func<string> action)
    {
        try
        {
            string resolvedPath = action.Invoke();
            await _dialog.ShowInformationAsync(
                Path.GetFileName(resolvedPath) ?? Text("Message_ProcessComplete", "Process completed."),
                title);
        }
        catch (Exception ex)
        {
            Trace.TraceError($"[KitPitchesPanelViewModel] {title}: {ex}");
            Debug.WriteLine($"[KitPitchesPanelViewModel] {title}: {ex}");
            string userMessage = ex is SafeOutputPathException
                ? Text("Error_InvalidOutputPath", "The output path is invalid or cannot be accessed safely.")
                : Text("Error_FileIO", "File IO Error");
            await _dialog.ShowErrorAsync(userMessage, title);
        }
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
            _mapData.EditStateChanged -= OnMapDataEditStateChanged;
            PropertyChanged -= OnSelfPropertyChanged;
            SelectedPitch?.UnregisterUndoManager();
        }

        base.Dispose(disposing);
    }
}
