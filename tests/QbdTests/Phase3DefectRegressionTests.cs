using System.Collections.ObjectModel;
using System.ComponentModel;
using System.Globalization;
using System.Reflection;
using System.Xml.Linq;
using Avalonia.Controls;
using Avalonia.Threading;
using Avalonia.VisualTree;
using libMidi.Messages;
using libMidi.SMF;
using libQBAvalonia.DialogServices;
using libQBAvalonia.Localization;
using libQBAvalonia.UndoRedo;
using libQBAvalonia.WindowServices;
using QBDrumMap.Class.Cubase;
using QBDrumMap.Class.Enums;
using QBDrumMap.Class.MapModels;
using QBDrumMap.Class.StudioOne;
using QBDrumMap.Contracts.Services;
using QBDrumMap.Services;
using QBDrumMap.ViewModels;
using QBDrumMap.ViewModels.Controls;
using QBDrumMap.Views;
using Xunit;

namespace UnitTest;

public sealed class Phase3DefectRegressionTests : IDisposable
{
    private readonly LocalizationScope _localization = new();

    public Phase3DefectRegressionTests()
    {
        LocalizationManager.Instance.RegisterResourceManager("QBDrumMap.Resources", QBDrumMap.Resources.ResourceManager);
        LocalizationManager.Instance.RegisterResourceManager("QBDrumMap.Name", QBDrumMap.Name.ResourceManager);
    }

    public void Dispose()
    {
        _localization.Dispose();
    }

    #region EXP-01: PitchList XML Escaping

    [Fact]
    public void Exp01_PitchListSave_EscapesXmlSpecialCharactersInTitle()
    {
        using var env = new IsolatedExportEnv();
        const string kitTitle = "Kit & \"Special\" <1> 'Test'";
        var pitchList = new PitchList
        {
            Title = kitTitle,
            Items =
            [
                new PitchName { Pitch = 36, Name = "Kick & \"Main\" <Low>" }
            ]
        };

        var filePath = Path.Combine(env.TargetDir, "test.pitchlist");
        pitchList.Save(filePath);

        var doc = XDocument.Load(filePath);
        Assert.NotNull(doc.Root);
        Assert.Equal("Music.PitchNameList", doc.Root.Name.LocalName);
        Assert.Equal(kitTitle, doc.Root.Attribute("title")?.Value);
        var item = Assert.Single(doc.Root.Elements("Music.PitchName"));
        Assert.Equal("Kick & \"Main\" <Low>", item.Attribute("name")?.Value);
    }

    [Fact]
    public async Task Exp01_ExportAndSingleKitStudioOne_ProduceValidXmlWithLogicalTitle()
    {
        using var env = new IsolatedExportEnv();
        const string kitName = "Kit & \"Special\" <1>";
        var map = CreateMapWithCustomKit("NormalPlugin", kitName);
        var kit = map.Plugins[0].Kits[0];
        var settings = new SettingService(null!, null!);
        var dialog = new RecordingDialog(env.TargetDir);

        // Batch Export
        using (var exporter = new ExportViewModel(map, dialog, settings))
        {
            exporter.SelectAllCommand.Execute(null);
            await exporter.ExportStudioOneCommand.ExecuteAsync(null);
        }

        Assert.Empty(dialog.Errors);
        var batchFiles = Directory.GetFiles(env.TargetDir, "*.pitchlist", SearchOption.AllDirectories);
        var batchFile = Assert.Single(batchFiles);
        var batchDoc = XDocument.Load(batchFile);
        Assert.Equal(kitName, batchDoc.Root?.Attribute("title")?.Value);

        // Single Kit Export
        var singleDir = Path.Combine(env.TargetDir, "single");
        Directory.CreateDirectory(singleDir);
        var singleDialog = new RecordingDialog(singleDir);
        using var panelVm = new KitPitchesPanelViewModel(
            map,
            singleDialog,
            CreateNoOp<IWindowService>(),
            new UndoManager(),
            settings,
            new StubMidiService(),
            kit,
            sameKit: false);

        await panelVm.ExportStudioOneCommand.ExecuteAsync(null);
        Assert.Empty(singleDialog.Errors);
        var singleFile = Assert.Single(Directory.GetFiles(singleDir, "*.pitchlist", SearchOption.TopDirectoryOnly));
        var singleDoc = XDocument.Load(singleFile);
        Assert.Equal(kitName, singleDoc.Root?.Attribute("title")?.Value);
    }

