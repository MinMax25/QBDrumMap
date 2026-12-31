using libQBAvalonia.Attributes;
using libQBAvalonia.DialogServices;
using libQBAvalonia.UndoRedo;
using QBDrumMap.Class.MapModels;
using QBDrumMap.Contracts.Services;

namespace QBDrumMap.ViewModels.Controls;

[DISingleton]
public class ComparisonPaneFactory
{
    private readonly MapData _mapData;
    private readonly IUndoManager _undoManager;
    private readonly IDialogService _dialog;
    private readonly ISettingService _settingService;
    private readonly IMidiService _midiService;
    private readonly IMidiAuditionService _audition;

    public ComparisonPaneFactory(
        MapData mapData,
        IUndoManager undoManager,
        IDialogService dialog,
        ISettingService settingService,
        IMidiService midiService,
        IMidiAuditionService audition)
    {
        _mapData = mapData;
        _undoManager = undoManager;
        _dialog = dialog;
        _settingService = settingService;
        _midiService = midiService;
        _audition = audition;
    }

    public ComparisonPaneViewModel Create()
        => new(_mapData, new ArticulationComparisonViewModel(_mapData, _undoManager), _dialog, _settingService, _midiService, _audition);
}
