using System.Collections.ObjectModel;
using System.ComponentModel;
using System.Globalization;
using Avalonia.Collections;
using Avalonia.Media;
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
using QBDrumMap.Views;
using QBDrumMap.Views.Controls;

namespace QBDrumMap.ViewModels.Controls;

public partial class PartPanelViewModel : ViewModelBase
{
    private readonly MapData _mapData;
    private readonly IDialogService _dialog;
    private readonly IWindowService _windowService;
    private readonly IUndoManager _undoManager;
    private readonly ISettingService _settingService;

    [ObservableProperty]
    private Part _part;

    private Part _colorEditPart;
    private string _colorEditOriginal;

    public void BeginColorEdit()
    {
        EndColorEdit();
        _colorEditPart = Part;
        _colorEditOriginal = Part?.Color;
    }

    public void EndColorEdit()
    {
        var part = _colorEditPart;
        if (part == null) return;
        var original = _colorEditOriginal;
        _colorEditPart = null;
        _colorEditOriginal = null;
        if (StudioOneColorConverter.GetStudioOneColor(original) == StudioOneColorConverter.GetStudioOneColor(part.Color))
        {
            if (part.Color != original) part.SetColorPreview(original);
            return;
        }
        _undoManager.RegisterPropertyChange(() => part.Color, original, part.Color);
    }

    public Color SelectedColor
    {
        get => StudioOneColorConverter.GetStudioOneColor(Part?.Color);
        set
        {
            if (Part != null && SelectedColor != value)
            {
                var code = (string)new StudioOneColorConverter().ConvertBack(value, typeof(string), null, CultureInfo.InvariantCulture);
                if (Part == _colorEditPart) Part.SetColorPreview(code);
                else Part.Color = code;
            }
        }
    }

    partial void OnPartChanging(Part oldValue, Part newValue)
    {
        EndColorEdit();
        if (oldValue != null) oldValue.PropertyChanged -= OnPartPropertyChanged;
    }

    partial void OnPartChanged(Part oldValue, Part newValue)
    {
        if (newValue != null) newValue.PropertyChanged += OnPartPropertyChanged;
        OnPropertyChanged(nameof(SelectedColor));
    }

    private void OnPartPropertyChanged(object sender, PropertyChangedEventArgs e)
    {
        if (e.PropertyName == nameof(Part.Color)) OnPropertyChanged(nameof(SelectedColor));
    }

    [ObservableProperty]
    private ObservableCollection<Articulation> _selectedArticulations = new();

    [ObservableProperty]
    private Articulation _selectedArticulation;

    public bool IsScoreExpanded
    {
        get => _settingService.IsPartScoreViewExtended;
        set
        {
            if (_settingService.IsPartScoreViewExtended != value)
            {
                _settingService.IsPartScoreViewExtended = value;
                OnPropertyChanged();
            }
        }
    }

    public IReadOnlyList<ScoreNotePitch> ScoreNotePitches => StudioOneScore.ScoreNotePitches;

    // ComboBoxのItemsSourceがVMごとに別インスタンスだと、Part切替時に選択状態が再構築され
    // 前Partの値が新Partへ書き戻されるため、全VMで同一インスタンスを共有する。
    private static readonly StudioOneNoteHead[] _sharedNoteHeads = Enum.GetValues<StudioOneNoteHead>();
    private static readonly StudioOneTechnique[] _sharedTechniques = Enum.GetValues<StudioOneTechnique>();
    private static readonly CubaseVoiceType[] _sharedVoiceTypes = Enum.GetValues<CubaseVoiceType>();

    public IReadOnlyList<StudioOneNoteHead> StudioOneNoteHeads { get; } = _sharedNoteHeads;

    public IReadOnlyList<StudioOneTechnique> StudioOneTechniques { get; } = _sharedTechniques;

    public IReadOnlyList<CubaseVoiceType> VoiceTypes { get; } = _sharedVoiceTypes;

    public ObservableCollection<KeyValuePair<string, string>> InstrumentsComboSource => CubaseScore.InstrumentsComboSource;

    public ObservableCollection<KeyValuePair<int, string>> NoteHeadSetComboSource => CubaseScore.NoteHeadSetComboSource;

    public ObservableCollection<KeyValuePair<string, string>> TechniqueComboSource => CubaseScore.TechniqueComboSource;

    public ObservableCollection<Articulation> Articulations => Part?.Articulations;

    // PartsViewModelが持つ比較ペイン。Partを切り替えても同じものを使う
    public ComparisonPaneViewModel Comparison { get; }

    public DataGridCollectionView ArticulationsView { get; }

    public PartPanelViewModel(
        MapData mapData,
        IDialogService dialog,
        IWindowService windowService,
        IUndoManager undoManager,
        ISettingService settingService,
        Part part = null,
        ComparisonPaneViewModel comparison = null)
    {
        _mapData = mapData;
        _dialog = dialog;
        _windowService = windowService;
        _undoManager = undoManager;
        _settingService = settingService;
        Part = part;
        Comparison = comparison;
        Comparison?.SelectArticulation(null);

        if (Part != null)
        {
            Part.RegisterUndoManager(_undoManager);
            CubaseScore.EnsureContains(Part.InstrumentEntityID, Part.NoteHeadSet, Part.TechniqueEntityID);

            ArticulationsView = new DataGridCollectionView(Part.Articulations);
            ArticulationsView.SortDescriptions.Add(DataGridSortDescription.FromPath(nameof(Articulation.DisplayOrder)));
        }

        IsCommandEnabled = !_mapData.EditState;
        _mapData.EditStateChanged += OnMapDataEditStateChanged;
        PropertyChanged += OnSelfPropertyChanged;
    }