    #endregion

    #region EXP-02: Plugin Name Invalid Characters

    [Theory]
    [InlineData("StudioOne", ".pitchlist")]
    [InlineData("Cubase", ".drm")]
    [InlineData("Reaper", ".lua")]
    [InlineData("Text", ".tsv")]
    [InlineData("QBDrummer", ".csv")]
    [InlineData("CubaseBaseOn", ".drm")]
    public async Task Exp02_InvalidPluginName_SanitizesDirectoryAndContinuesSubsequentKits(string format, string expectedExt)
    {
        using var env = new IsolatedExportEnv();
        var map = CreateMapWithTwoPlugins("Bad:Plugin*Name?", "Kit & \"Special\" <1>", "GoodPlugin", "GoodKit");
        var settings = new SettingService(null!, null!);
        var dialog = new RecordingDialog(env.TargetDir);

        using var exporter = new ExportViewModel(map, dialog, settings)
        {
            BaseOn = map.Plugins[1].Kits[0]
        };
        exporter.SelectAllCommand.Execute(null);

        await ExecuteExportFormatAsync(exporter, format);

        Assert.Empty(dialog.Errors);
        var files = Directory.GetFiles(env.TargetDir, $"*{expectedExt}", SearchOption.AllDirectories);
        Assert.Equal(2, files.Length);

        // GoodPlugin output must also succeed (not aborted by first plugin)
        Assert.Contains(files, f => f.Contains("GoodPlugin", StringComparison.OrdinalIgnoreCase));

        // Verify logical kit name preserved inside structured formats
        var badPluginFile = Assert.Single(files, f => !f.Contains("GoodPlugin", StringComparison.OrdinalIgnoreCase));
        if (expectedExt == ".pitchlist")
        {
            var doc = XDocument.Load(badPluginFile);
            Assert.Equal("Kit & \"Special\" <1>", doc.Root?.Attribute("title")?.Value);
        }
        else if (expectedExt == ".drm")
        {
            var drm = CubaseDrumMap.Load(badPluginFile);
            Assert.Equal("Kit & \"Special\" <1>", drm.Name);
        }
        else if (expectedExt == ".lua")
        {
            var lua = File.ReadAllText(badPluginFile);
            Assert.Contains("MAP_NAME", lua);
        }

        env.AssertNoChangesOutsideTarget();
    }

    #endregion

    #region EXP-03: Kit Name / BaseOn Name Invalid Characters

