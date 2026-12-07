using System.Diagnostics;
using System.Globalization;
using libMidi.Messages;
using libMidi.SMF;
using libQBAvalonia.DialogServices;
using libQBAvalonia.Localization;
using QBDrumMap.Class.Enums;
using QBDrumMap.Class.MapModels;
using QBDrumMap.Services;
using QBDrumMap.Utilities;
using QBDrumMap.ViewModels;
using Xunit;

namespace UnitTest;

public sealed class SafeOutputPathTests : IDisposable
{
    private readonly LocalizationScope _localization = new();

    public SafeOutputPathTests()
    {
        LocalizationManager.Instance.RegisterResourceManager("QBDrumMap.Resources", QBDrumMap.Resources.ResourceManager);
    }

    public void Dispose()
    {
        _localization.Dispose();
    }

    #region Pure Unit Tests (No Real I/O)

    [Theory]
    [InlineData("Addictive Drums 2", "Addictive Drums 2")]
    [InlineData("BFD3", "BFD3")]
    [InlineData("Kit 1.5", "Kit 1.5")]
    [InlineData("#GM", "#GM")]
    [InlineData(@"..\Escape", "_Escape")]
    [InlineData(@"..\..\Outside", "_.._Outside")]
    [InlineData(@"Sub\..\Escape", "Sub_.._Escape")]
    [InlineData("Sub/Escape", "Sub_Escape")]
    [InlineData(@"C:\Outside\Evil", "C__Outside_Evil")]
    [InlineData(@"\\nonexistent-server\share\Evil", "__nonexistent-server_share_Evil")]
    [InlineData("Bad:Plugin*Name?", "Bad_Plugin_Name_")]
    [InlineData("CON", "_CON")]
    [InlineData("con.txt", "_con.txt")]
    [InlineData("NUL", "_NUL")]
    [InlineData("PRN", "_PRN")]
    [InlineData("AUX", "_AUX")]
    [InlineData("COM1", "_COM1")]
    [InlineData("LPT9", "_LPT9")]
    [InlineData(".", "_unnamed")]
    [InlineData("..", "_unnamed")]
    [InlineData("   ", "_unnamed")]
    [InlineData("", "_unnamed")]
    [InlineData("Kit. ", "Kit")]
    public void SanitizePathSegment_HandlesNormalAndUnsafeNames(string input, string expected)
    {
        Assert.Equal(expected, SafeOutputPath.SanitizePathSegment(input));
    }

    [Fact]
    public void SanitizePathSegment_ReplacesControlCharacters()
    {
        var result = SafeOutputPath.SanitizePathSegment("Kit\0Name\tTest\nEnd");
        Assert.Equal("Kit_Name_Test_End", result);
    }

    [Theory]
    [InlineData(@"C:\FakeBase", @"C:\FakeBase")]
    [InlineData(@"C:\FakeBase", @"C:\FakeBase\..\Escape")]
    [InlineData(@"C:\FakeBase", @"C:\FakeBase2\File.txt")]
    [InlineData(@"C:\FakeBase", @"C:\Outside\Evil.txt")]
    [InlineData(@"C:\FakeBase", @"\\nonexistent-server\share\Evil.txt")]
    [InlineData("", @"C:\FakeBase\File.txt")]
    [InlineData(@"C:\FakeBase", "")]
    public void EnsureWithinBaseDirectory_RejectsBoundaryViolationsWithoutIO(string baseDir, string candidate)
    {
        Assert.Throws<SafeOutputPathException>(() => SafeOutputPath.EnsureWithinBaseDirectory(baseDir, candidate));
    }

    [Fact]
    public void EnsureWithinBaseDirectory_AllowsStrictChildrenWithoutIO()
    {
        var resolved = SafeOutputPath.EnsureWithinBaseDirectory(@"C:\FakeBase", @"C:\FakeBase\Plugin\Kit.drm");
        Assert.Equal(@"C:\FakeBase\Plugin\Kit.drm", resolved);
    }

