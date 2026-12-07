using System.Collections.ObjectModel;
using Avalonia.Collections;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using libQBAvalonia.Attributes;
using QBDrumMap.Class.MapModels;
using QBDrumMap.Views;

namespace QBDrumMap.ViewModels;

[DIPage<ArticulationsPage>(CacheMode = PageCacheMode.Enabled)]
public partial class ArticulationsViewModel : ViewModelBase
{
    private readonly MapData _mapData;

    [ObservableProperty]
    private ObservableCollection<Articulation> _articulations = new();

    [ObservableProperty]
    private ObservableCollection<Articulation> _selectedArticulations = new();

    [ObservableProperty]
    private Articulation _selectedArticulation;

    public DataGridCollectionView ArticulationsView { get; }

    public ArticulationsViewModel(MapData mapData)
    {
        _mapData = mapData;
        ArticulationsView = new DataGridCollectionView(Articulations);
        ArticulationsView.SortDescriptions.Add(DataGridSortDescription.FromPath(nameof(Articulation.DrumMapOrder)));
        ArticulationsView.SortDescriptions.Add(DataGridSortDescription.FromPath(nameof(Articulation.DisplayOrder)));
        InitializeData();
        _mapData.Loaded += OnMapDataLoaded;
        _mapData.Saved += OnMapDataSaved;
    }

    public override void OnNavigatedTo(object parameter)
    {
        base.OnNavigatedTo(parameter);
        InitializeData();
    }

    [RelayCommand]
    private void MoveTop() => Articulations.MoveTop(GetEffectiveSelection(), x => x.DrumMapOrder, ArticulationsView.Refresh);

    [RelayCommand]
    private void MoveUp() => Articulations.MoveUp(GetEffectiveSelection(), x => x.DrumMapOrder, ArticulationsView.Refresh);

    [RelayCommand]
    private void MoveDown() => Articulations.MoveDown(GetEffectiveSelection(), x => x.DrumMapOrder, ArticulationsView.Refresh);

    [RelayCommand]
    private void MoveBottom() => Articulations.MoveBottom(GetEffectiveSelection(), x => x.DrumMapOrder, ArticulationsView.Refresh);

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

    private void OnMapDataLoaded(object sender, DrumMapIOEventArgs e)
    {
        InitializeData();
    }

    private void OnMapDataSaved(object sender, DrumMapIOEventArgs e)
    {
        InitializeData();
    }

    private void InitializeData()
    {
        SelectedArticulations.Clear();
        SelectedArticulation = null;
        Articulations.Clear();

        var source = _mapData.Parts
            .SelectMany(x => x.Articulations)
            .OrderBy(x => x.DrumMapOrder)
            .ThenBy(x => x.DisplayOrder);

        foreach (var item in source)
        {
            Articulations.Add(item);
        }
    }

    protected override void Dispose(bool disposing)
    {
        if (disposing)
        {
            _mapData.Loaded -= OnMapDataLoaded;
            _mapData.Saved -= OnMapDataSaved;
        }

        base.Dispose(disposing);
    }
}
