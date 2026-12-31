using libQBAvalonia.Attributes;
using libQBAvalonia.DialogServices;
using libQBAvalonia.UndoRedo;
using libQBAvalonia.WindowServices;
using QBDrumMap.Class.MapModels;
using QBDrumMap.Contracts.Services;

namespace QBDrumMap.ViewModels.Controls;

[DISingleton]
public class KitPitchesPanelFactory
{
    private readonly MapData _mapData;
    private readonly IDialogService _dialog;
    private readonly IWindowService _windowService;
    private readonly IUndoManager _undoManager;
    private readonly ISettingService _settingService;
    private readonly IMidiService _midiService;

    public KitPitchesPanelFactory(
        MapData mapData,
        IDialogService dialog,
        IWindowService windowService,
        IUndoManager undoManager,
        ISettingService settingService,
        IMidiService midiService)
    {
        _mapData = mapData;
        _dialog = dialog;
        _windowService = windowService;
        _undoManager = undoManager;
        _settingService = settingService;
        _midiService = midiService;
    }

    public KitPitchesPanelViewModel Create(Kit kit, bool sameKit, bool enableMidiThru = true)
    {
        return new KitPitchesPanelViewModel(_mapData, _dialog, _windowService, _undoManager, _settingService, _midiService, kit, sameKit, enableMidiThru);
    }
}