    [Fact]
    public async Task Exp03_InvalidKitName_SucceedsForTextCsvSingleTsvAndMidiFormat0()
    {
        using var env = new IsolatedExportEnv();
        const string specialKit = "Kit & \"Special\" <1>";
        const string specialBase = "Base:Kit*Name?";
        var map = CreateMapWithTwoPlugins("PluginA", specialKit, "PluginB", specialBase);
        var settings = new SettingService(null!, null!) { ConvertMIDIFormat = MIDIFormat.Format0 };
        var dialog = new RecordingDialog(env.TargetDir);

        // Batch TSV & CSV
        using (var exporter = new ExportViewModel(map, dialog, settings))
        {
            exporter.SelectAllCommand.Execute(null);
            await exporter.ExportTextCommand.ExecuteAsync(null);
            await exporter.ExportQBDrummerCommand.ExecuteAsync(null);
        }

        Assert.Empty(dialog.Errors);
        Assert.Equal(2, Directory.GetFiles(env.TargetDir, "*.tsv", SearchOption.AllDirectories).Length);
        Assert.Equal(2, Directory.GetFiles(env.TargetDir, "*.csv", SearchOption.AllDirectories).Length);

        // Single-kit TSV export with invalid kit name
        var singleTsvDir = Path.Combine(env.TargetDir, "single_tsv");
        Directory.CreateDirectory(singleTsvDir);
        var singleDialog = new RecordingDialog(singleTsvDir);
        using (var panelVm = new KitPitchesPanelViewModel(
            map,
            singleDialog,
            CreateNoOp<IWindowService>(),
            new UndoManager(),
            settings,
            new StubMidiService(),
            map.Plugins[0].Kits[0],
            sameKit: false))
        {
            await panelVm.ExportTextCommand.ExecuteAsync(null);
        }

        Assert.Empty(singleDialog.Errors);
        Assert.Single(Directory.GetFiles(singleTsvDir, "*.tsv", SearchOption.TopDirectoryOnly));

        // MIDI Format 0 with invalid BaseOn and Kit names
        var midiDir = Path.Combine(env.TargetDir, "midi");
        Directory.CreateDirectory(midiDir);
        var inputMidi = CreateSampleMidi(Path.Combine(midiDir, "pattern.mid"));
        var midiDialog = new RecordingDialog(midiDir);

        using (var convert = new ConvertMidiViewModel(map, midiDialog, settings)
        {
            BaseOn = map.Plugins[1].Kits[0],
            LastConvertMIDIFilePath = inputMidi
        })
        {
            convert.SelectAllCommand.Execute(null);
            await convert.ConvertCommand.ExecuteAsync(null);
        }

        Assert.Empty(midiDialog.Errors);
        var convertedDir = Path.Combine(midiDir, "pattern Converted");
        Assert.True(Directory.Exists(convertedDir));
        var midFiles = Directory.GetFiles(convertedDir, "*.mid", SearchOption.TopDirectoryOnly);
        Assert.Equal(3, midFiles.Length);

        // Verify all generated SMF files have valid MThd/MTrk chunks and preserve logical SequenceTrackName bytes
        var rawSmfTexts = midFiles.Select(f =>
        {
            var bytes = File.ReadAllBytes(f);
            Assert.True(bytes.Length > 22);
            Assert.Equal("MThd", System.Text.Encoding.ASCII.GetString(bytes, 0, 4));
            return System.Text.Encoding.UTF8.GetString(bytes);
        }).ToArray();
        Assert.Contains(rawSmfTexts, t => t.Contains(specialKit, StringComparison.Ordinal));
        Assert.Contains(rawSmfTexts, t => t.Contains($"#{specialBase}", StringComparison.Ordinal));

        env.AssertNoChangesOutsideTarget();
    }

    #endregion

    #region EXP-04: Output Boundary Guarantee