    [Theory]
    [InlineData(@"C:\Outside\Evil")]
    [InlineData(@"\\nonexistent-server\share\Evil")]
    [InlineData(@"..\..\Escape")]
    [InlineData("CON")]
    public void ResolveDirectoryAndFile_AbsoluteAndUncInputs_StayWithinFakeBaseWithoutIO(string hostileSegment)
    {
        const string fakeBase = @"C:\FakeIsolatedBase";
        var dir = SafeOutputPath.ResolveDirectory(fakeBase, hostileSegment, checkFileSystem: false);
        var file = SafeOutputPath.ResolveFile(fakeBase, hostileSegment, ".tsv", checkFileSystem: false);

        Assert.StartsWith(fakeBase + Path.DirectorySeparatorChar, dir, StringComparison.OrdinalIgnoreCase);
        Assert.StartsWith(fakeBase + Path.DirectorySeparatorChar, file, StringComparison.OrdinalIgnoreCase);
        Assert.Equal(fakeBase, Path.GetDirectoryName(dir));
        Assert.Equal(fakeBase, Path.GetDirectoryName(file));
    }

    [Fact]
    public void SafeOutputBatch_PreservesLogicalPluginMappingAndAvoidsCollisionsWithoutIO()
    {
        const string fakeBase = @"C:\FakeBatchBase";
        var batch = new SafeOutputBatch(fakeBase);
        batch.ReserveExactPluginNames(["Plug:1", "Plug*1", "Plug_1"]);

        // Exact name "Plug_1" keeps "Plug_1" even if "Plug:1" is resolved first
        var dirPlugColon1 = batch.ResolvePluginDirectory("Plug:1", checkFileSystem: false);
        var dirPlugColon1Again = batch.ResolvePluginDirectory("Plug:1", checkFileSystem: false);
        var dirPlugStar1 = batch.ResolvePluginDirectory("Plug*1", checkFileSystem: false);
        var dirPlugExact = batch.ResolvePluginDirectory("Plug_1", checkFileSystem: false);

        Assert.Equal(dirPlugColon1, dirPlugColon1Again);
        Assert.Equal(Path.Combine(fakeBase, "Plug_1"), dirPlugExact);
        Assert.Equal(Path.Combine(fakeBase, "Plug_1_2"), dirPlugColon1);
        Assert.Equal(Path.Combine(fakeBase, "Plug_1_3"), dirPlugStar1);

        // Same for file collisions within a directory
        batch.ReserveExactFileNames(dirPlugExact, ["Kit:A", "Kit*A", "Kit_A"], ".tsv");
        var fileColon = batch.ResolveFile(dirPlugExact, "Kit:A", ".tsv", checkFileSystem: false);
        var fileStar = batch.ResolveFile(dirPlugExact, "Kit*A", ".tsv", checkFileSystem: false);
        var fileExact = batch.ResolveFile(dirPlugExact, "Kit_A", ".tsv", checkFileSystem: false);

        Assert.Equal(Path.Combine(dirPlugExact, "Kit_A.tsv"), fileExact);
        Assert.Equal(Path.Combine(dirPlugExact, "Kit_A_2.tsv"), fileColon);
        Assert.Equal(Path.Combine(dirPlugExact, "Kit_A_3.tsv"), fileStar);
    }

    #endregion

    #region Isolated Integration Tests (Collision, Re-Export, Reparse Points, Safe Deletion)

