using System.Diagnostics;
using System.IO;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using libMidi.Messages;
using libMidi.SMF;
using libQBAvalonia.Attributes;
using libQBAvalonia.DialogServices;
using libQBAvalonia.Localization;
using QBDrumMap.Class.Enums;
using QBDrumMap.Class.MapModels;
using QBDrumMap.Contracts.Services;
using QBDrumMap.Utilities;
using QBDrumMap.Views;

namespace QBDrumMap.ViewModels;

[DIPage<ConvertMidiPage>(CacheMode = PageCacheMode.Enabled)]
public partial class ConvertMidiViewModel : KitListViewModelBase
{
    private readonly MapData _mapData;
    private readonly IDialogService _dialog;
    private readonly ISettingService _settingService;

    [ObservableProperty]
    [NotifyCanExecuteChangedFor(nameof(ConvertCommand))]
    [NotifyPropertyChangedFor(nameof(CanDragMidi))]
    private Kit _baseOn;

    [ObservableProperty]
    [NotifyCanExecuteChangedFor(nameof(ConvertCommand))]
    [NotifyPropertyChangedFor(nameof(CanDragMidi))]
    private string _lastConvertMIDIFilePath = string.Empty;

    public ISettingService Setting => _settingService;

    public IReadOnlyList<MIDIFormat> MidiFormatChoices { get; } = Enum.GetValues<MIDIFormat>();

    public IEnumerable<Kit> BaseOnComboSource =>
        _mapData.Plugins
            .OrderBy(x => x.DisplayOrder)
            .SelectMany(x => x.Kits.OrderBy(k => k.DisplayOrder))
            .ToArray();

    public bool CanDragMidi =>
        !string.IsNullOrWhiteSpace(LastConvertMIDIFilePath) && BaseOn != null;

    private bool CanConvert =>
        CanDragMidi && CheckedKitsCount > 0;

    public ConvertMidiViewModel(
        MapData mapData,
        IDialogService dialog,
        ISettingService settingService)
    {
        _mapData = mapData;
        _dialog = dialog;
        _settingService = settingService;

        InitializeData();

        _mapData.Loaded += OnMapDataLoaded;
        _mapData.Saved += OnMapDataSaved;
    }

    protected override void OnCheckedKitsChanged()
    {
        ConvertCommand.NotifyCanExecuteChanged();
    }

    [RelayCommand]
    private async Task OpenFileAsync()
    {
        var path = await _dialog.ShowOpenFileDialog(
            Text("Common_OpenFile", "Open File"),
            $"{Text("FileType_Midi", "MIDI File")} (*.mid)|*.mid",
            GetValidFilePath(string.IsNullOrWhiteSpace(LastConvertMIDIFilePath) ? Setting.LastConvertMidiFilePath : LastConvertMIDIFilePath));

        if (string.IsNullOrWhiteSpace(path))
        {
            return;
        }

        LastConvertMIDIFilePath = path;
        Setting.LastConvertMidiFilePath = path;
    }

    [RelayCommand]
    private void DropFile(string path)
    {
        if (!string.IsNullOrWhiteSpace(path)
            && Path.GetExtension(path).Equals(".mid", StringComparison.OrdinalIgnoreCase))
        {
            LastConvertMIDIFilePath = path;
            if (File.Exists(path))
            {
                Setting.LastConvertMidiFilePath = path;
            }
        }
    }

    [RelayCommand(CanExecute = nameof(CanConvert))]
    private async Task ConvertAsync()
    {
        string title = string.Format(Text("Title_ConvertBaseOnKit", "Convert Base On Kit = '{0}'"), BaseOn?.Name);

        if (!File.Exists(LastConvertMIDIFilePath))
        {
            await _dialog.ShowAlertAsync(Text("Alert_FileNotFound", "File not found."), title);
            LastConvertMIDIFilePath = string.Empty;
            return;
        }

        try
        {
            MidiData baseMIDI = SMFLoader.Load(LastConvertMIDIFilePath);
            ArticulationMap baseArticMap = ArticulationMap.GetArticulationMap(_mapData, BaseOn.Name);

            var allEvents = baseMIDI.GetAllEvents();
            var systemEvents = allEvents.Where(x => x.Channel == 0).ToList();
            var channelEvents = allEvents.Where(x => x.Channel > 0).ToList();

            if (Setting.ConvertMIDIFormat == MIDIFormat.Format0)
            {
                ConvertToFormat0(baseMIDI, baseArticMap, channelEvents);
            }
            else
            {
                ConvertToFormat1(baseMIDI, baseArticMap, systemEvents, channelEvents);
            }

            await _dialog.ShowInformationAsync(Text("Message_ProcessComplete", "Process completed."), title);
        }
        catch (Exception ex)
        {
            Trace.TraceError($"[ConvertMidiViewModel] {title}: {ex}");
            Debug.WriteLine($"[ConvertMidiViewModel] {title}: {ex}");
            string message = ex is SafeOutputPathException
                ? Text("Error_InvalidOutputPath", "The output path is invalid or cannot be accessed safely.")
                : Text("MIDIError", "An error occurred during MIDI data processing");
            await _dialog.ShowErrorAsync(message, title);
        }
    }