    [Theory]
    [InlineData(@"..\EscapePlugin", @"..\EscapeKit")]
    [InlineData(@"..\..\Outside", @"..\..\OutsideKit")]
    [InlineData(@"Sub\..\Escape", @"Sub\..\EscapeKit")]
    [InlineData("Sub/Escape", "Sub/EscapeKit")]
    [InlineData("CON", "NUL")]
    [InlineData("..", ".")]
    public async Task Exp04_AllExportAndConvertPaths_StayStrictlyWithinTargetDirectory(string pluginName, string kitName)
    {
        using var env = new IsolatedExportEnv();
        var map = CreateMapWithCustomKit(pluginName, kitName);
        var kit = map.Plugins[0].Kits[0];
        var settings = new SettingService(null!, null!);
        var dialog = new RecordingDialog(env.TargetDir);

        // 1. ExportViewModel (all 7 commands)
        using (var exporter = new ExportViewModel(map, dialog, settings) { BaseOn = kit })
        {
            exporter.SelectAllCommand.Execute(null);
            await exporter.ExportStudioOneCommand.ExecuteAsync(null);
            await exporter.ExportCubaseCommand.ExecuteAsync(null);
            await exporter.ExportReaperCommand.ExecuteAsync(null);
            await exporter.ExportTextCommand.ExecuteAsync(null);
            await exporter.ExportQBDrummerCommand.ExecuteAsync(null);
            await exporter.ExportCubaseBaseOnCommand.ExecuteAsync(null);
            await exporter.ExportNoteMapperCommand.ExecuteAsync(null);
        }

        Assert.Empty(dialog.Errors);

        // 2. KitPitchesPanelViewModel (all 3 single exports)
        var singleDir = Path.Combine(env.TargetDir, "single");
        Directory.CreateDirectory(singleDir);
        var singleDialog = new RecordingDialog(singleDir);
        using (var panelVm = new KitPitchesPanelViewModel(
            map,
            singleDialog,
            CreateNoOp<IWindowService>(),
            new UndoManager(),
            settings,
            new StubMidiService(),
            kit,
            sameKit: false))
        {
            await panelVm.ExportStudioOneCommand.ExecuteAsync(null);
            await panelVm.ExportCubaseCommand.ExecuteAsync(null);
            await panelVm.ExportTextCommand.ExecuteAsync(null);
        }

        Assert.Empty(singleDialog.Errors);

        // 3. ConvertMidiViewModel (Format 0 & Format 1)
        var midiDir = Path.Combine(env.TargetDir, "midi");
        Directory.CreateDirectory(midiDir);
        var inputMidi = CreateSampleMidi(Path.Combine(midiDir, "beat.mid"));
        var midiDialog = new RecordingDialog(midiDir);
        using (var convert = new ConvertMidiViewModel(map, midiDialog, settings)
        {
            BaseOn = kit,
            LastConvertMIDIFilePath = inputMidi
        })
        {
            convert.SelectAllCommand.Execute(null);
            settings.ConvertMIDIFormat = MIDIFormat.Format0;
            await convert.ConvertCommand.ExecuteAsync(null);
            settings.ConvertMIDIFormat = MIDIFormat.Format1;
            await convert.ConvertCommand.ExecuteAsync(null);
        }

        Assert.Empty(midiDialog.Errors);

        // Verify ALL generated entries are strictly under targetDir and isolationRoot outside target is untouched
        var targetPrefix = Path.GetFullPath(env.TargetDir).TrimEnd(Path.DirectorySeparatorChar) + Path.DirectorySeparatorChar;
        var allGenerated = Directory.GetFileSystemEntries(env.TargetDir, "*", SearchOption.AllDirectories);
        Assert.NotEmpty(allGenerated);
        Assert.All(allGenerated, p => Assert.StartsWith(targetPrefix, Path.GetFullPath(p), StringComparison.OrdinalIgnoreCase));

        env.AssertNoChangesOutsideTarget();
    }

    #endregion

    #region EXP-05: Error Message Localization Consistency