    [Fact]
    public async Task BatchExport_CollidingPluginsAndKits_PreserveAllOutputsAndLogicalMapping()
    {
        using var root = new IsolatedDir();
        var map = new MapData();
        var part = new Part { ID = 1, Name = "Kick", DisplayOrder = 1 };
        part.Articulations.Add(new Articulation { ID = 1, Name = "Kick", DisplayOrder = 1 });
        map.Parts.Add(part);

        var p1 = new Plugin { ID = 1, Name = "Plug:1", DisplayOrder = 1 };
        p1.Kits.Add(new Kit { ID = 1, Name = "Kit:A", DisplayOrder = 1, Pitches = { new KitPitch { Pitch = 36, Name = "K1", ArticulationID = 1, DisplayOrder = 1 } } });
        p1.Kits.Add(new Kit { ID = 2, Name = "Kit*A", DisplayOrder = 2, Pitches = { new KitPitch { Pitch = 36, Name = "K2", ArticulationID = 1, DisplayOrder = 1 } } });

        var p2 = new Plugin { ID = 2, Name = "Plug*1", DisplayOrder = 2 };
        p2.Kits.Add(new Kit { ID = 3, Name = "Kit_B", DisplayOrder = 1, Pitches = { new KitPitch { Pitch = 36, Name = "K3", ArticulationID = 1, DisplayOrder = 1 } } });

        map.Plugins.Add(p1);
        map.Plugins.Add(p2);

        var settings = new SettingService(null!, null!);
        var dialog = new RecordingDialog(root.TargetDir);
        using var exporter = new ExportViewModel(map, dialog, settings);
        exporter.SelectAllCommand.Execute(null);
        await exporter.ExportTextCommand.ExecuteAsync(null);

        Assert.Empty(dialog.Errors);
        var dirs = Directory.GetDirectories(root.TargetDir).OrderBy(x => x).ToArray();
        Assert.Equal(2, dirs.Length);

        var plug1Files = Directory.GetFiles(Path.Combine(root.TargetDir, "Plug_1"), "*.tsv").OrderBy(x => x).ToArray();
        Assert.Equal(2, plug1Files.Length);
        Assert.Contains(plug1Files, f => Path.GetFileName(f) == "Kit_A.tsv");
        Assert.Contains(plug1Files, f => Path.GetFileName(f) == "Kit_A_2.tsv");

        var plug2Files = Directory.GetFiles(Path.Combine(root.TargetDir, "Plug_1_2"), "*.tsv");
        Assert.Single(plug2Files);
        Assert.Equal("Kit_B.tsv", Path.GetFileName(plug2Files[0]));
    }

    [Fact]
    public async Task NormalReExport_OverwritesExistingOutputFile()
    {
        using var root = new IsolatedDir();
        var map = CreateSimpleMap("NormalPlugin", "NormalKit", "KickV1");
        var settings = new SettingService(null!, null!);
        var dialog = new RecordingDialog(root.TargetDir);

        using (var exporter = new ExportViewModel(map, dialog, settings))
        {
            exporter.SelectAllCommand.Execute(null);
            await exporter.ExportTextCommand.ExecuteAsync(null);
        }

        var outFile = Path.Combine(root.TargetDir, "NormalPlugin", "NormalKit.tsv");
        Assert.True(File.Exists(outFile));
        Assert.Contains("KickV1", File.ReadAllText(outFile));

        // Modify pitch name and re-export to same folder
        map.Plugins[0].Kits[0].Pitches[0].Name = "KickV2";
        using (var exporter = new ExportViewModel(map, dialog, settings))
        {
            exporter.SelectAllCommand.Execute(null);
            await exporter.ExportTextCommand.ExecuteAsync(null);
        }

        Assert.Empty(dialog.Errors);
        Assert.Single(Directory.GetFiles(Path.Combine(root.TargetDir, "NormalPlugin"), "*.tsv"));
        Assert.Contains("KickV2", File.ReadAllText(outFile));
    }

    [Fact]
    public async Task Export_RefusesDirectoryJunctionInsideTargetAndShowsLocalizedError()
    {
        using var root = new IsolatedDir();
        LocalizationManager.Instance.SetCulture("ja-JP");
        QBDrumMap.Resources.Culture = new CultureInfo("ja-JP");

        var outsideTarget = Path.Combine(root.IsolationRoot, "outside_junction_dest");
        Directory.CreateDirectory(outsideTarget);

        var junctionPath = Path.Combine(root.TargetDir, "LinkedPlugin");
        CreateDirectoryJunction(junctionPath, outsideTarget);

        var map = CreateSimpleMap("LinkedPlugin", "Kit1", "Kick");
        var settings = new SettingService(null!, null!);
        var dialog = new RecordingDialog(root.TargetDir);

        using var exporter = new ExportViewModel(map, dialog, settings);
        exporter.SelectAllCommand.Execute(null);
        await exporter.ExportTextCommand.ExecuteAsync(null);

        var error = Assert.Single(dialog.Errors);
        Assert.Equal(QBDrumMap.Resources.ResourceManager.GetString("Error_InvalidOutputPath", new CultureInfo("ja-JP")), error);
        Assert.Empty(Directory.GetFiles(outsideTarget));
    }

