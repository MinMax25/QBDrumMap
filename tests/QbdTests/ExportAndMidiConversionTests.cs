using System.Buffers.Binary;
using System.Globalization;
using System.Text;
using System.Text.RegularExpressions;
using System.Xml.Linq;
using Avalonia.Controls;
using Avalonia.Threading;
using Avalonia.VisualTree;
using libMidi.Messages;
using libMidi.SMF;
using libQBAvalonia.DialogServices;
using libQBAvalonia.Localization;
using QBDrumMap.Class.Cubase;
using QBDrumMap.Class.Enums;
using QBDrumMap.Class.MapModels;
using QBDrumMap.Class.StudioOne;
using QBDrumMap.Services;
using QBDrumMap.ViewModels;
using QBDrumMap.Views;
using Xunit;
using DrumSeparator = QBDrumMap.Class.MapModels.Separator;

namespace UnitTest;

public sealed class ExportAndMidiConversionTests : IDisposable
{
    private readonly LocalizationScope _localization = new();

    public ExportAndMidiConversionTests()
    {
        Encoding.RegisterProvider(CodePagesEncodingProvider.Instance);
        LocalizationManager.Instance.RegisterResourceManager("QBDrumMap.Resources", QBDrumMap.Resources.ResourceManager);
        LocalizationManager.Instance.RegisterResourceManager("QBDrumMap.Name", QBDrumMap.Name.ResourceManager);
    }

    public void Dispose()
    {
        _localization.Dispose();
    }

    #region RT-06: Export UI, 7 Formats Content, Base On, 4 Option Patterns, Default Paths

    [Fact]
    public async Task Rt06_1_3_4_ExportPage_InitialStateOptionDefaultsAndBaseOnButtons()
    {
        await HeadlessTestSession.Instance.Value.Dispatch(() =>
        {
            var map = CreateExportTestMap();
            var settings = new SettingService(null!, null!);
            var dialog = new RecordingDialog();
            using var vm = new ExportViewModel(map, dialog, settings);
            var page = new ExportPage(vm);
            var host = new Window { Width = 1100, Height = 750, Content = page };
            host.Show();
            try
            {
                Dispatcher.UIThread.RunJobs();
                host.UpdateLayout();

                // RT-06.3: Option defaults are both ON
                Assert.True(settings.UseArticulationPitchName);
                Assert.True(settings.UseArticulation);

                var optionCheckBoxes = page.GetVisualDescendants()
                    .OfType<CheckBox>()
                    .Where(cb => cb.Content is string)
                    .ToArray();
                Assert.Equal(2, optionCheckBoxes.Length);
                Assert.All(optionCheckBoxes, cb => Assert.True(cb.IsChecked));

                // Toggle real UI CheckBox -> updates SettingService
                optionCheckBoxes[0].IsChecked = false;
                Dispatcher.UIThread.RunJobs();
                Assert.False(settings.UseArticulationPitchName);

                // RT-06.1: Checked=0 -> all 7 export Action buttons effectively disabled via Command.CanExecute
                var actionButtons = page.GetVisualDescendants()
                    .OfType<Button>()
                    .Where(b => b.Classes.Contains("Action"))
                    .ToArray();
                Assert.Equal(7, actionButtons.Length);
                Assert.All(actionButtons, b => Assert.False(b.IsEffectivelyEnabled));

                // RT-06.4: Check 1 kit with BaseOn == null -> 5 normal buttons enabled, 2 Base On buttons still disabled
                vm.KitListView.OfType<KitListItem>().First().IsChecked = true;
                Dispatcher.UIThread.RunJobs();

                var baseOnButtons = actionButtons.Where(b =>
                    ReferenceEquals(b.Command, vm.ExportCubaseBaseOnCommand)
                    || ReferenceEquals(b.Command, vm.ExportNoteMapperCommand)).ToArray();
                var normalButtons = actionButtons.Except(baseOnButtons).ToArray();

                Assert.Equal(5, normalButtons.Length);
                Assert.Equal(2, baseOnButtons.Length);
                Assert.All(normalButtons, b => Assert.True(b.IsEffectivelyEnabled));
                Assert.All(baseOnButtons, b => Assert.False(b.IsEffectivelyEnabled));

                // Select BaseOn -> all 7 buttons enabled
                vm.BaseOn = map.Plugins[0].Kits[0];
                Dispatcher.UIThread.RunJobs();
                Assert.All(baseOnButtons, b => Assert.True(b.IsEffectivelyEnabled));
            }
            finally
            {
                host.Content = null;
                host.Close();
            }
        }, CancellationToken.None);
    }

