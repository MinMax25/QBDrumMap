using libQBAvalonia.Attributes;
using libQBAvalonia.DialogServices;
using libQBAvalonia.UndoRedo;
using QBDrumMap.Class.MapModels;
using QBDrumMap.Contracts.Services;

namespace QBDrumMap.ViewModels.Controls;

[DISingleton]
public class KitPanelFactory
{
    private readonly MapData _mapData;
    private readonly IDialogService _dialog;
    private readonly IUndoManager _undoManager;
    private readonly ISettingService _settingService;
    private readonly IMidiService _midiService;
    private readonly KitPitchesPanelFactory _kitPitchesPanelFactory;

    public KitPanelFactory(
        MapData mapData,
        IDialogService dialog,
        IUndoManager undoManager,
        ISettingService settingService,
        IMidiService midiService,
        KitPitchesPanelFactory kitPitchesPanelFactory)
    {
        _mapData = mapData;
        _dialog = dialog;
        _undoManager = undoManager;
        _settingService = settingService;
        _midiService = midiService;
        _kitPitchesPanelFactory = kitPitchesPanelFactory;
    }

    public KitPanelViewModel Create(Plugin plugin)
    {
        return new KitPanelViewModel(_mapData, _dialog, _undoManager, _settingService, _midiService, _kitPitchesPanelFactory, plugin);
    }
}
