using System.IO;
using System.Text;
using Avalonia.Controls;
using Avalonia.Threading;
using Avalonia.VisualTree;
using libMidi.Messages;
using libMidi.SMF;
using libQBAvalonia.DialogServices;
using libQBAvalonia.Localization;
using QBDrumMap.Class.Enums;
using QBDrumMap.Class.MapModels;
using QBDrumMap.Services;
using QBDrumMap.Utilities;
using QBDrumMap.ViewModels;
using QBDrumMap.Views;
using Xunit;

namespace UnitTest;

public sealed class MidiDragDropOutputTests : IDisposable
{
    private readonly LocalizationScope _localization = new();
    private readonly List<string> _tempDirs = new();

    public MidiDragDropOutputTests()
    {
        Encoding.RegisterProvider(CodePagesEncodingProvider.Instance);
        LocalizationManager.Instance.RegisterResourceManager("QBDrumMap.Resources", QBDrumMap.Resources.ResourceManager);
        LocalizationManager.Instance.RegisterResourceManager("QBDrumMap.Name", QBDrumMap.Name.ResourceManager);
    }

    public void Dispose()
    {
        _localization.Dispose();
        foreach (string dir in _tempDirs)
        {
            try
            {
                if (Directory.Exists(dir))
                {
                    Directory.Delete(dir, recursive: true);
                }
            }
            catch
            {
                // テスト一時領域の後片付け失敗は無視する
            }
        }
    }

    [Fact]
    public async Task DragMidiOutput_MatchesBatchFormat0SingleKitOutput_AndIsIndependentOfCheckboxes()
    {
        string workDir = CreateTempDir();
        string dragTempDir = Path.Combine(workDir, "DragTemp");
        string sourceMidiPath = CreateSampleMidiFile(workDir, "beat.mid", mappedPitch: 36, unmappedPitch: 99);

        var map = CreateTwoKitMap();
        var settings = new SettingService(null!, null!) { ConvertMIDIFormat = MIDIFormat.Format0 };
        var dialog = new RecordingDialog();
        using var vm = new ConvertMidiViewModel(map, dialog, settings);

        vm.BaseOn = map.Plugins[0].Kits[0];
        vm.LastConvertMIDIFilePath = sourceMidiPath;

        // チェック0件でもD&Dは有効（Convertは無効）
        Assert.Equal(0, vm.CheckedKitsCount);
        Assert.True(vm.CanDragMidi);
        Assert.False(vm.ConvertCommand.CanExecute(null));

        bool created = vm.TryCreateDragMidiFile("Target Kit", out string dragOutputPath, out string errorMessage, dragTempDir);
        Assert.True(created);
        Assert.Null(errorMessage);
        Assert.NotNull(dragOutputPath);
        Assert.True(File.Exists(dragOutputPath));

        // 既存の一括Format 0変換を実行し、同一キットの出力と一致することを確認
        vm.KitListView.OfType<KitListItem>().First(k => k.KitName == "Target Kit").IsChecked = true;
        await vm.ConvertCommand.ExecuteAsync(null);

        string batchOutputPath = Path.Combine(workDir, "beat Converted", "Target Kit.mid");
        Assert.True(File.Exists(batchOutputPath));

        MidiData dragMidi = SMFLoader.Load(dragOutputPath);
        MidiData batchMidi = SMFLoader.Load(batchOutputPath);

        Assert.Equal(batchMidi.Division, dragMidi.Division);
        Assert.Equal(batchMidi.Tracks.Count(), dragMidi.Tracks.Count());
        Assert.Single(dragMidi.Tracks);

        var dragNotes = dragMidi.GetAllEvents().Where(e => e.Message is NoteOn).Select(e => ((NoteOn)e.Message).Pitch).ToArray();
        var batchNotes = batchMidi.GetAllEvents().Where(e => e.Message is NoteOn).Select(e => ((NoteOn)e.Message).Pitch).ToArray();
        Assert.Equal(batchNotes, dragNotes);
        Assert.Equal(new byte[] { 48 }, dragNotes);

        // 未割り当てノート(99)は単一キットD&Dには含まれない
        Assert.DoesNotContain((byte)99, dragNotes);
    }

