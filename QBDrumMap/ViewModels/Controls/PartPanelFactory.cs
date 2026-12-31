using libQBAvalonia.Attributes;
using libQBAvalonia.DialogServices;
using libQBAvalonia.UndoRedo;
using libQBAvalonia.WindowServices;
using QBDrumMap.Class.MapModels;
using QBDrumMap.Contracts.Services;

namespace QBDrumMap.ViewModels.Controls;

[DISingleton]
public class PartPanelFactory
{
    private readonly MapData _mapData;
    private readonly IDialogService _dialog;
    private readonly IWindowService _windowService;
    private readonly IUndoManager _undoManager;
    private readonly ISettingService _settingService;

    public PartPanelFactory(
        MapData mapData,
        IDialogService dialog,
        IWindowService windowService,
        IUndoManager undoManager,
        ISettingService settingService)
    {
        _mapData = mapData;
        _dialog = dialog;
        _windowService = windowService;
        _undoManager = undoManager;
        _settingService = settingService;
    }

    public PartPanelViewModel Create(Part part, ComparisonPaneViewModel comparison = null)
    {
        return new PartPanelViewModel(_mapData, _dialog, _windowService, _undoManager, _settingService, part, comparison);
    }
}