    [Fact]
    public async Task Rt06_2_ExportPage_CollapsedIndividualGroup_ExportsAllCheckedKitsWithValidContent()
    {
        var tempDir = CreateTempDir();
        try
        {
            await HeadlessTestSession.Instance.Value.Dispatch(async () =>
            {
                var map = CreateExportTestMap();
                var settings = new SettingService(null!, null!);
                var dialog = new RecordingDialog { SelectedFolder = tempDir };
                using var vm = new ExportViewModel(map, dialog, settings);
                var page = new ExportPage(vm);
                var host = new Window { Width = 1100, Height = 750, Content = page };
                host.Show();
                try
                {
                    Dispatcher.UIThread.RunJobs();
                    host.UpdateLayout();

                    var items = vm.KitListView.OfType<KitListItem>().ToArray();
                    foreach (var item in items)
                    {
                        item.IsChecked = true;
                    }

                    // Collapse all groups (including BFD3) and verify checked count & export content
                    vm.ShrinkAllCommand.Execute(null);
                    Dispatcher.UIThread.RunJobs();
                    host.UpdateLayout();

                    Assert.Equal(3, vm.CheckedKitsCount);

                    await vm.ExportStudioOneCommand.ExecuteAsync(null);
                    Assert.Empty(dialog.Errors);

                    var files = Directory.GetFiles(tempDir, "*.pitchlist", SearchOption.AllDirectories);
                    Assert.Equal(3, files.Length);
                    Assert.Contains(files, f => f.Contains("BFD3", StringComparison.OrdinalIgnoreCase));
                    foreach (var file in files)
                    {
                        var doc = XDocument.Load(file);
                        Assert.Equal("Music.PitchNameList", doc.Root?.Name.LocalName);
                        Assert.NotEmpty(doc.Root!.Elements("Music.PitchName"));
                    }
                }
                finally
                {
                    host.Content = null;
                    host.Close();
                }
            }, CancellationToken.None);
        }
        finally
        {
            DeleteTempDir(tempDir);
        }
    }

    [Fact]
    public async Task Rt06_5_And_8_ExportAllFiveNormalFormats_ValidatesStructuredContentAndRemembersPaths()
    {
        var tempDir = CreateTempDir();
        try
        {
            var map = CreateExportTestMap();
            var settings = new SettingService(null!, null!)
            {
                UseArticulationPitchName = false,
                UseArticulation = true
            };

            var dirS1 = Directory.CreateDirectory(Path.Combine(tempDir, "s1")).FullName;
            var dirCubase = Directory.CreateDirectory(Path.Combine(tempDir, "cubase")).FullName;
            var dirReaper = Directory.CreateDirectory(Path.Combine(tempDir, "reaper")).FullName;
            var dirTsv = Directory.CreateDirectory(Path.Combine(tempDir, "tsv")).FullName;
            var dirCsv = Directory.CreateDirectory(Path.Combine(tempDir, "csv")).FullName;

            var dialog = new RecordingDialog();
            using var vm = new ExportViewModel(map, dialog, settings);
            vm.SelectAllCommand.Execute(null);

            dialog.SelectedFolder = dirS1;
            await vm.ExportStudioOneCommand.ExecuteAsync(null);
            Assert.Equal(dirS1, settings.ExportStudioOneDefaultPath);

            dialog.SelectedFolder = dirCubase;
            await vm.ExportCubaseCommand.ExecuteAsync(null);
            Assert.Equal(dirCubase, settings.ExportCubaseDefaultPath);

            dialog.SelectedFolder = dirReaper;
            await vm.ExportReaperCommand.ExecuteAsync(null);
            Assert.Equal(dirReaper, settings.ExportReaperDefaultPath);

            dialog.SelectedFolder = dirTsv;
            await vm.ExportTextCommand.ExecuteAsync(null);
            Assert.Equal(dirTsv, settings.ExportTextDefaultPath);

            dialog.SelectedFolder = dirCsv;
            await vm.ExportQBDrummerCommand.ExecuteAsync(null);
            Assert.Equal(dirCsv, settings.ExportQBDrummerDefaultPath);

            Assert.Empty(dialog.Errors);

            // 1. Studio One .pitchlist
            var s1File = Path.Combine(dirS1, "BFD3", "BFD3 Kit.pitchlist");
            var s1Doc = XDocument.Load(s1File);
            Assert.Equal("BFD3 Kit", s1Doc.Root?.Attribute("title")?.Value);
            var s1Kick = s1Doc.Root!.Elements("Music.PitchName").Single(e => e.Attribute("pitch")?.Value == "48");
            Assert.Equal("BFD Kick", s1Kick.Attribute("name")?.Value);
            Assert.Equal("FFFF0000", s1Kick.Attribute("color")?.Value);
            Assert.Equal("64", s1Kick.Attribute("scorePitch")?.Value);

            // 2. Cubase .drm
            var drmFile = Path.Combine(dirCubase, "BFD3", "BFD3 Kit.drm");
            var drmDoc = XDocument.Load(drmFile);
            Assert.Equal("DrumMap", drmDoc.Root?.Name.LocalName);
            var mapItems = drmDoc.Root!.Elements("list").Single(e => e.Attribute("name")?.Value == "Map").Elements("item").ToArray();
            var orderVals = drmDoc.Root.Elements("list").Single(e => e.Attribute("name")?.Value == "Order").Elements("item")
                .Select(i => int.Parse(i.Attribute("value")!.Value)).ToArray();
            Assert.Equal(128, mapItems.Length);
            Assert.Equal(128, orderVals.Length);
            Assert.Equal(Enumerable.Range(0, 128), orderVals.OrderBy(x => x));

            // 3. REAPER .lua
            var luaFile = Path.Combine(dirReaper, "BFD3", "BFD3 Kit.lua");
            var luaText = File.ReadAllText(luaFile);
            Assert.Contains("local MAP_NAME = \"BFD3 Kit\"", luaText);
            Assert.Contains("UpdateTrackChunkNoteOrder", luaText);
            Assert.Contains("Main()", luaText);
            var notePitches = Regex.Matches(luaText, @"\{\s*pitch\s*=\s*(\d+)\s*,\s*name\s*=")
                .Select(m => int.Parse(m.Groups[1].Value)).ToArray();
            Assert.NotEmpty(notePitches);
            var orderMatch = Regex.Match(luaText, @"local CUSTOM_ORDER = \{([^}]*)\}");
            Assert.True(orderMatch.Success);
            var customOrder = orderMatch.Groups[1].Value.Split(',', StringSplitOptions.RemoveEmptyEntries)
                .Select(s => int.Parse(s.Trim())).ToArray();
            Assert.Equal(notePitches.Reverse().ToArray(), customOrder);

            // 4. Text .tsv
            var tsvFile = Path.Combine(dirTsv, "BFD3", "BFD3 Kit.tsv");
            var tsvLines = File.ReadAllLines(tsvFile);
            Assert.Equal("Pitch\tNote\tName\tArticulation\tSeparator", tsvLines[0]);
            Assert.Equal(129, tsvLines.Length);
            Assert.Contains(tsvLines, l => l.StartsWith("48\t") && l.EndsWith("\tBFD Kick\tKick Main\t"));

            // 5. QB Drummer .csv
            var csvFile = Path.Combine(dirCsv, "BFD3", "BFD3 Kit.csv");
            var csvLines = File.ReadAllLines(csvFile);
            Assert.Equal("ID,Sub,Name,Pitchs", csvLines[0]);
            Assert.True(csvLines.Length >= 3);
            Assert.Contains(csvLines, l => l.Contains(",0,Kick Main,48"));
            // Complement articulation appears with Sub = 1 pointing to snare pitch 50
            Assert.Contains(csvLines, l => l.Contains(",1,Snare Rim,50"));
        }
        finally
        {
            DeleteTempDir(tempDir);
        }
    }