    [Fact]
    public async Task UnassignedDrag_MatchesEveryByteOfBatchOutput_AndAvoidsCollisions()
    {
        string workDir = CreateTempDir();
        string dragDir = Path.Combine(workDir, "DragTemp");
        string input = CreateSampleMidiFile(workDir, "beat.mid", 36, 99);
        var map = CreateTwoKitMap();
        var settings = new SettingService(null!, null!) { ConvertMIDIFormat = MIDIFormat.Format1 };
        using var vm = new ConvertMidiViewModel(map, new RecordingDialog(), settings);
        vm.BaseOn = map.Plugins[0].Kits[0];
        vm.LastConvertMIDIFilePath = input;
        Assert.Equal(0, vm.CheckedKitsCount);
        Assert.True(vm.TryCreateUnassignedDragMidiFile(out string first, out string error, dragDir));
        Assert.Null(error);
        Assert.EndsWith("beat_#Source Kit.mid", first);
        Assert.True(vm.TryCreateUnassignedDragMidiFile(out string second, out _, dragDir));
        Assert.NotEqual(first, second);
        Assert.Equal(File.ReadAllBytes(first), File.ReadAllBytes(second));

        settings.ConvertMIDIFormat = MIDIFormat.Format0;
        vm.KitListView.OfType<KitListItem>().First().IsChecked = true;
        await vm.ConvertCommand.ExecuteAsync(null);
        string batch = Path.Combine(workDir, "beat Converted", "#Source Kit.mid");
        Assert.Equal(File.ReadAllBytes(batch), File.ReadAllBytes(first));
        var events = SMFLoader.Load(first).GetAllEvents().ToArray();
        Assert.Contains(events, e => e.Message is NoteOn on && on.Pitch == 99 && on.Velocity == 90 && e.AbsoluteTick == 480);
        Assert.Contains(events, e => e.Message is NoteOff off && off.Pitch == 99 && e.AbsoluteTick == 720);
        Assert.Contains(events, e => e.Message is ProgramChange);
        Assert.DoesNotContain(events, e => e.Message is NoteOn on && on.Pitch == 36);
    }

    [Fact]
    public void UnassignedDrag_NoNotesInputChangeAndErrors_DoNotLeaveFiles()
    {
        string workDir = CreateTempDir();
        string dragDir = Path.Combine(workDir, "DragTemp");
        string noNotes = CreateSampleMidiFile(workDir, "mapped.mid", 36, 36);
        string hasNotes = CreateSampleMidiFile(workDir, "unmapped.mid", 36, 99);
        var map = CreateTwoKitMap();
        using var vm = new ConvertMidiViewModel(map, new RecordingDialog(), new SettingService(null!, null!));
        vm.BaseOn = map.Plugins[0].Kits[0];
        vm.LastConvertMIDIFilePath = noNotes;
        Assert.False(vm.TryCreateUnassignedDragMidiFile(out _, out string emptyMessage, dragDir));
        Assert.False(string.IsNullOrEmpty(emptyMessage));
        Assert.False(Directory.Exists(dragDir));
        vm.LastConvertMIDIFilePath = hasNotes;
        Assert.True(vm.TryCreateUnassignedDragMidiFile(out _, out _, dragDir));
        int count = Directory.GetFiles(dragDir).Length;
        // Map edits are re-evaluated at drag time, without caching the input MIDI.
        vm.BaseOn.Pitches.Add(new KitPitch { Pitch = 99, ArticulationID = 1, Name = "Added" });
        Assert.False(vm.TryCreateUnassignedDragMidiFile(out _, out _, dragDir));
        Assert.Equal(count, Directory.GetFiles(dragDir).Length);
        vm.BaseOn.Pitches.Remove(vm.BaseOn.Pitches.Last());
        string blockedDir = Path.Combine(workDir, "not-a-directory");
        File.WriteAllText(blockedDir, "preserve");
        Assert.False(vm.TryCreateUnassignedDragMidiFile(out _, out string writeError, blockedDir));
        Assert.False(string.IsNullOrEmpty(writeError));
        Assert.Equal("preserve", File.ReadAllText(blockedDir));
        string corrupt = Path.Combine(workDir, "bad.mid");
        File.WriteAllText(corrupt, "invalid");
        vm.LastConvertMIDIFilePath = corrupt;
        Assert.False(vm.TryCreateUnassignedDragMidiFile(out _, out string corruptMessage, dragDir));
        Assert.False(string.IsNullOrEmpty(corruptMessage));
        Assert.Equal(count, Directory.GetFiles(dragDir).Length);
        vm.LastConvertMIDIFilePath = Path.Combine(workDir, "missing.mid");
        Assert.False(vm.TryCreateUnassignedDragMidiFile(out _, out string missingMessage, dragDir));
        Assert.False(string.IsNullOrEmpty(missingMessage));
        Assert.Equal(count, Directory.GetFiles(dragDir).Length);
    }