    [Theory]
    [InlineData("en-US")]
    [InlineData("ja-JP")]
    public async Task Exp05_IOErrorMessages_MatchAppLanguageWithoutRawExceptionText(string language)
    {
        using var env = new IsolatedExportEnv();
        LocalizationManager.Instance.SetCulture(language);
        QBDrumMap.Resources.Culture = new CultureInfo(language);

        var map = CreateMapWithCustomKit("Plugin1", "Kit1");
        var kit = map.Plugins[0].Kits[0];
        var settings = new SettingService(null!, null!);

        // Create a file where the output directory would be created so Directory.CreateDirectory throws IOException
        var blockingFilePath = Path.Combine(env.TargetDir, "Plugin1");
        File.WriteAllText(blockingFilePath, "block");

        // 1. ExportViewModel
        var exportDialog = new RecordingDialog(env.TargetDir);
        using (var exporter = new ExportViewModel(map, exportDialog, settings))
        {
            exporter.SelectAllCommand.Execute(null);
            await exporter.ExportTextCommand.ExecuteAsync(null);
        }

        var exportError = Assert.Single(exportDialog.Errors);
        AssertLocalizedMessage(exportError, language);
        Assert.DoesNotContain(blockingFilePath, exportError, StringComparison.OrdinalIgnoreCase);

        // 2. KitPitchesPanelViewModel (open file with FileShare.None to force IOException on write)
        var lockedTsv = Path.Combine(env.TargetDir, "Kit1.tsv");
        File.WriteAllText(lockedTsv, "locked");
        var panelDialog = new RecordingDialog(env.TargetDir);
        using (var lockStream = new FileStream(lockedTsv, FileMode.Open, FileAccess.ReadWrite, FileShare.None))
        using (var panelVm = new KitPitchesPanelViewModel(
            map,
            panelDialog,
            CreateNoOp<IWindowService>(),
            new UndoManager(),
            settings,
            new StubMidiService(),
            kit,
            sameKit: false))
        {
            await panelVm.ExportTextCommand.ExecuteAsync(null);
        }

        var panelError = Assert.Single(panelDialog.Errors);
        AssertLocalizedMessage(panelError, language);
        Assert.DoesNotContain(lockedTsv, panelError, StringComparison.OrdinalIgnoreCase);

        // 3. ShellViewModel OpenFileAsync with broken QBD
        var brokenQbd = Path.Combine(env.TargetDir, "broken.qbd");
        File.WriteAllText(brokenQbd, "{ broken json");
        var shellDialog = new RecordingDialog(env.TargetDir) { OpenFileResult = brokenQbd };
        using (var shellVm = new ShellViewModel(
            new StubNavigationService(),
            shellDialog,
            CreateNoOp<IWindowService>(),
            settings,
            new MapData(),
            new UndoManager()))
        {
            await shellVm.OpenFileCommand.ExecuteAsync(null);
        }

        var shellError = Assert.Single(shellDialog.Errors);
        AssertLocalizedMessage(shellError, language);
        Assert.DoesNotContain(Environment.NewLine, shellError);
    }

    #endregion

    #region GUI-01: About License Text

    [Fact]
    public void Gui01_LicenseFile_ContainsOfficialProductLicenseWithoutDummyPlaceholder()
    {
        var projectDir = FindQBDrumMapProjectDirectory();
        var licensePath = Path.Combine(projectDir, "Resources", "license.txt");
        Assert.True(File.Exists(licensePath), $"license.txt not found at {licensePath}");

        var text = File.ReadAllText(licensePath);
        Assert.False(string.IsNullOrWhiteSpace(text));
        Assert.Contains("QBDrumMap", text);
        Assert.Contains("MIT License", text);
        Assert.DoesNotContain("QBTemplate", text);
        Assert.DoesNotContain("ダミーです", text);
    }

    [Fact]
    public async Task Gui01_AboutWindow_BindsOfficialLicenseText()
    {
        await HeadlessTestSession.Instance.Value.Dispatch(() =>
        {
            var vm = new AboutViewModel();
            var window = new About { DataContext = vm };
            window.Show();
            try
            {
                Dispatcher.UIThread.RunJobs();
                window.UpdateLayout();

                Assert.False(string.IsNullOrWhiteSpace(vm.License));
                Assert.Contains("QBDrumMap", vm.License);
                Assert.Contains("MIT License", vm.License);
                Assert.DoesNotContain("QBTemplate", vm.License);
                Assert.DoesNotContain("ダミーです", vm.License);

                var boundTextBlocks = window.GetVisualDescendants()
                    .OfType<TextBlock>()
                    .Where(tb => tb.Text == vm.License)
                    .ToArray();
                Assert.Single(boundTextBlocks);
            }
            finally
            {
                window.DataContext = null;
                window.Close();
            }
        }, CancellationToken.None);
    }

    #endregion

    #region Helpers