    [Fact]
    public async Task Rt06_6_ExportBaseOnTwoFormats_RemapsPitchesAndWritesForwardReverseTemplates()
    {
        var tempDir = CreateTempDir();
        try
        {
            var map = CreateExportTestMap();
            var gmKit = map.Plugins.Single(p => p.Name == "GM").Kits.Single();
            var settings = new SettingService(null!, null!);
            var dialog = new RecordingDialog();

            var dirDrm = Directory.CreateDirectory(Path.Combine(tempDir, "baseon_drm")).FullName;
            var dirNm = Directory.CreateDirectory(Path.Combine(tempDir, "notemapper")).FullName;

            using var vm = new ExportViewModel(map, dialog, settings) { BaseOn = gmKit };
            vm.KitListView.OfType<KitListItem>().Single(k => k.KitName == "BFD3 Kit").IsChecked = true;

            dialog.SelectedFolder = dirDrm;
            await vm.ExportCubaseBaseOnCommand.ExecuteAsync(null);
            Assert.Equal(dirDrm, settings.ExportCubaseBaseOnDefaultPath);

            dialog.SelectedFolder = dirNm;
            await vm.ExportNoteMapperCommand.ExecuteAsync(null);
            Assert.Equal(dirNm, settings.ExportNoteMapperDefaultPath);

            Assert.Empty(dialog.Errors);

            // Base On Cubase .drm: GM pitch 36 (Kick) -> BFD3 pitch 48, GM pitch 38 (Snare) -> 50, GM pitch 40 (Snare Rim complement) -> 50
            var drmPath = Path.Combine(dirDrm, "BFD3", "BFD3 Kit.drm");
            var drm = CubaseDrumMap.Load(drmPath);
            Assert.Equal(48, drm.Map.Items.Single(i => i.INote == 36).ONote);
            Assert.Equal(50, drm.Map.Items.Single(i => i.INote == 38).ONote);
            Assert.Equal(50, drm.Map.Items.Single(i => i.INote == 40).ONote);

            // NoteMapper Templates.txt: Forward and Reverse sections with exact pairs
            var txtPath = Path.Combine(dirNm, "Templates.txt");
            var lines = File.ReadAllLines(txtPath);
            int fwdIdx = Array.IndexOf(lines, ">Forward Conversion");
            int revIdx = Array.IndexOf(lines, ">Reverse Conversion");
            Assert.True(fwdIdx >= 0 && revIdx > fwdIdx);

            var fwdLine = lines.Skip(fwdIdx + 1).Take(revIdx - fwdIdx - 1).Single(l => l.StartsWith("GM Kit To BFD3 Kit;0,127;"));
            Assert.Contains("36>48", fwdLine);
            Assert.Contains("38>50", fwdLine);
            Assert.Contains("40>50", fwdLine);

            var revLine = lines.Skip(revIdx + 1).Single(l => l.StartsWith("BFD3 Kit To GM Kit;0,127;"));
            Assert.Contains("48>36", revLine);
            Assert.Contains("50>38", revLine);
        }
        finally
        {
            DeleteTempDir(tempDir);
        }
    }