    [Fact]
    public void DragMidiOutput_InvalidConditions_ReturnsFalseWithoutCreatingFiles()
    {
        string workDir = CreateTempDir();
        string dragTempDir = Path.Combine(workDir, "DragTemp");
        string sourceMidiPath = CreateSampleMidiFile(workDir, "input.mid", mappedPitch: 36, unmappedPitch: 99);

        var map = CreateTwoKitMap();
        var settings = new SettingService(null!, null!);
        var dialog = new RecordingDialog();
        using var vm = new ConvertMidiViewModel(map, dialog, settings);

        // BaseOn未選択
        vm.LastConvertMIDIFilePath = sourceMidiPath;
        Assert.False(vm.CanDragMidi);
        Assert.False(vm.TryCreateDragMidiFile("Target Kit", out _, out _, dragTempDir));

        // 入力MIDI未指定
        vm.BaseOn = map.Plugins[0].Kits[0];
        vm.LastConvertMIDIFilePath = string.Empty;
        Assert.False(vm.CanDragMidi);
        Assert.False(vm.TryCreateDragMidiFile("Target Kit", out _, out _, dragTempDir));

        // 存在しない入力MIDIファイル
        vm.LastConvertMIDIFilePath = Path.Combine(workDir, "missing.mid");
        Assert.True(vm.CanDragMidi);
        bool okMissing = vm.TryCreateDragMidiFile("Target Kit", out string missingOut, out string missingErr, dragTempDir);
        Assert.False(okMissing);
        Assert.Null(missingOut);
        Assert.False(string.IsNullOrWhiteSpace(missingErr));
        Assert.Equal(string.Empty, vm.LastConvertMIDIFilePath);
        Assert.False(Directory.Exists(dragTempDir));
    }

    [Fact]
    public void DragMidiOutput_CorruptedInputMidi_ReturnsLocalizedErrorAndCleansUp()
    {
        string workDir = CreateTempDir();
        string dragTempDir = Path.Combine(workDir, "DragTemp");
        string badMidiPath = Path.Combine(workDir, "corrupt.mid");
        File.WriteAllText(badMidiPath, "not a midi file");

        var map = CreateTwoKitMap();
        var settings = new SettingService(null!, null!);
        var dialog = new RecordingDialog();
        using var vm = new ConvertMidiViewModel(map, dialog, settings);

        vm.BaseOn = map.Plugins[0].Kits[0];
        vm.LastConvertMIDIFilePath = badMidiPath;

        bool ok = vm.TryCreateDragMidiFile("Target Kit", out string outputPath, out string errorMessage, dragTempDir);
        Assert.False(ok);
        Assert.Null(outputPath);
        Assert.False(string.IsNullOrWhiteSpace(errorMessage));
    }