    private void OnMapDataLoaded(object sender, DrumMapIOEventArgs e)
    {
        InitializeData();
    }

    private void OnMapDataSaved(object sender, DrumMapIOEventArgs e)
    {
        InitializeData();
    }

    public void InitializeData()
    {
        RebuildKits(_mapData);
        OnPropertyChanged(nameof(BaseOnComboSource));
    }

    private static string GetValidFilePath(string path)
    {
        if (File.Exists(path))
        {
            return path;
        }

        return Environment.GetFolderPath(Environment.SpecialFolder.DesktopDirectory);
    }

    private void ConvertToFormat0(MidiData baseMIDI, ArticulationMap baseArticMap, List<MidiEvent> channelEvents)
    {
        string baseDir = Path.GetDirectoryName(baseMIDI.FilePath) ?? string.Empty;
        string convertedFilePath = SafeOutputPath.ResolveDirectory(baseDir, $"{Path.GetFileNameWithoutExtension(baseMIDI.FilePath)} Converted");

        SafeOutputPath.PrepareCleanMidiFormat0Directory(baseDir, convertedFilePath);

        var checkedKits = GetCheckedKits().ToArray();
        var batch = new SafeOutputBatch(convertedFilePath);
        var orderedKits = _mapData.Plugins
            .OrderBy(p => p.DisplayOrder)
            .ThenBy(p => p.ID)
            .SelectMany(p => p.Kits.OrderBy(k => k.DisplayOrder).ThenBy(k => k.ID))
            .ToArray();

        string baseTrackName = $"#{baseArticMap.Name}";
        batch.ReserveExactFileNames(
            convertedFilePath,
            orderedKits.Select(k => k.Name).Concat(checkedKits.Select(k => k.KitName)).Append(baseTrackName),
            ".mid");

        batch.ResolveFile(convertedFilePath, baseTrackName, ".mid", checkFileSystem: false);
        foreach (var modelKit in orderedKits)
        {
            batch.ResolveFile(convertedFilePath, modelKit.Name, ".mid", checkFileSystem: false);
        }

        var generatedFiles = new List<string>();

        MidiData dstMIDI = CreateUnassignedFormat0Midi(baseMIDI, baseArticMap, channelEvents);
        if (dstMIDI != null)
        {
            dstMIDI.FilePath = batch.ResolveFile(convertedFilePath, baseTrackName, ".mid", checkFileSystem: true);
            SMFConverter.SaveMidiData(dstMIDI, filter: false);
            generatedFiles.Add(dstMIDI.FilePath);
        }

        foreach (var drumKit in checkedKits)
        {
            ArticulationMap dstArticMap = ArticulationMap.GetArticulationMap(_mapData, drumKit.KitName);
            dstMIDI = CreateSingleKitFormat0Midi(baseMIDI, baseArticMap, dstArticMap, drumKit.KitName, channelEvents);

            dstMIDI.FilePath = batch.ResolveFile(convertedFilePath, drumKit.KitName, ".mid", checkFileSystem: true);
            SMFConverter.SaveMidiData(dstMIDI, filter: false);
            generatedFiles.Add(dstMIDI.FilePath);
        }

        SafeOutputPath.WriteMidiFormat0Manifest(baseDir, convertedFilePath, generatedFiles);
    }

    public bool TryCreateDragMidiFile(string kitName, out string outputPath, out string errorMessage, string tempDirectory = null)
        => TryCreateDragMidiFileCore(kitName, false, out outputPath, out errorMessage, tempDirectory);