    [Fact]
    public async Task Rt06_7_ExportFourOptionPatterns_ProduceExpectedNameScoreAndOrderDifferences()
    {
        var tempDir = CreateTempDir();
        try
        {
            var map = CreateExportTestMap();
            var settings = new SettingService(null!, null!);
            var dialog = new RecordingDialog();

            async Task<(string PitchlistPath, string DrmPath)> ExportPatternAsync(string tag, bool useArticName, bool useArtic)
            {
                var dir = Directory.CreateDirectory(Path.Combine(tempDir, tag)).FullName;
                settings.UseArticulationPitchName = useArticName;
                settings.UseArticulation = useArtic;
                dialog.SelectedFolder = dir;

                using var vm = new ExportViewModel(map, dialog, settings);
                vm.KitListView.OfType<KitListItem>().Single(k => k.KitName == "BFD3 Kit").IsChecked = true;
                await vm.ExportStudioOneCommand.ExecuteAsync(null);
                await vm.ExportCubaseCommand.ExecuteAsync(null);
                Assert.Empty(dialog.Errors);

                return (
                    Path.Combine(dir, "BFD3", "BFD3 Kit.pitchlist"),
                    Path.Combine(dir, "BFD3", "BFD3 Kit.drm"));
            }

            var patA = await ExportPatternAsync("A_TT", useArticName: true, useArtic: true);
            var patB = await ExportPatternAsync("B_TF", useArticName: true, useArtic: false);
            var patC = await ExportPatternAsync("C_FT", useArticName: false, useArtic: true);
            var patD = await ExportPatternAsync("D_FF", useArticName: false, useArtic: false);

            var plA = XDocument.Load(patA.PitchlistPath).Root!.Elements("Music.PitchName").ToArray();
            var plB = XDocument.Load(patB.PitchlistPath).Root!.Elements("Music.PitchName").ToArray();
            var plC = XDocument.Load(patC.PitchlistPath).Root!.Elements("Music.PitchName").ToArray();
            var plD = XDocument.Load(patD.PitchlistPath).Root!.Elements("Music.PitchName").ToArray();

            // Pattern A (T, T): uses Articulation name ("Kick Main") AND has score/color attributes
            Assert.Equal("Kick Main", plA.Single(e => e.Attribute("pitch")?.Value == "48").Attribute("name")?.Value);
            Assert.NotNull(plA.Single(e => e.Attribute("pitch")?.Value == "48").Attribute("color"));

            // Pattern B (T, F): uses Articulation name ("Kick Main") WITHOUT score/color attributes
            Assert.Equal("Kick Main", plB.Single(e => e.Attribute("pitch")?.Value == "48").Attribute("name")?.Value);
            Assert.Null(plB.Single(e => e.Attribute("pitch")?.Value == "48").Attribute("color"));

            // Pattern C (F, T): uses KitPitch name ("BFD Kick") WITH score/color attributes
            Assert.Equal("BFD Kick", plC.Single(e => e.Attribute("pitch")?.Value == "48").Attribute("name")?.Value);
            Assert.NotNull(plC.Single(e => e.Attribute("pitch")?.Value == "48").Attribute("color"));

            // Pattern D (F, F): uses KitPitch name ("BFD Kick") WITHOUT score/color attributes
            Assert.Equal("BFD Kick", plD.Single(e => e.Attribute("pitch")?.Value == "48").Attribute("name")?.Value);
            Assert.Null(plD.Single(e => e.Attribute("pitch")?.Value == "48").Attribute("color"));

            // Order difference: DrumMapOrder puts Snare (DrumMapOrder=1) before Kick (DrumMapOrder=2) when UseArticulation=true,
            // whereas KitPitch DisplayOrder puts Kick (DisplayOrder=1) before Snare (DisplayOrder=2) when UseArticulation=false.
            var orderA = plA.Select(e => e.Attribute("pitch")!.Value).ToArray();
            var orderD = plD.Select(e => e.Attribute("pitch")!.Value).ToArray();
            Assert.True(Array.IndexOf(orderA, "50") < Array.IndexOf(orderA, "48"));
            Assert.True(Array.IndexOf(orderD, "48") < Array.IndexOf(orderD, "50"));
        }
        finally
        {
            DeleteTempDir(tempDir);
        }
    }