    private static void AssertLocalizedMessage(string message, string language)
    {
        Assert.False(string.IsNullOrWhiteSpace(message));
        if (language == "ja-JP")
        {
            // Must contain Japanese characters and must not leak raw .NET/OS English exception prose
            Assert.True(message.Any(c => c >= 0x3040 && c <= 0x9FFF), $"Expected Japanese localized error, got: '{message}'");
            Assert.DoesNotContain("Cannot create", message, StringComparison.OrdinalIgnoreCase);
            Assert.DoesNotContain("being used by another process", message, StringComparison.OrdinalIgnoreCase);
            Assert.DoesNotContain("invalid start of a value", message, StringComparison.OrdinalIgnoreCase);
        }
        else
        {
            // Must not contain Japanese OS locale strings
            Assert.False(message.Any(c => c >= 0x3040 && c <= 0x9FFF), $"Expected English localized error, got: '{message}'");
        }
    }

    private static async Task ExecuteExportFormatAsync(ExportViewModel exporter, string format)
    {
        switch (format)
        {
            case "StudioOne":
                await exporter.ExportStudioOneCommand.ExecuteAsync(null);
                break;
            case "Cubase":
                await exporter.ExportCubaseCommand.ExecuteAsync(null);
                break;
            case "Reaper":
                await exporter.ExportReaperCommand.ExecuteAsync(null);
                break;
            case "Text":
                await exporter.ExportTextCommand.ExecuteAsync(null);
                break;
            case "QBDrummer":
                await exporter.ExportQBDrummerCommand.ExecuteAsync(null);
                break;
            case "CubaseBaseOn":
                await exporter.ExportCubaseBaseOnCommand.ExecuteAsync(null);
                break;
            default:
                throw new ArgumentOutOfRangeException(nameof(format));
        }
    }

    private static MapData CreateMapWithCustomKit(string pluginName, string kitName)
    {
        var map = new MapData();
        var part = new Part { ID = 1, Name = "Kick", DisplayOrder = 1 };
        part.Articulations.Add(new Articulation { ID = 1, Name = "Kick", DisplayOrder = 1 });
        map.Parts.Add(part);

        var kit = new Kit { ID = 1, Name = kitName, DisplayOrder = 1 };
        kit.Pitches.Add(new KitPitch { Pitch = 36, Name = "Kick & \"Main\"", ArticulationID = 1, DisplayOrder = 1 });
        var plugin = new Plugin { ID = 1, Name = pluginName, DisplayOrder = 1 };
        plugin.Kits.Add(kit);
        map.Plugins.Add(plugin);
        return map;
    }

    private static MapData CreateMapWithTwoPlugins(string plugin1Name, string kit1Name, string plugin2Name, string kit2Name)
    {
        var map = new MapData();
        var part = new Part { ID = 1, Name = "Kick", DisplayOrder = 1 };
        part.Articulations.Add(new Articulation { ID = 1, Name = "Kick", DisplayOrder = 1 });
        map.Parts.Add(part);

        var kit1 = new Kit { ID = 1, Name = kit1Name, DisplayOrder = 1 };
        kit1.Pitches.Add(new KitPitch { Pitch = 36, Name = "Kick1", ArticulationID = 1, DisplayOrder = 1 });
        var plugin1 = new Plugin { ID = 1, Name = plugin1Name, DisplayOrder = 1 };
        plugin1.Kits.Add(kit1);

        var kit2 = new Kit { ID = 2, Name = kit2Name, DisplayOrder = 1 };
        kit2.Pitches.Add(new KitPitch { Pitch = 36, Name = "Kick2", ArticulationID = 1, DisplayOrder = 1 });
        var plugin2 = new Plugin { ID = 2, Name = plugin2Name, DisplayOrder = 2 };
        plugin2.Kits.Add(kit2);

        map.Plugins.Add(plugin1);
        map.Plugins.Add(plugin2);
        return map;
    }