    public bool TryCreateUnassignedDragMidiFile(out string outputPath, out string errorMessage, string tempDirectory = null)
        => TryCreateDragMidiFileCore(null, true, out outputPath, out errorMessage, tempDirectory);

    private bool TryCreateDragMidiFileCore(string kitName, bool unassigned, out string outputPath, out string errorMessage, string tempDirectory)
    {
        outputPath = null;
        errorMessage = null;

        if (!CanDragMidi || (!unassigned && string.IsNullOrWhiteSpace(kitName)))
        {
            return false;
        }

        if (!File.Exists(LastConvertMIDIFilePath))
        {
            LastConvertMIDIFilePath = string.Empty;
            errorMessage = Text("Alert_FileNotFound", "File not found.");
            return false;
        }

        string reservedPath = null;
        try
        {
            MidiData baseMIDI = SMFLoader.Load(LastConvertMIDIFilePath);
            ArticulationMap baseArticMap = ArticulationMap.GetArticulationMap(_mapData, BaseOn.Name);
            var channelEvents = baseMIDI.GetAllEvents().Where(x => x.Channel > 0).ToList();
            MidiData dstMIDI;
            if (unassigned)
            {
                kitName = $"#{baseArticMap.Name}";
                dstMIDI = CreateUnassignedFormat0Midi(baseMIDI, baseArticMap, channelEvents);
                if (dstMIDI == null)
                {
                    errorMessage = Text("Message_NoUnassignedMidi", "There are no unassigned notes to export.");
                    return false;
                }
            }
            else
            {
                ArticulationMap dstArticMap = ArticulationMap.GetArticulationMap(_mapData, kitName);
                dstMIDI = CreateSingleKitFormat0Midi(baseMIDI, baseArticMap, dstArticMap, kitName, channelEvents);
            }
            string targetTempDir = string.IsNullOrWhiteSpace(tempDirectory)
                ? MidiDragDropTempStorage.GetDefaultTempDirectory()
                : tempDirectory;

            reservedPath = MidiDragDropTempStorage.ReserveUniqueMidiFilePath(targetTempDir, LastConvertMIDIFilePath, kitName);
            dstMIDI.FilePath = reservedPath;
            SMFConverter.SaveMidiData(dstMIDI, filter: false);
            MidiDragDropTempStorage.VerifyGeneratedFile(reservedPath);

            outputPath = reservedPath;
            return true;
        }
        catch (Exception ex)
        {
            if (!string.IsNullOrWhiteSpace(reservedPath))
            {
                try
                {
                    if (File.Exists(reservedPath))
                    {
                        File.Delete(reservedPath);
                    }
                }
                catch (Exception cleanupEx)
                {
                    Trace.TraceWarning($"[ConvertMidiViewModel] Failed to remove partial temp file '{reservedPath}': {cleanupEx.Message}");
                }
            }

            string title = string.Format(Text("Title_ConvertBaseOnKit", "Convert Base On Kit = '{0}'"), BaseOn?.Name);
            Trace.TraceError($"[ConvertMidiViewModel] Drag MIDI '{kitName}' ({title}): {ex}");
            Debug.WriteLine($"[ConvertMidiViewModel] Drag MIDI '{kitName}' ({title}): {ex}");
            errorMessage = ex is SafeOutputPathException
                ? Text("Error_InvalidOutputPath", "The output path is invalid or cannot be accessed safely.")
                : Text("MIDIError", "An error occurred during MIDI data processing");
            return false;
        }
    }

    public async Task ShowDragErrorAsync(string errorMessage)
    {
        if (string.IsNullOrWhiteSpace(errorMessage))
        {
            return;
        }

        string title = string.Format(Text("Title_ConvertBaseOnKit", "Convert Base On Kit = '{0}'"), BaseOn?.Name);
        await _dialog.ShowErrorAsync(errorMessage, title);
    }

    private static MidiData CreateUnassignedFormat0Midi(MidiData source, ArticulationMap baseArticMap, List<MidiEvent> channelEvents)
    {
        MidiData result = new(source.Division);
        Track track = new(result);
        track.EventAdd(new MidiEvent(track) { AbsoluteTick = 0, Message = new SequenceTrackName($"#{baseArticMap.Name}") });
        ConvertChannelEvents(channelEvents, baseArticMap, baseArticMap, track, true);
        if (!track.Events.Any(x => x.Message is NoteOn))
        {
            return null;
        }

        result.AddTrack(track);
        result.Organize();
        return result;
    }