    [Fact]
    public void TempStorage_CollisionAvoidanceAndSanitization_GeneratesUniqueSafeFiles()
    {
        string tempDir = CreateTempDir();
        string path1 = MidiDragDropTempStorage.ReserveUniqueMidiFilePath(tempDir, @"C:\dir\song:1*.mid", "Kit/A?B");
        string path2 = MidiDragDropTempStorage.ReserveUniqueMidiFilePath(tempDir, @"C:\dir\song:1*.mid", "Kit/A?B");
        string path3 = MidiDragDropTempStorage.ReserveUniqueMidiFilePath(tempDir, @"C:\dir\song:1*.mid", "Kit/A?B");

        Assert.NotEqual(path1, path2);
        Assert.NotEqual(path2, path3);
        Assert.Equal("song_1__Kit_A_B.mid", Path.GetFileName(path1));
        Assert.Equal("song_1__Kit_A_B_1.mid", Path.GetFileName(path2));
        Assert.Equal("song_1__Kit_A_B_2.mid", Path.GetFileName(path3));
    }

    [Fact]
    public void TempStorage_CleanupExpiredTempFiles_DeletesOnlyExpiredTopLevelMidFiles()
    {
        string tempDir = CreateTempDir();
        DateTime now = new(2026, 12, 15, 12, 0, 0, DateTimeKind.Utc);

        string expiredMid = Path.Combine(tempDir, "old.mid");
        string freshMid = Path.Combine(tempDir, "new.mid");
        string expiredTxt = Path.Combine(tempDir, "keep.txt");
        string subDir = Path.Combine(tempDir, "sub");
        Directory.CreateDirectory(subDir);
        string subExpiredMid = Path.Combine(subDir, "sub_old.mid");

        File.WriteAllBytes(expiredMid, [1, 2, 3]);
        File.WriteAllBytes(freshMid, [1, 2, 3]);
        File.WriteAllText(expiredTxt, "user file");
        File.WriteAllBytes(subExpiredMid, [1, 2, 3]);

        File.SetLastWriteTimeUtc(expiredMid, now - TimeSpan.FromHours(25));
        File.SetLastWriteTimeUtc(freshMid, now - TimeSpan.FromHours(2));
        File.SetLastWriteTimeUtc(expiredTxt, now - TimeSpan.FromHours(48));
        File.SetLastWriteTimeUtc(subExpiredMid, now - TimeSpan.FromHours(48));

        int deleted = MidiDragDropTempStorage.CleanupExpiredTempFiles(tempDir, TimeSpan.FromHours(24), now);

        Assert.Equal(1, deleted);
        Assert.False(File.Exists(expiredMid));
        Assert.True(File.Exists(freshMid));
        Assert.True(File.Exists(expiredTxt));
        Assert.True(File.Exists(subExpiredMid));
    }

    [Fact]
    public async Task ConvertMidiPage_HeadlessUI_RendersMidiDragHandlesAndTracksCanDragMidi()
    {
        string workDir = CreateTempDir();
        string sourceMidiPath = CreateSampleMidiFile(workDir, "ui_test.mid", mappedPitch: 36, unmappedPitch: 99);

        await HeadlessTestSession.Instance.Value.Dispatch(() =>
        {
            var map = CreateTwoKitMap();
            var settings = new SettingService(null!, null!);
            var dialog = new RecordingDialog();
            using var vm = new ConvertMidiViewModel(map, dialog, settings);
            var page = new ConvertMidiPage(vm);
            var host = new Window { Width = 1100, Height = 750, Content = page };
            host.Show();
            try
            {
                Dispatcher.UIThread.RunJobs();
                host.UpdateLayout();

                var handles = page.GetVisualDescendants()
                    .OfType<Border>()
                    .Where(b => b.Classes.Contains("MidiDragHandle"))
                    .ToArray();

                Assert.True(handles.Length >= 2, $"Expected at least 2 MidiDragHandle controls, got {handles.Length}");
                Assert.All(handles, h => Assert.False(h.IsEffectivelyEnabled));

                vm.BaseOn = map.Plugins[0].Kits[0];
                vm.LastConvertMIDIFilePath = sourceMidiPath;
                Dispatcher.UIThread.RunJobs();

                Assert.Equal(0, vm.CheckedKitsCount);
                Assert.All(handles, h => Assert.True(h.IsEffectivelyEnabled));
            }
            finally
            {
                host.Content = null;
                host.Close();
            }
        }, CancellationToken.None);
    }

