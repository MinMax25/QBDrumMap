using Avalonia.Collections;
using Avalonia.Controls;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using libQBAvalonia.Attributes;
using libQBAvalonia.WindowServices;
using QBDrumMap.Class.MapModels;
using QBDrumMap.Extensions;
using QBDrumMap.Views;

namespace QBDrumMap.ViewModels;

[DIWindow<SearchArticulation>]
public partial class SearchArticulationViewModel : ViewModelBase, IResultProvider<Articulation>
{
    private static string _savedFilter = string.Empty;

    private Articulation _confirmedArticulation;

    public event EventHandler CloseRequested;

    public DataGridCollectionView Articulations { get; }

    [ObservableProperty]
    private string _filterArticulationName = string.Empty;

    public Articulation GetResult()
    {
        return _confirmedArticulation;
    }

    public SearchArticulationViewModel(MapData mapData)
    {
        var artics = mapData.Parts
            .OrderBy(x => x.DisplayOrder)
            .SelectMany(x => x.Articulations.OrderBy(z => z.DisplayOrder))
            .ToList();

        Articulations = new DataGridCollectionView(artics);

        FilterArticulationName = _savedFilter;
    }

    partial void OnFilterArticulationNameChanged(string value)
    {
        _savedFilter = value ?? string.Empty;
        Func<object, bool> filter = TextFilter.IsActive(_savedFilter) ? FilterMethod : null;
        if (Articulations.Filter != filter)
        {
            Articulations.Filter = filter;
        }
        else if (filter != null)
        {
            Articulations.Refresh();
        }
    }

    [RelayCommand]
    private void ConfirmArticulation(Articulation articulation)
    {
        if (articulation == null || _confirmedArticulation != null)
        {
            return;
        }

        _confirmedArticulation = articulation;
        CloseRequested?.Invoke(this, EventArgs.Empty);
    }

    private bool FilterMethod(object obj)
    {
        if (obj is not Articulation articulation)
        {
            return false;
        }

        return TextFilter.Matches(articulation.Name, FilterArticulationName);
    }
}