    [RelayCommand]
    private async Task ClearComplementAsync(object value)
    {
        var target = value as Articulation ?? SelectedArticulation;
        if (target == null)
        {
            return;
        }

        string message = string.Format(
            Text("Message_Command_Clear", "Clear {0}?"),
            NameText("Complement", "Complement"));

        if (await _dialog.ShowConfirmAsync(message, Text("Title_Command_Clear", "Clear")) != true)
        {
            return;
        }

        target.Complement = 0;
    }

    [RelayCommand]
    private async Task SearchComplementAsync(object value)
    {
        var target = value as Articulation ?? SelectedArticulation;
        if (target == null)
        {
            return;
        }

        SelectedArticulation = target;

        await _windowService.ShowWindowWithCallbackAsync<SearchArticulation, SearchArticulationViewModel, Articulation>(
            parameter: target,
            resultCallback: result =>
            {
                if (result != null)
                {
                    target.Complement = result.ID;
                }
            });
    }

    [RelayCommand]
    private void Add()
    {
        if (Part == null)
        {
            return;
        }

        int count = Part.Articulations.Count + 1;
        var allArticulations = _mapData.Parts.SelectMany(x => x.Articulations).ToList();
        int order = allArticulations.Count > 0 ? allArticulations.Max(x => x.DisplayOrder) + 1 : 1;

        int id = _mapData.NewArticulationID();
        string name = $"{Part.Name} {count}";
        while (allArticulations.Any(x => x.Name == name))
        {
            count++;
            name = $"{Part.Name} {count}";
        }

        var articulation = new Articulation
        {
            ID = id,
            Name = name,
            DisplayOrder = int.MaxValue,
            DrumMapOrder = order
        };

        Part.Articulations.AddItem(articulation, x => x.DisplayOrder, ArticulationsView.Refresh);
        SelectedArticulation = articulation;
    }

    [RelayCommand]
    private void MoveTop() => Part?.Articulations.MoveTop(GetEffectiveSelection(), x => x.DisplayOrder, ArticulationsView.Refresh);

    [RelayCommand]
    private void MoveUp() => Part?.Articulations.MoveUp(GetEffectiveSelection(), x => x.DisplayOrder, ArticulationsView.Refresh);

    [RelayCommand]
    private void MoveDown() => Part?.Articulations.MoveDown(GetEffectiveSelection(), x => x.DisplayOrder, ArticulationsView.Refresh);

    [RelayCommand]
    private void MoveBottom() => Part?.Articulations.MoveBottom(GetEffectiveSelection(), x => x.DisplayOrder, ArticulationsView.Refresh);

    [RelayCommand]
    private async Task DeleteSelectedArticulationsAsync()
    {
        var targets = GetEffectiveSelection().ToArray();
        if (targets.Length == 0)
        {
            return;
        }

        string names = string.Join(", ", targets.Select(x => x.Name));
        string message = string.Format(
            Text("Message_Command_Delete", "Delete {0}: {1}?"),
            NameText("Articulation", "Articulation"),
            names);

        if (await _dialog.ShowConfirmAsync(message, Text("Title_Command_Delete", "Delete")) != true)
        {
            return;
        }

        foreach (var item in targets)
        {
            var targetPitches = _mapData.Plugins
                .SelectMany(x => x.Kits)
                .SelectMany(x => x.Pitches)
                .Where(x => x.ArticulationID == item.ID)
                .ToArray();

            foreach (var kitPitch in targetPitches)
            {
                kitPitch.ArticulationID = 0;
            }

            Part?.Articulations.Remove(item);
        }

        SelectedArticulations.Clear();
        SelectedArticulation = null;
    }

    [RelayCommand]
    private void ClearColor()
    {
        if (Part != null)
        {
            Part.Color = "00000000";
        }
    }

    private ObservableCollection<Articulation> GetEffectiveSelection()
    {
        if (SelectedArticulations != null && SelectedArticulations.Count > 0)
        {
            return SelectedArticulations;
        }

        if (SelectedArticulation != null)
        {
            return new ObservableCollection<Articulation> { SelectedArticulation };
        }

        return new ObservableCollection<Articulation>();
    }

    partial void OnSelectedArticulationChanged(Articulation oldValue, Articulation newValue)
    {
        oldValue?.UnregisterUndoManager();
        newValue?.RegisterUndoManager(_undoManager);
        Comparison?.SelectArticulation(newValue);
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

    protected override void Dispose(bool disposing)
    {
        if (disposing)
        {
            EndColorEdit();
            _mapData.SetEditState(this, false);
            _mapData.EditStateChanged -= OnMapDataEditStateChanged;
            PropertyChanged -= OnSelfPropertyChanged;
            SelectedArticulation?.UnregisterUndoManager();
            if (Part != null) Part.PropertyChanged -= OnPartPropertyChanged;
        }

        base.Dispose(disposing);
    }
}