    [Fact]
    public async Task CrossBatchExport_CollidingSanitizedNames_DoNotOverwriteEachOther()
    {
        using var root = new IsolatedDir();
        var map = new MapData();
        var part = new Part { ID = 1, Name = "Kick", DisplayOrder = 1 };
        part.Articulations.Add(new Articulation { ID = 1, Name = "Kick", DisplayOrder = 1 });
        map.Parts.Add(part);

        var plugExact = new Plugin { ID = 1, Name = "Plug_1", DisplayOrder = 1 };
        plugExact.Kits.Add(new Kit { ID = 1, Name = "Kit_A", DisplayOrder = 1, Pitches = { new KitPitch { Pitch = 36, Name = "ExactKitPitch", ArticulationID = 1, DisplayOrder = 1 } } });
        plugExact.Kits.Add(new Kit { ID = 2, Name = "Kit:A", DisplayOrder = 2, Pitches = { new KitPitch { Pitch = 36, Name = "ColonKitPitch", ArticulationID = 1, DisplayOrder = 1 } } });

        var plugColon = new Plugin { ID = 2, Name = "Plug:1", DisplayOrder = 2 };
        plugColon.Kits.Add(new Kit { ID = 3, Name = "Kit_B", DisplayOrder = 1, Pitches = { new KitPitch { Pitch = 36, Name = "ColonPluginPitch", ArticulationID = 1, DisplayOrder = 1 } } });

        map.Plugins.Add(plugExact);
        map.Plugins.Add(plugColon);

        var settings = new SettingService(null!, null!);
        var dialog = new RecordingDialog(root.TargetDir);

        // Batch 1: export only Plug_1 / Kit_A
        using (var exporter = new ExportViewModel(map, dialog, settings))
        {
            exporter.KitListView.OfType<KitListItem>().Single(k => k.PluginName == "Plug_1" && k.KitName == "Kit_A").IsChecked = true;
            await exporter.ExportTextCommand.ExecuteAsync(null);
        }

        // Batch 2: export only Plug:1 / Kit_B (must NOT merge into Plug_1/)
        using (var exporter = new ExportViewModel(map, dialog, settings))
        {
            exporter.KitListView.OfType<KitListItem>().Single(k => k.PluginName == "Plug:1" && k.KitName == "Kit_B").IsChecked = true;
            await exporter.ExportTextCommand.ExecuteAsync(null);
        }

        // Batch 3: export only Plug_1 / Kit:A (must NOT overwrite Plug_1/Kit_A.tsv)
        using (var exporter = new ExportViewModel(map, dialog, settings))
        {
            exporter.KitListView.OfType<KitListItem>().Single(k => k.PluginName == "Plug_1" && k.KitName == "Kit:A").IsChecked = true;
            await exporter.ExportTextCommand.ExecuteAsync(null);
        }

        Assert.Empty(dialog.Errors);
        Assert.Contains("ExactKitPitch", File.ReadAllText(Path.Combine(root.TargetDir, "Plug_1", "Kit_A.tsv")));
        Assert.Contains("ColonKitPitch", File.ReadAllText(Path.Combine(root.TargetDir, "Plug_1", "Kit_A_2.tsv")));
        Assert.Contains("ColonPluginPitch", File.ReadAllText(Path.Combine(root.TargetDir, "Plug_1_2", "Kit_B.tsv")));

        // Batch 4: re-export Plug_1 / Kit:A -> deterministically updates Kit_A_2.tsv without creating Kit_A_3.tsv
        plugExact.Kits[1].Pitches[0].Name = "ColonKitPitchV2";
        using (var exporter = new ExportViewModel(map, dialog, settings))
        {
            exporter.KitListView.OfType<KitListItem>().Single(k => k.PluginName == "Plug_1" && k.KitName == "Kit:A").IsChecked = true;
            await exporter.ExportTextCommand.ExecuteAsync(null);
        }

        Assert.Empty(dialog.Errors);
        Assert.Equal(2, Directory.GetFiles(Path.Combine(root.TargetDir, "Plug_1"), "*.tsv").Length);
        Assert.Contains("ColonKitPitchV2", File.ReadAllText(Path.Combine(root.TargetDir, "Plug_1", "Kit_A_2.tsv")));
    }