    #endregion

    #region RT-07: SMF Format 0 / Format 1 Conversion & Independent Binary Verification

    [Fact]
    public async Task Rt07_5_ConvertMidi_Format1_VerifiesSystemTrackTempoRemapComplementAndUnassignedIndependently()
    {
        var tempDir = CreateTempDir();
        try
        {
            var map = CreateExportTestMap();
            var gmKit = map.Plugins.Single(p => p.Name == "GM").Kits.Single();
            var inputPath = CreateRichInputMidi(Path.Combine(tempDir, "TestDrumPattern_GM.mid"));

            var settings = new SettingService(null!, null!) { ConvertMIDIFormat = MIDIFormat.Format1 };
            var dialog = new RecordingDialog();

            using var vm = new ConvertMidiViewModel(map, dialog, settings)
            {
                BaseOn = gmKit,
                LastConvertMIDIFilePath = inputPath
            };
            vm.KitListView.OfType<KitListItem>().Single(k => k.KitName == "BFD3 Kit").IsChecked = true;
            vm.KitListView.OfType<KitListItem>().Single(k => k.KitName == "AD2 Kit").IsChecked = true;

            await vm.ConvertCommand.ExecuteAsync(null);
            Assert.Empty(dialog.Errors);

            var outFile = Path.Combine(tempDir, "TestDrumPattern_GM Converted.mid");
            Assert.True(File.Exists(outFile));

            // 1. Independent pure-C# SMF binary parser verification (no libMidi dependency)
            var smf = IndependentSmfParser.Parse(outFile);
            Assert.Equal(1, smf.Format);
            Assert.Equal(480, smf.Division);
            Assert.Equal(4, smf.Tracks.Count); // System + #GM Kit + BFD3 Kit + AD2 Kit

            var sysTrack = smf.Tracks[0];
            Assert.Equal("TestSysTrack Converted", sysTrack.TrackName);
            Assert.Equal(500000, sysTrack.TempoMicrosecondsPerBeat);

            var unassignedTrack = smf.Tracks.Single(t => t.TrackName == "#GM Kit");
            Assert.Equal(new[] { (360, 82, 95) }, unassignedTrack.NoteOns.Select(n => (n.Tick, n.Pitch, n.Velocity)).ToArray());

            // BFD3 Kit: 36(Kick)->48, 38(Snare)->50, 40(Snare Rim complement->Snare)->50
            var bfdTrack = smf.Tracks.Single(t => t.TrackName == "BFD3 Kit");
            Assert.Equal(
                new[] { (0, 48, 100), (120, 50, 110), (240, 50, 90) },
                bfdTrack.NoteOns.Select(n => (n.Tick, n.Pitch, n.Velocity)).ToArray());

            // AD2 Kit: 36(Kick)->60, 38(Snare)->62, 40(Snare Rim direct match)->64
            var ad2Track = smf.Tracks.Single(t => t.TrackName == "AD2 Kit");
            Assert.Equal(
                new[] { (0, 60, 100), (120, 62, 110), (240, 64, 90) },
                ad2Track.NoteOns.Select(n => (n.Tick, n.Pitch, n.Velocity)).ToArray());

            // 2. Cross-check with libMidi SMFLoader (with CodePagesEncodingProvider registered as in App.OnStartup)
            var loaded = SMFLoader.Load(outFile);
            Assert.Equal(4, loaded.Tracks.Count());
            Assert.Equal(480, loaded.Division);
        }
        finally
        {
            DeleteTempDir(tempDir);
        }
    }