    private static string CreateSampleMidi(string filePath)
    {
        var srcMidi = new MidiData(480);
        var track = new Track(srcMidi);
        track.EventAdd(new MidiEvent(track) { AbsoluteTick = 0, Message = new NoteOn(10, 36, 100) });
        track.EventAdd(new MidiEvent(track) { AbsoluteTick = 120, Message = new NoteOff(10, 36, 0) });
        // Also include an unmapped note (pitch 82) so Format 0 writes #{baseArticMap.Name}.mid
        track.EventAdd(new MidiEvent(track) { AbsoluteTick = 120, Message = new NoteOn(10, 82, 90) });
        track.EventAdd(new MidiEvent(track) { AbsoluteTick = 240, Message = new NoteOff(10, 82, 0) });
        track.EventAdd(new MidiEvent(track) { AbsoluteTick = 360, Message = new EndOfTrack() });
        srcMidi.AddTrack(track);
        srcMidi.Organize();
        srcMidi.FilePath = filePath;
        SMFConverter.SaveMidiData(srcMidi, filter: false);
        return filePath;
    }

    private static string FindQBDrumMapProjectDirectory()
    {
        var dir = new DirectoryInfo(AppContext.BaseDirectory);
        while (dir != null)
        {
            var candidate = Path.Combine(dir.FullName, "QBDrumMap", "QBDrumMap.csproj");
            if (File.Exists(candidate))
            {
                return Path.Combine(dir.FullName, "QBDrumMap");
            }

            dir = dir.Parent;
        }

        throw new DirectoryNotFoundException("QBDrumMap project directory not found.");
    }

    private sealed class IsolatedExportEnv : IDisposable
    {
        public string IsolationRoot { get; }
        public string TargetDir { get; }
        public string SiblingDir { get; }
        private readonly Dictionary<string, (bool IsDir, string? Content, DateTime LastWriteUtc)> _outsideSnapshot;

        public IsolatedExportEnv()
        {
            IsolationRoot = Path.Combine(Path.GetTempPath(), $"qbdrummap-phase3-iso-{Guid.NewGuid():N}");
            // Nest target 3 levels deep inside IsolationRoot so even pre-fix "..\.." cannot leave IsolationRoot.
            TargetDir = Path.Combine(IsolationRoot, "level1", "level2", "target");
            SiblingDir = Path.Combine(IsolationRoot, "level1", "level2", "sibling");

            Directory.CreateDirectory(TargetDir);
            Directory.CreateDirectory(SiblingDir);

            // Place sentinel files in parent and sibling directories to verify no unintended create/modify/delete
            File.WriteAllText(Path.Combine(IsolationRoot, "parent_sentinel.txt"), "parent-keep");
            File.WriteAllText(Path.Combine(SiblingDir, "sibling_sentinel.txt"), "sibling-keep");

            _outsideSnapshot = CaptureOutsideSnapshot();
        }

        public void AssertNoChangesOutsideTarget()
        {
            var after = CaptureOutsideSnapshot();
            Assert.Equal(_outsideSnapshot.Count, after.Count);
            foreach (var (path, beforeState) in _outsideSnapshot)
            {
                Assert.True(after.TryGetValue(path, out var afterState), $"Outside entry disappeared: {path}");
                Assert.Equal(beforeState.IsDir, afterState.IsDir);
                Assert.Equal(beforeState.Content, afterState.Content);
                Assert.Equal(beforeState.LastWriteUtc, afterState.LastWriteUtc);
            }
        }

        private Dictionary<string, (bool IsDir, string? Content, DateTime LastWriteUtc)> CaptureOutsideSnapshot()
        {
            var targetFull = Path.GetFullPath(TargetDir);
            var targetPrefix = targetFull.TrimEnd(Path.DirectorySeparatorChar) + Path.DirectorySeparatorChar;
            var result = new Dictionary<string, (bool, string?, DateTime)>(StringComparer.OrdinalIgnoreCase);

            foreach (var entry in Directory.GetFileSystemEntries(IsolationRoot, "*", SearchOption.AllDirectories))
            {
                var full = Path.GetFullPath(entry);
                if (string.Equals(full, targetFull, StringComparison.OrdinalIgnoreCase)
                    || full.StartsWith(targetPrefix, StringComparison.OrdinalIgnoreCase))
                {
                    continue;
                }

                bool isDir = Directory.Exists(full);
                string? content = isDir ? null : File.ReadAllText(full);
                DateTime mtime = isDir ? Directory.GetLastWriteTimeUtc(full) : File.GetLastWriteTimeUtc(full);
                result[full] = (isDir, content, mtime);
            }

            return result;
        }