    [Fact]
    public async Task MidiFormat0_Reconvert_CleansManagedMidFilesAndRefusesUnmanagedMidAndUserData()
    {
        using var root = new IsolatedDir();
        LocalizationManager.Instance.SetCulture("ja-JP");
        QBDrumMap.Resources.Culture = new CultureInfo("ja-JP");

        var map = CreateSimpleMap("Plugin1", "Kit1", "Kick");
        map.Plugins[0].Kits.Add(new Kit
        {
            ID = 2,
            Name = "Kit2",
            DisplayOrder = 2,
            Pitches = { new KitPitch { Pitch = 36, Name = "Kick2", ArticulationID = 1, DisplayOrder = 1 } }
        });

        var inputMidi = CreateSampleMidi(Path.Combine(root.TargetDir, "song.mid"));
        var convertedDir = Path.Combine(root.TargetDir, "song Converted");
        var settings = new SettingService(null!, null!) { ConvertMIDIFormat = MIDIFormat.Format0 };
        var dialog = new RecordingDialog(root.TargetDir);

        // 0. Pre-existing folder with unmanaged .mid file (no manifest) must be refused
        Directory.CreateDirectory(convertedDir);
        var unmanagedExistingMid = Path.Combine(convertedDir, "UserOriginal.mid");
        File.WriteAllBytes(unmanagedExistingMid, [0x4D, 0x54, 0x68, 0x64]);

        using (var convert = new ConvertMidiViewModel(map, dialog, settings)
        {
            BaseOn = map.Plugins[0].Kits[0],
            LastConvertMIDIFilePath = inputMidi
        })
        {
            convert.SelectAllCommand.Execute(null);
            await convert.ConvertCommand.ExecuteAsync(null);
        }

        Assert.Single(dialog.Errors);
        Assert.Equal(QBDrumMap.Resources.ResourceManager.GetString("Error_InvalidOutputPath", new CultureInfo("ja-JP")), dialog.Errors[0]);
        Assert.True(File.Exists(unmanagedExistingMid));

        // Remove unmanaged file so initial Format 0 conversion succeeds (creates Kit1.mid + Kit2.mid + manifest)
        File.Delete(unmanagedExistingMid);
        dialog.Errors.Clear();

        using (var convert = new ConvertMidiViewModel(map, dialog, settings)
        {
            BaseOn = map.Plugins[0].Kits[0],
            LastConvertMIDIFilePath = inputMidi
        })
        {
            convert.SelectAllCommand.Execute(null);
            await convert.ConvertCommand.ExecuteAsync(null);
        }

        Assert.Empty(dialog.Errors);
        Assert.True(File.Exists(Path.Combine(convertedDir, "Kit1.mid")));
        Assert.True(File.Exists(Path.Combine(convertedDir, "Kit2.mid")));

        // 1. Reconvert with only Kit1 -> managed stale Kit2.mid is cleanly deleted
        using (var convert = new ConvertMidiViewModel(map, dialog, settings)
        {
            BaseOn = map.Plugins[0].Kits[0],
            LastConvertMIDIFilePath = inputMidi
        })
        {
            convert.KitListView.OfType<KitListItem>().Single(k => k.KitName == "Kit1").IsChecked = true;
            await convert.ConvertCommand.ExecuteAsync(null);
        }

        Assert.Empty(dialog.Errors);
        Assert.True(File.Exists(Path.Combine(convertedDir, "Kit1.mid")));
        Assert.False(File.Exists(Path.Combine(convertedDir, "Kit2.mid")));

        // 1b. User drops their own .mid file into convertedDir -> NOT in manifest -> must NOT be deleted
        var userDroppedMid = Path.Combine(convertedDir, "MyBackupTrack.mid");
        File.WriteAllBytes(userDroppedMid, [0x4D, 0x54, 0x68, 0x64, 0x00, 0x00]);
        dialog.Errors.Clear();

        using (var convert = new ConvertMidiViewModel(map, dialog, settings)
        {
            BaseOn = map.Plugins[0].Kits[0],
            LastConvertMIDIFilePath = inputMidi
        })
        {
            convert.KitListView.OfType<KitListItem>().Single(k => k.KitName == "Kit1").IsChecked = true;
            await convert.ConvertCommand.ExecuteAsync(null);
        }

        Assert.Single(dialog.Errors);
        Assert.Equal(QBDrumMap.Resources.ResourceManager.GetString("Error_InvalidOutputPath", new CultureInfo("ja-JP")), dialog.Errors[0]);
        Assert.True(File.Exists(userDroppedMid));
        File.Delete(userDroppedMid);

        // 2. Unrelated non-MIDI user file inside convertedDir must NOT be deleted and must trigger localized error
        var userNotes = Path.Combine(convertedDir, "my_notes.txt");
        File.WriteAllText(userNotes, "important user data");
        dialog.Errors.Clear();

        using (var convert = new ConvertMidiViewModel(map, dialog, settings)
        {
            BaseOn = map.Plugins[0].Kits[0],
            LastConvertMIDIFilePath = inputMidi
        })
        {
            convert.SelectAllCommand.Execute(null);
            await convert.ConvertCommand.ExecuteAsync(null);
        }

        var error = Assert.Single(dialog.Errors);
        Assert.Equal(QBDrumMap.Resources.ResourceManager.GetString("Error_InvalidOutputPath", new CultureInfo("ja-JP")), error);
        Assert.True(File.Exists(userNotes));
        Assert.Equal("important user data", File.ReadAllText(userNotes));

        // 3. Unrelated subdirectory inside convertedDir must NOT be deleted
        File.Delete(userNotes);
        var userSubDir = Path.Combine(convertedDir, "UserBackup");
        Directory.CreateDirectory(userSubDir);
        var subFile = Path.Combine(userSubDir, "keep.txt");
        File.WriteAllText(subFile, "keep");
        dialog.Errors.Clear();

        using (var convert = new ConvertMidiViewModel(map, dialog, settings)
        {
            BaseOn = map.Plugins[0].Kits[0],
            LastConvertMIDIFilePath = inputMidi
        })
        {
            convert.SelectAllCommand.Execute(null);
            await convert.ConvertCommand.ExecuteAsync(null);
        }

        Assert.Single(dialog.Errors);
        Assert.True(File.Exists(subFile));
    }