    [Fact]
    public async Task Rt07_6_And_8_ConvertMidi_Format0_VerifiesSingleTrackFilesAndSafeReconvertSpec()
    {
        var tempDir = CreateTempDir();
        try
        {
            var map = CreateExportTestMap();
            var gmKit = map.Plugins.Single(p => p.Name == "GM").Kits.Single();
            var inputPath = CreateRichInputMidi(Path.Combine(tempDir, "TestDrumPattern_GM.mid"));
            var convertedDir = Path.Combine(tempDir, "TestDrumPattern_GM Converted");

            var settings = new SettingService(null!, null!) { ConvertMIDIFormat = MIDIFormat.Format0 };
            var dialog = new RecordingDialog();

            // RT-07.6: Initial Format 0 conversion with BFD3 Kit + AD2 Kit
            using (var vm = new ConvertMidiViewModel(map, dialog, settings)
            {
                BaseOn = gmKit,
                LastConvertMIDIFilePath = inputPath
            })
            {
                vm.KitListView.OfType<KitListItem>().Single(k => k.KitName == "BFD3 Kit").IsChecked = true;
                vm.KitListView.OfType<KitListItem>().Single(k => k.KitName == "AD2 Kit").IsChecked = true;
                await vm.ConvertCommand.ExecuteAsync(null);
            }

            Assert.Empty(dialog.Errors);
            Assert.True(Directory.Exists(convertedDir));

            var midFiles = Directory.GetFiles(convertedDir, "*.mid").Select(Path.GetFileName).OrderBy(x => x).ToArray();
            Assert.Equal(new[] { "#GM Kit.mid", "AD2 Kit.mid", "BFD3 Kit.mid" }, midFiles);

            // Independent binary verification of each Format 0 file
            var bfdSmf = IndependentSmfParser.Parse(Path.Combine(convertedDir, "BFD3 Kit.mid"));
            Assert.Equal(0, bfdSmf.Format);
            Assert.Single(bfdSmf.Tracks);
            Assert.Equal("BFD3 Kit", bfdSmf.Tracks[0].TrackName);
            Assert.Equal(
                new[] { (0, 48, 100), (120, 50, 110), (240, 50, 90) },
                bfdSmf.Tracks[0].NoteOns.Select(n => (n.Tick, n.Pitch, n.Velocity)).ToArray());

            var unassignedSmf = IndependentSmfParser.Parse(Path.Combine(convertedDir, "#GM Kit.mid"));
            Assert.Equal(0, unassignedSmf.Format);
            Assert.Single(unassignedSmf.Tracks);
            Assert.Equal(new[] { (360, 82, 95) }, unassignedSmf.Tracks[0].NoteOns.Select(n => (n.Tick, n.Pitch, n.Velocity)).ToArray());

            // RT-07.8 (Updated Safe Cleanup Spec):
            // (a) Reconvert with only BFD3 Kit -> stale managed AD2 Kit.mid is cleanly removed
            using (var vm = new ConvertMidiViewModel(map, dialog, settings)
            {
                BaseOn = gmKit,
                LastConvertMIDIFilePath = inputPath
            })
            {
                vm.KitListView.OfType<KitListItem>().Single(k => k.KitName == "BFD3 Kit").IsChecked = true;
                await vm.ConvertCommand.ExecuteAsync(null);
            }

            Assert.Empty(dialog.Errors);
            Assert.False(File.Exists(Path.Combine(convertedDir, "AD2 Kit.mid")));
            Assert.True(File.Exists(Path.Combine(convertedDir, "BFD3 Kit.mid")));
            Assert.True(File.Exists(Path.Combine(convertedDir, "#GM Kit.mid")));

            // (b) Non-MIDI file placed in Converted folder -> refused safely without deleting user file
            var dummyTxt = Path.Combine(convertedDir, "dummy.txt");
            File.WriteAllText(dummyTxt, "do not delete");
            dialog.Errors.Clear();

            using (var vm = new ConvertMidiViewModel(map, dialog, settings)
            {
                BaseOn = gmKit,
                LastConvertMIDIFilePath = inputPath
            })
            {
                vm.KitListView.OfType<KitListItem>().Single(k => k.KitName == "BFD3 Kit").IsChecked = true;
                await vm.ConvertCommand.ExecuteAsync(null);
            }

            Assert.Single(dialog.Errors);
            Assert.True(File.Exists(dummyTxt));
            Assert.Equal("do not delete", File.ReadAllText(dummyTxt));
        }
        finally
        {
            DeleteTempDir(tempDir);
        }
    }

    #endregion

    #region Independent Pure-C# SMF Binary Parser

    private sealed record SmfNoteOn(int Tick, int Channel, int Pitch, int Velocity);
    private sealed record SmfTrackInfo(string? TrackName, int? TempoMicrosecondsPerBeat, List<SmfNoteOn> NoteOns);
    private sealed record SmfFileInfo(int Format, int Division, List<SmfTrackInfo> Tracks);

