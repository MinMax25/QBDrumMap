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

[DIPage<PartsPage>(CacheMode = PageCacheMode.Enabled)]
public partial class PartsViewModel : ViewModelBase
{
    private readonly MapData _mapData;
    private readonly IDialogService _dialog;
    private readonly IUndoManager _undoManager;
    private readonly PartPanelFactory _partPanelFactory;
    private readonly ComparisonPaneViewModel _comparison;

    [ObservableProperty]
    private ObservableCollection<Part> _selectedParts = new();

    [ObservableProperty]
    private Part _selectedPart;

    [ObservableProperty]
    private bool _isContentEnabled;

    [ObservableProperty]
    private PartPanelViewModel _contentViewModel;

    public ObservableCollection<Part> Parts => _mapData.Parts;

    public DataGridCollectionView PartsView { get; }

    public PartsViewModel(
        MapData mapData,
        IDialogService dialog,
        IUndoManager undoManager,
        PartPanelFactory partPanelFactory,
        ComparisonPaneFactory comparisonPaneFactory = null)
    {
        _mapData = mapData;
        _dialog = dialog;
        _undoManager = undoManager;
        _partPanelFactory = partPanelFactory;

        PartsView = new DataGridCollectionView(Parts);
        PartsView.SortDescriptions.Add(DataGridSortDescription.FromPath(nameof(Part.DisplayOrder)));
        _comparison = comparisonPaneFactory?.Create();
        InitializeData();
        ContentViewModel = _partPanelFactory.Create(null, _comparison);

        _mapData.Loaded += OnMapDataLoaded;
        _mapData.Saved += OnMapDataSaved;
        _mapData.EditStateChanged += OnMapDataEditStateChanged;
        PropertyChanged += OnSelfPropertyChanged;
    }

    [RelayCommand]
    private void Add() => AddPart();

    [RelayCommand]
    private void AddPart()
    {
        int id = _mapData.NewPartID();
        string name = $"Part{id}";
        while (Parts.Any(part => part.Name == name))
        {
            id = _mapData.NewPartID();
            name = $"Part{id}";
        }

        var part = new Part
        {
            ID = id,
            Name = name
        };

        Parts.AddItem(part, x => x.DisplayOrder, PartsView.Refresh);
        SelectedPart = part;
    }

    [RelayCommand]
    private void MoveTop() => Parts.MoveTop(GetEffectiveSelection(), x => x.DisplayOrder, PartsView.Refresh);

    [RelayCommand]
    private void MoveUp() => Parts.MoveUp(GetEffectiveSelection(), x => x.DisplayOrder, PartsView.Refresh);

    [RelayCommand]
    private void MoveDown() => Parts.MoveDown(GetEffectiveSelection(), x => x.DisplayOrder, PartsView.Refresh);

    [RelayCommand]
    private void MoveBottom() => Parts.MoveBottom(GetEffectiveSelection(), x => x.DisplayOrder, PartsView.Refresh);

    [RelayCommand]
    private async Task DeleteSelectedPartsAsync()
    {
        var targets = GetEffectiveSelection().ToArray();
        if (targets.Length == 0)
        {
            return;
        }

        string names = string.Join(", ", targets.Select(x => x.Name));
        string message = string.Format(
            Text("Message_Command_Delete", "Delete {0}: {1}?"),
            NameText("Part", "Part"),
            names);

        if (await _dialog.ShowConfirmAsync(message, Text("Title_Command_Delete", "Delete")) != true)
        {
            return;
        }

        foreach (var part in targets)
        {
            foreach (var articulation in part.Articulations.ToArray())
            {
                var targetPitches = _mapData.Plugins
                    .SelectMany(x => x.Kits)
                    .SelectMany(x => x.Pitches)
                    .Where(x => x.ArticulationID == articulation.ID)
                    .ToArray();

                foreach (var kitPitch in targetPitches)
                {
                    kitPitch.ArticulationID = 0;
                }
            }

            part.Articulations.Clear();
            Parts.Remove(part);
        }

        SelectedParts.Clear();
        SelectedPart = null;
    }

    private ObservableCollection<Part> GetEffectiveSelection()
    {
        if (SelectedParts != null && SelectedParts.Count > 0)
        {
            return SelectedParts;
        }

        if (SelectedPart != null)
        {
            return new ObservableCollection<Part> { SelectedPart };
        }

        return new ObservableCollection<Part>();
    }

    partial void OnSelectedPartChanged(Part oldValue, Part newValue)
    {
        oldValue?.UnregisterUndoManager();
        newValue?.RegisterUndoManager(_undoManager);

        IsCommandEnabled = !_mapData.EditState;
        IsContentEnabled = SelectedPart != null;

        if (SelectedPart != ContentViewModel?.Part)
        {
            ContentViewModel?.Dispose();
        }

        _comparison?.CancelAudition();
        ContentViewModel = _partPanelFactory.Create(SelectedPart, _comparison);
    }

    public override void OnNavigatedTo(object parameter) => _comparison?.Enter();

    public override void OnNavigatedFrom() => _comparison?.Leave();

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
        PartsView.Refresh();
    }

    private void InitializeData()
    {
        SelectedParts.Clear();
        SelectedPart = null;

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
            _mapData.Loaded -= OnMapDataLoaded;
            _mapData.Saved -= OnMapDataSaved;
            _mapData.EditStateChanged -= OnMapDataEditStateChanged;
            PropertyChanged -= OnSelfPropertyChanged;

            ContentViewModel?.Dispose();
            _comparison?.Dispose();
            SelectedParts.Clear();
        }

        base.Dispose(disposing);
    }
}