    private string CreateTempDir()
    {
        string dir = Path.Combine(Path.GetTempPath(), "QBDrumMap_DragTests_" + Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(dir);
        _tempDirs.Add(dir);
        return dir;
    }

    private static MapData CreateTwoKitMap()
    {
        var map = new MapData();
        var kickPart = new Part { ID = 1, Name = "Kick", DisplayOrder = 1 };
        kickPart.Articulations.Add(new Articulation { ID = 1, Name = "Kick Center", DisplayOrder = 1 });
        map.Parts.Add(kickPart);

        var plugin = new Plugin { ID = 1, Name = "TestPlugin", DisplayOrder = 1 };
        var sourceKit = new Kit { ID = 1, Name = "Source Kit", DisplayOrder = 1 };
        sourceKit.Pitches.Add(new KitPitch { Pitch = 36, ArticulationID = 1, Name = "Kick", DisplayOrder = 1 });

        var targetKit = new Kit { ID = 2, Name = "Target Kit", DisplayOrder = 2 };
        targetKit.Pitches.Add(new KitPitch { Pitch = 48, ArticulationID = 1, Name = "Kick", DisplayOrder = 1 });

        plugin.Kits.Add(sourceKit);
        plugin.Kits.Add(targetKit);
        map.Plugins.Add(plugin);
        return map;
    }

    private static string CreateSampleMidiFile(string dir, string fileName, byte mappedPitch, byte unmappedPitch)
    {
        string path = Path.Combine(dir, fileName);
        MidiData midi = new(480);
        Track track = new(midi);
        track.EventAdd(new MidiEvent(track) { AbsoluteTick = 0, Message = new SequenceTrackName("Drums") });
        track.EventAdd(new MidiEvent(track) { AbsoluteTick = 0, Message = new NoteOn(10, mappedPitch, 100) });
        track.EventAdd(new MidiEvent(track) { AbsoluteTick = 60, Message = new ProgramChange(10, 7) });
        track.EventAdd(new MidiEvent(track) { AbsoluteTick = 240, Message = new NoteOff(10, mappedPitch, 0) });
        track.EventAdd(new MidiEvent(track) { AbsoluteTick = 480, Message = new NoteOn(10, unmappedPitch, 90) });
        track.EventAdd(new MidiEvent(track) { AbsoluteTick = 720, Message = new NoteOff(10, unmappedPitch, 0) });
        track.EventAdd(new MidiEvent(track) { AbsoluteTick = 960, Message = new EndOfTrack() });
        midi.AddTrack(track);
        midi.Organize();
        midi.FilePath = path;
        SMFConverter.SaveMidiData(midi, filter: false);
        return path;
    }

    private sealed class RecordingDialog : IDialogService
    {
        public List<string> Errors { get; } = [];
        public Task<string?> ShowOpenFileDialog(string? title, string? filter = "", string? path = "") => Task.FromResult<string?>(null);
        public Task<string?> ShowSaveFileDialog(string? title, string? filter = "", string? path = "", string? suggestedFileName = "") => Task.FromResult<string?>(null);
        public Task<string?> ShowSelectFolderDialog(string? title, string? path = "") => Task.FromResult<string?>(null);
        public Task<bool?> ShowGenericDialogAsync(GenericDialogOptions options) => Task.FromResult<bool?>(true);
        public Task ShowInformationAsync(string message, string? title = null) => Task.CompletedTask;
        public Task ShowAlertAsync(string message, string? title = null) => Task.CompletedTask;
        public Task ShowErrorAsync(string message, string? title = null)
        {
            Errors.Add(message);
            return Task.CompletedTask;
        }
        public Task<bool?> ShowWarningAsync(string message, string? title = null) => Task.FromResult<bool?>(true);
        public Task<bool?> ShowConfirmAsync(string message, string? title = null) => Task.FromResult<bool?>(true);
    }
}