    private static class IndependentSmfParser
    {
        public static SmfFileInfo Parse(string path)
        {
            byte[] raw = File.ReadAllBytes(path);
            if (raw.Length < 14 || Encoding.ASCII.GetString(raw, 0, 4) != "MThd")
            {
                throw new InvalidDataException("Invalid SMF MThd header.");
            }

            uint headerLen = BinaryPrimitives.ReadUInt32BigEndian(raw.AsSpan(4, 4));
            ushort format = BinaryPrimitives.ReadUInt16BigEndian(raw.AsSpan(8, 2));
            ushort trackCount = BinaryPrimitives.ReadUInt16BigEndian(raw.AsSpan(10, 2));
            ushort division = BinaryPrimitives.ReadUInt16BigEndian(raw.AsSpan(12, 2));

            int pos = 8 + (int)headerLen;
            var tracks = new List<SmfTrackInfo>();

            for (int t = 0; t < trackCount; t++)
            {
                if (pos + 8 > raw.Length || Encoding.ASCII.GetString(raw, pos, 4) != "MTrk")
                {
                    throw new InvalidDataException("Missing MTrk chunk.");
                }

                uint trackLen = BinaryPrimitives.ReadUInt32BigEndian(raw.AsSpan(pos + 4, 4));
                int trackStart = pos + 8;
                int trackEnd = trackStart + (int)trackLen;
                pos = trackEnd;

                int idx = trackStart;
                int absTick = 0;
                byte runningStatus = 0;
                string? trackName = null;
                int? tempo = null;
                var noteOns = new List<SmfNoteOn>();

                while (idx < trackEnd)
                {
                    absTick += ReadVlq(raw, ref idx);
                    byte status = raw[idx];
                    if (status < 0x80)
                    {
                        status = runningStatus;
                    }
                    else
                    {
                        idx++;
                        if (status < 0xF0)
                        {
                            runningStatus = status;
                        }
                    }

                    if (status == 0xFF)
                    {
                        byte metaType = raw[idx++];
                        int metaLen = ReadVlq(raw, ref idx);
                        if (metaType == 0x03)
                        {
                            trackName = Encoding.UTF8.GetString(raw, idx, metaLen);
                        }
                        else if (metaType == 0x51 && metaLen == 3)
                        {
                            tempo = (raw[idx] << 16) | (raw[idx + 1] << 8) | raw[idx + 2];
                        }

                        idx += metaLen;
                    }
                    else if (status == 0xF0 || status == 0xF7)
                    {
                        int sysexLen = ReadVlq(raw, ref idx);
                        idx += sysexLen;
                    }
                    else
                    {
                        int eventType = status & 0xF0;
                        int channel = status & 0x0F;
                        if (eventType == 0xC0 || eventType == 0xD0)
                        {
                            idx += 1;
                        }
                        else
                        {
                            byte d1 = raw[idx++];
                            byte d2 = raw[idx++];
                            if (eventType == 0x90 && d2 > 0)
                            {
                                noteOns.Add(new SmfNoteOn(absTick, channel, d1, d2));
                            }
                        }
                    }
                }

                tracks.Add(new SmfTrackInfo(trackName, tempo, noteOns));
            }

            return new SmfFileInfo(format, division, tracks);
        }

        private static int ReadVlq(byte[] data, ref int idx)
        {
            int value = 0;
            while (true)
            {
                byte b = data[idx++];
                value = (value << 7) | (b & 0x7F);
                if ((b & 0x80) == 0)
                {
                    return value;
                }
            }
        }
    }

    #endregion

    #region Helpers

    private static MapData CreateExportTestMap()
    {
        var map = new MapData();

        var kickPart = new Part
        {
            ID = 1,
            Name = "Kick",
            DisplayOrder = 1,
            Color = "FFFF0000",
            ScorePitch = 64,
            NoteHead = StudioOneNoteHead.nhdX,
            Technique = StudioOneTechnique.circ,
            NoteHeadSet = 1
        };
        // Note: DrumMapOrder intentionally reverses Kick(2) vs Snare(1) to test UseArticulation order difference!
        kickPart.Articulations.Add(new Articulation { ID = 1, Name = "Kick Main", DisplayOrder = 1, DrumMapOrder = 2 });

        var snarePart = new Part
        {
            ID = 2,
            Name = "Snare",
            DisplayOrder = 2,
            Color = "FF00FF00",
            ScorePitch = 67
        };
        snarePart.Articulations.Add(new Articulation { ID = 2, Name = "Snare Center", DisplayOrder = 1, DrumMapOrder = 1 });
        snarePart.Articulations.Add(new Articulation { ID = 3, Name = "Snare Rim", DisplayOrder = 2, DrumMapOrder = 3, Complement = 2 });

        map.Parts.Add(kickPart);
        map.Parts.Add(snarePart);

        // Plugin 1: GM (BaseOn)
        var gmKit = CreateFullKit(1, "GM Kit");
        SetPitch(gmKit, 36, "GM Kick", 1, 1);
        SetPitch(gmKit, 38, "GM Snare", 2, 2);
        SetPitch(gmKit, 40, "GM Rim", 3, 3);
        map.Plugins.Add(new Plugin { ID = 1, Name = "GM", DisplayOrder = 1, Kits = { gmKit } });

        // Plugin 2: BFD3 (has Kick=48, Snare=50; NO Snare Rim -> uses Complement -> 50!)
        var bfdKit = CreateFullKit(2, "BFD3 Kit");
        SetPitch(bfdKit, 48, "BFD Kick", 1, 1);
        SetPitch(bfdKit, 50, "BFD Snare", 2, 2);
        map.Plugins.Add(new Plugin { ID = 2, Name = "BFD3", DisplayOrder = 2, Kits = { bfdKit } });

        // Plugin 3: AD2 (has Kick=60, Snare=62, Snare Rim=64)
        var ad2Kit = CreateFullKit(3, "AD2 Kit");
        SetPitch(ad2Kit, 60, "AD2 Kick", 1, 1);
        SetPitch(ad2Kit, 62, "AD2 Snare", 2, 2);
        SetPitch(ad2Kit, 64, "AD2 Rim", 3, 3);
        map.Plugins.Add(new Plugin { ID = 3, Name = "AD2", DisplayOrder = 3, Kits = { ad2Kit } });

        return map;
    }