    private static MidiData CreateSingleKitFormat0Midi(
        MidiData baseMIDI,
        ArticulationMap baseArticMap,
        ArticulationMap dstArticMap,
        string kitName,
        List<MidiEvent> channelEvents)
    {
        MidiData dstMIDI = new(baseMIDI.Division);
        Track dstTrack = new(dstMIDI);
        dstTrack.EventAdd(new MidiEvent(dstTrack) { AbsoluteTick = 0, Message = new SequenceTrackName(kitName) });

        ConvertChannelEvents(channelEvents, baseArticMap, dstArticMap, dstTrack);

        dstMIDI.AddTrack(dstTrack);
        dstMIDI.Organize();
        return dstMIDI;
    }

    private void ConvertToFormat1(MidiData baseMIDI, ArticulationMap baseArticMap, List<MidiEvent> systemEvents, List<MidiEvent> channelEvents)
    {
        MidiData dstMIDI = new(baseMIDI.Division);

        Track sysTrack = new(dstMIDI);
        foreach (var midiEvent in systemEvents)
        {
            if (midiEvent.Message is SequenceTrackName sequenceTrackName)
            {
                sysTrack.EventAdd(midiEvent with { Message = new SequenceTrackName($"{sequenceTrackName.Text} Converted") });
            }
            else
            {
                sysTrack.EventAdd(midiEvent);
            }
        }
        dstMIDI.AddTrack(sysTrack);

        Track outTrack = new(dstMIDI);
        outTrack.EventAdd(new MidiEvent(outTrack) { AbsoluteTick = 0, Message = new SequenceTrackName($"#{baseArticMap.Name}") });
        ConvertChannelEvents(channelEvents, baseArticMap, baseArticMap, outTrack, true);

        if (outTrack.Events.Any(x => x.Message is NoteOn))
        {
            dstMIDI.AddTrack(outTrack);
        }

        foreach (var drumKit in GetCheckedKits())
        {
            ArticulationMap dstArticMap = ArticulationMap.GetArticulationMap(_mapData, drumKit.KitName);
            Track dstTrack = new(dstMIDI);
            dstTrack.EventAdd(new MidiEvent(dstTrack) { AbsoluteTick = 0, Message = new SequenceTrackName(drumKit.KitName) });

            ConvertChannelEvents(channelEvents, baseArticMap, dstArticMap, dstTrack);
            dstMIDI.AddTrack(dstTrack);
        }

        dstMIDI.Organize();
        string dir = Path.GetDirectoryName(baseMIDI.FilePath) ?? string.Empty;
        dstMIDI.FilePath = SafeOutputPath.ResolveFile(dir, $"{Path.GetFileNameWithoutExtension(baseMIDI.FilePath)} Converted", ".mid");
        SMFConverter.SaveMidiData(dstMIDI, filter: false);
    }

    private static void ConvertChannelEvents(List<MidiEvent> channelEvents, ArticulationMap baseArticMap, ArticulationMap dstArticMap, Track dstTrack, bool isOut = false)
    {
        foreach (var midiEvent in channelEvents)
        {
            if (midiEvent.Message is ChannelNoteMessage note)
            {
                int dstPitch = GetPitch(baseArticMap, dstArticMap, note.Pitch);

                if (!isOut && dstPitch >= 0)
                {
                    dstTrack.EventAdd(midiEvent with { Message = note with { Pitch = (byte)dstPitch } });
                }

                if (isOut && dstPitch < 0)
                {
                    dstTrack.EventAdd(midiEvent with { Message = note with { Pitch = note.Pitch } });
                }
            }
            else
            {
                dstTrack.EventAdd(midiEvent);
            }
        }
    }

    protected static int GetPitch(ArticulationMap baseArticMap, ArticulationMap dstArticMap, byte basePitch)
    {
        var baseItem = baseArticMap?.Items.FirstOrDefault(i => !i.IsSub && i.Pitches.Contains(basePitch));
        if (baseItem != null)
        {
            var dstItem = dstArticMap?.Items.FirstOrDefault(i => i.ID == baseItem.ID);
            if (dstItem != null)
            {
                return dstItem.Pitch;
            }
        }

        return -1;
    }

    private static string Text(string key, string fallback)
        => LocalizationManager.Instance[$"QBDrumMap.Resources.{key}"] ?? fallback;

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