        public void Dispose()
        {
            try
            {
                if (Directory.Exists(IsolationRoot))
                {
                    Directory.Delete(IsolationRoot, recursive: true);
                }
            }
            catch
            {
            }
        }
    }

    private sealed class RecordingDialog(string folder) : IDialogService
    {
        public string? OpenFileResult { get; set; }
        public List<string> Errors { get; } = [];
        public List<string> Informations { get; } = [];

        public Task<string?> ShowOpenFileDialog(string? title, string? filter = "", string? path = "")
            => Task.FromResult(OpenFileResult);

        public Task<string?> ShowSaveFileDialog(string? title, string? filter = "", string? path = "", string? suggestedFileName = "")
            => Task.FromResult<string?>(null);

        public Task<string?> ShowSelectFolderDialog(string? title, string? path = "")
            => Task.FromResult<string?>(folder);

        public Task<bool?> ShowGenericDialogAsync(GenericDialogOptions options) => Task.FromResult<bool?>(true);

        public Task ShowInformationAsync(string message, string? title = null)
        {
            Informations.Add(message);
            return Task.CompletedTask;
        }

        public Task ShowAlertAsync(string message, string? title = null) => Task.CompletedTask;

        public Task ShowErrorAsync(string message, string? title = null)
        {
            Errors.Add(message);
            return Task.CompletedTask;
        }

        public Task<bool?> ShowWarningAsync(string message, string? title = null) => Task.FromResult<bool?>(true);
        public Task<bool?> ShowConfirmAsync(string message, string? title = null) => Task.FromResult<bool?>(true);
    }

    private static T CreateNoOp<T>() where T : class => DispatchProxy.Create<T, NoOpProxy>();

    private class NoOpProxy : DispatchProxy
    {
        protected override object? Invoke(MethodInfo? targetMethod, object?[]? args)
        {
            var type = targetMethod!.ReturnType;
            if (type == typeof(Task))
            {
                return Task.CompletedTask;
            }

            return type != typeof(void) && type.IsValueType ? Activator.CreateInstance(type) : null;
        }
    }

    private sealed class StubNavigationService : INavigationService
    {
        public event EventHandler<string>? Navigated
        {
            add { }
            remove { }
        }

        public bool NavigateTo(string pageKey, object? parameter = null) => true;
        public void Initialize(Panel enabledHost, ContentControl disabledHost) { }
        public void UnsubscribeNavigation() { }
    }

    private sealed class StubMidiService : IMidiService
    {
        public event PropertyChangedEventHandler? PropertyChanged
        {
            add { }
            remove { }
        }

        public ObservableCollection<string> MidiInDevices { get; } = [];
        public ObservableCollection<string> MidiOutDevices { get; } = [];
        public string MidiInDevice { get; set; } = string.Empty;
        public string MidiOutDevice { get; set; } = string.Empty;
        public string MidiInDevState => string.Empty;
        public string MidiOutDevState => string.Empty;
        public bool MidiThruEnabled { get; set; }
        public bool FixedPitchEnabled { get; set; }
        public int MidiInFixedPitch { get; set; }
        public int MidiOutChannel { get; set; }
        public int SoundCheckVelocity { get; set; }
        public void SetSoundCheckPitch(int pitch) { }
        public void SendNoteOn(int pitch, bool isFromMidiDevice = false) { }
        public void SendNoteOff(int pitch, bool isFromMidiDevice = false) { }
        public void SendProgramChange(Plugin plugin, Kit kit) { }
        public void Dispose() { }
    }

    #endregion
}