    [Fact]
    public async Task MidiFormat0_RefusesJunctionAsConvertedDirectory()
    {
        using var root = new IsolatedDir();
        LocalizationManager.Instance.SetCulture("en-US");
        QBDrumMap.Resources.Culture = new CultureInfo("en-US");

        var outsideTarget = Path.Combine(root.IsolationRoot, "outside_midi_dest");
        Directory.CreateDirectory(outsideTarget);
        var outsideFile = Path.Combine(outsideTarget, "victim.mid");
        File.WriteAllText(outsideFile, "do not delete");

        var inputMidi = CreateSampleMidi(Path.Combine(root.TargetDir, "linked.mid"));
        var convertedJunction = Path.Combine(root.TargetDir, "linked Converted");
        CreateDirectoryJunction(convertedJunction, outsideTarget);

        var map = CreateSimpleMap("Plugin1", "Kit1", "Kick");
        var settings = new SettingService(null!, null!) { ConvertMIDIFormat = MIDIFormat.Format0 };
        var dialog = new RecordingDialog(root.TargetDir);

        using var convert = new ConvertMidiViewModel(map, dialog, settings)
        {
            BaseOn = map.Plugins[0].Kits[0],
            LastConvertMIDIFilePath = inputMidi
        };
        convert.SelectAllCommand.Execute(null);
        await convert.ConvertCommand.ExecuteAsync(null);

        var error = Assert.Single(dialog.Errors);
        Assert.Equal(QBDrumMap.Resources.ResourceManager.GetString("Error_InvalidOutputPath", new CultureInfo("en-US")), error);
        Assert.True(File.Exists(outsideFile));
    }

