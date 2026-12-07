using CommunityToolkit.Mvvm.ComponentModel;

namespace QBDrumMap.Class.MapModels;

public partial class KitListItem : ObservableObject
{
    [ObservableProperty]
    private int pluginID;

    [ObservableProperty]
    private string pluginName = string.Empty;

    [ObservableProperty]
    private int pluginDisplayOrder;

    [ObservableProperty]
    private int kitID;

    [ObservableProperty]
    private string kitName = string.Empty;

    [ObservableProperty]
    private int kitDisplayOrder;

    [ObservableProperty]
    private bool isChecked;
}