    private static Kit CreateFullKit(int id, string name)
    {
        var kit = new Kit { ID = id, Name = name, DisplayOrder = 1 };
        foreach (int p in Enumerable.Range(0, 128))
        {
            kit.Pitches.Add(new KitPitch { Pitch = p, DisplayOrder = p + 10 });
        }

        return kit;
    }

    private static void SetPitch(Kit kit, int pitch, string name, int articId, int displayOrder)
    {
        var kp = kit.Pitches.Single(x => x.Pitch == pitch);
        kp.Name = name;
        kp.ArticulationID = articId;
        kp.DisplayOrder = displayOrder;
        kp.Separator = DrumSeparator.None;
    }

    private static string CreateRichInputMidi(string filePath)
    {
        var src = new MidiData(480);

        var sysTrack = new Track(src);
        sysTrack.EventAdd(new MidiEvent(sysTrack) { AbsoluteTick = 0, Message = new SequenceTrackName("TestSysTrack") });
        sysTrack.EventAdd(new MidiEvent(sysTrack) { AbsoluteTick = 0, Message = new Tempo(120) });
        sysTrack.EventAdd(new MidiEvent(sysTrack) { AbsoluteTick = 480, Message = new EndOfTrack() });
        src.AddTrack(sysTrack);

        var drumTrack = new Track(src);
        drumTrack.EventAdd(new MidiEvent(drumTrack) { AbsoluteTick = 0, Message = new NoteOn(10, 36, 100) });
        drumTrack.EventAdd(new MidiEvent(drumTrack) { AbsoluteTick = 60, Message = new NoteOff(10, 36, 0) });
        drumTrack.EventAdd(new MidiEvent(drumTrack) { AbsoluteTick = 120, Message = new NoteOn(10, 38, 110) });
        drumTrack.EventAdd(new MidiEvent(drumTrack) { AbsoluteTick = 180, Message = new NoteOff(10, 38, 0) });
        drumTrack.EventAdd(new MidiEvent(drumTrack) { AbsoluteTick = 240, Message = new NoteOn(10, 40, 90) });
        drumTrack.EventAdd(new MidiEvent(drumTrack) { AbsoluteTick = 300, Message = new NoteOff(10, 40, 0) });
        // Unassigned note 82 -> goes to #GM Kit track
        drumTrack.EventAdd(new MidiEvent(drumTrack) { AbsoluteTick = 360, Message = new NoteOn(10, 82, 95) });
        drumTrack.EventAdd(new MidiEvent(drumTrack) { AbsoluteTick = 420, Message = new NoteOff(10, 82, 0) });
        drumTrack.EventAdd(new MidiEvent(drumTrack) { AbsoluteTick = 480, Message = new EndOfTrack() });
        src.AddTrack(drumTrack);

        src.Organize();
        src.FilePath = filePath;
        SMFConverter.SaveMidiData(src, filter: false);
        return filePath;
    }

    private static string CreateTempDir()
    {
        var dir = Path.Combine(Path.GetTempPath(), $"qbdrummap-exp-midi-{Guid.NewGuid():N}");
        Directory.CreateDirectory(dir);
        return dir;
    }

    private static void DeleteTempDir(string dir)
    {
        if (Directory.Exists(dir))
        {
            Directory.Delete(dir, recursive: true);
        }
    }

    private sealed class RecordingDialog : IDialogService
    {
        public string? SelectedFolder { get; set; }
        public List<string> Errors { get; } = [];
        public Task<string?> ShowOpenFileDialog(string? title, string? filter = "", string? path = "") => Task.FromResult<string?>(null);
        public Task<string?> ShowSaveFileDialog(string? title, string? filter = "", string? path = "", string? suggestedFileName = "") => Task.FromResult<string?>(null);
        public Task<string?> ShowSelectFolderDialog(string? title, string? path = "") => Task.FromResult(SelectedFolder);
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