    #endregion

    #region Helpers

    private static void CreateDirectoryJunction(string junctionPath, string targetPath)
    {
        var psi = new ProcessStartInfo("cmd.exe", $"/c mklink /J \"{junctionPath}\" \"{targetPath}\"")
        {
            CreateNoWindow = true,
            UseShellExecute = false,
            RedirectStandardOutput = true,
            RedirectStandardError = true
        };
        using var proc = Process.Start(psi)!;
        proc.WaitForExit();
        Assert.Equal(0, proc.ExitCode);
    }

    private static MapData CreateSimpleMap(string pluginName, string kitName, string pitchName)
    {
        var map = new MapData();
        var part = new Part { ID = 1, Name = "Kick", DisplayOrder = 1 };
        part.Articulations.Add(new Articulation { ID = 1, Name = "Kick", DisplayOrder = 1 });
        map.Parts.Add(part);

        var kit = new Kit { ID = 1, Name = kitName, DisplayOrder = 1 };
        kit.Pitches.Add(new KitPitch { Pitch = 36, Name = pitchName, ArticulationID = 1, DisplayOrder = 1 });
        var plugin = new Plugin { ID = 1, Name = pluginName, DisplayOrder = 1 };
        plugin.Kits.Add(kit);
        map.Plugins.Add(plugin);
        return map;
    }

    private static string CreateSampleMidi(string filePath)
    {
        var srcMidi = new MidiData(480);
        var track = new Track(srcMidi);
        track.EventAdd(new MidiEvent(track) { AbsoluteTick = 0, Message = new NoteOn(10, 36, 100) });
        track.EventAdd(new MidiEvent(track) { AbsoluteTick = 120, Message = new NoteOff(10, 36, 0) });
        track.EventAdd(new MidiEvent(track) { AbsoluteTick = 240, Message = new EndOfTrack() });
        srcMidi.AddTrack(track);
        srcMidi.Organize();
        srcMidi.FilePath = filePath;
        SMFConverter.SaveMidiData(srcMidi, filter: false);
        return filePath;
    }

    private sealed class IsolatedDir : IDisposable
    {
        public string IsolationRoot { get; }
        public string TargetDir { get; }

        public IsolatedDir()
        {
            IsolationRoot = Path.Combine(Path.GetTempPath(), $"qbdrummap-safepath-{Guid.NewGuid():N}");
            TargetDir = Path.Combine(IsolationRoot, "target");
            Directory.CreateDirectory(TargetDir);
        }

        public void Dispose()
        {
            try
            {
                if (Directory.Exists(IsolationRoot))
                {
                    // Remove junctions cleanly before deleting directory tree
                    foreach (var dir in Directory.GetDirectories(IsolationRoot, "*", SearchOption.AllDirectories))
                    {
                        if (SafeOutputPath.IsReparsePoint(dir))
                        {
                            Directory.Delete(dir, recursive: false);
                        }
                    }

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
        public List<string> Errors { get; } = [];
        public Task<string?> ShowOpenFileDialog(string? title, string? filter = "", string? path = "") => Task.FromResult<string?>(null);
        public Task<string?> ShowSaveFileDialog(string? title, string? filter = "", string? path = "", string? suggestedFileName = "") => Task.FromResult<string?>(null);
        public Task<string?> ShowSelectFolderDialog(string? title, string? path = "") => Task.FromResult<string?>(folder);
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

    #endregion
}
