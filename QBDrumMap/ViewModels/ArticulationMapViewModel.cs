using Avalonia.Collections;
using CommunityToolkit.Mvvm.ComponentModel;
using libQBAvalonia.Attributes;
using libQBAvalonia.WindowServices;
using QBDrumMap.Class.MapModels;
using QBDrumMap.Views;

namespace QBDrumMap.ViewModels;

[DIWindow<ArticulationMapView>]
public partial class ArticulationMapViewModel : ViewModelBase, IParameterReceiver
{
    private readonly MapData _mapData;

    [ObservableProperty]
    private DataGridCollectionView _articulationMapView;

    [ObservableProperty]
    private Plugin _plugin;

    [ObservableProperty]
    private Kit _kit;

    [ObservableProperty]
    private ArticulationMapItem _selectedRow;

    public ArticulationMapViewModel(MapData mapData)
    {
        _mapData = mapData;
    }

    public void ReceiveParameter(object parameter)
    {
        if (parameter is not Kit kit)
        {
            return;
        }

        Kit = kit;
        Plugin = _mapData.Plugins.FirstOrDefault(p => p.Kits.Any(k => k.ID == Kit.ID));

        var articMap = ArticulationMap.GetArticulationMap(_mapData, Kit.Name);
        ArticulationMapView = new DataGridCollectionView(articMap.Items);
    }
}
