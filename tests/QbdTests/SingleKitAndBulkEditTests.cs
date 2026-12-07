using System.Collections.ObjectModel;
using System.ComponentModel;
using System.Reflection;
using System.Xml.Linq;
using Avalonia.Controls;
using Avalonia.Input;
using Avalonia.Threading;
using Avalonia.VisualTree;
using libQBAvalonia.Controls;
using libQBAvalonia.DialogServices;
using libQBAvalonia.Localization;
using libQBAvalonia.UndoRedo;
using libQBAvalonia.WindowServices;
using QBDrumMap.Class.Cubase;
using QBDrumMap.Class.MapModels;
using QBDrumMap.Class.StudioOne;
using QBDrumMap.Contracts.Services;
using QBDrumMap.Services;
using QBDrumMap.ViewModels;
using QBDrumMap.ViewModels.Controls;
using QBDrumMap.Views;
using QBDrumMap.Views.Controls;
using Xunit;
using DrumSeparator = QBDrumMap.Class.MapModels.Separator;

namespace UnitTest;

public sealed class SingleKitAndBulkEditTests
{
    public SingleKitAndBulkEditTests()
    {
        LocalizationManager.Instance.RegisterResourceManager("QBDrumMap.Resources", QBDrumMap.Resources.ResourceManager);
        LocalizationManager.Instance.RegisterResourceManager("QBDrumMap.Name", QBDrumMap.Name.ResourceManager);
    }

    [Fact]
    public async Task Rt05_1_ArticulationMapView_DisplaysPrimaryAndSubComplementItems()
    {
        await HeadlessTestSession.Instance.Value.Dispatch(async () =>
        {
            var map = CreateRichMap();
            var kit = map.Plugins[0].Kits[0];
            using var articMapVm = new ArticulationMapViewModel(map);
            var owner = new Window { Width = 1000, Height = 700 };
            owner.Show();

            var windowService = new ArticMapWindowService(owner, articMapVm);
            var dialog = new RecordingDialog();
            using var panelVm = new KitPitchesPanelViewModel(
                map, dialog, windowService, new UndoManager(), new SettingService(null!, null!), new StubMidiService(), kit, sameKit: false);

            var task = panelVm.ShowArticulationMapCommand.ExecuteAsync(null);
            var view = Assert.IsType<ArticulationMapView>(Assert.Single(owner.OwnedWindows));
            try
            {
                Dispatcher.UIThread.RunJobs();
                view.UpdateLayout();

                Assert.Equal("SourcePlugin", articMapVm.Plugin.Name);
                Assert.Equal("SourceKit", articMapVm.Kit.Name);

                var items = articMapVm.ArticulationMapView.OfType<ArticulationMapItem>().ToArray();
                Assert.Contains(items, i => i.Name == "Kick Main" && !i.IsSub && i.Pitch == 36);
                Assert.Contains(items, i => i.Name == "Snare Center" && !i.IsSub && i.Pitch == 38);
                // Complement articulation (Snare Alt -> complements Snare Center) should appear as IsSub == true
                Assert.Contains(items, i => i.Name == "Snare Alt" && i.IsSub && i.Pitch == 38);

                var statusBar = Assert.Single(view.GetVisualDescendants().OfType<DataGridStatusBar>());
                Assert.Contains(items.Length.ToString(), statusBar.GetVisualDescendants().OfType<TextBlock>().First(t => t.Name == "RowsText").Text);

                // Escape key closes ArticulationMapView
                view.RaiseEvent(new KeyEventArgs { RoutedEvent = InputElement.KeyDownEvent, Key = Key.Escape });
                await task.WaitAsync(TimeSpan.FromSeconds(3));
            }
            finally
            {
                if (view.IsVisible)
                {
                    view.Close();
                }

                owner.Close();
            }
        }, CancellationToken.None);
    }

    [Fact]
    public async Task Rt05_2_3_4_SingleKitExportAndImportThreeFormatsAndTruncateLongNames()
    {
        var tempDir = Path.Combine(Path.GetTempPath(), $"qbdrummap-rt05-{Guid.NewGuid():N}");
        Directory.CreateDirectory(tempDir);
        try
        {
            var map = CreateRichMap();
            var srcKit = map.Plugins[0].Kits[0];
            var settings = new SettingService(null!, null!)
            {
                UseArticulation = true,
                UseArticulationPitchName = false
            };
            var dialog = new RecordingDialog { SelectedFolder = tempDir };

            using (var exportPanel = new KitPitchesPanelViewModel(
                map, dialog, CreateNoOp<IWindowService>(), new UndoManager(), settings, new StubMidiService(), srcKit, sameKit: false))
            {
                await exportPanel.ExportStudioOneCommand.ExecuteAsync(null);
                await exportPanel.ExportCubaseCommand.ExecuteAsync(null);
                await exportPanel.ExportTextCommand.ExecuteAsync(null);
            }

            Assert.Empty(dialog.Errors);

            var pitchlistPath = Path.Combine(tempDir, "SourceKit.pitchlist");
            var drmPath = Path.Combine(tempDir, "SourceKit.drm");
            var tsvPath = Path.Combine(tempDir, "SourceKit.tsv");

            // Verify exported .pitchlist content
            var plDoc = XDocument.Load(pitchlistPath);
            Assert.Equal("SourceKit", plDoc.Root?.Attribute("title")?.Value);
            var plKick = plDoc.Root!.Elements("Music.PitchName").Single(e => e.Attribute("pitch")?.Value == "36");
            Assert.Equal("Kick Drum (-)", plKick.Attribute("name")?.Value);
            Assert.Equal("FFFF0000", plKick.Attribute("color")?.Value);

            // Verify exported .drm content
            var drmDoc = XDocument.Load(drmPath);
            Assert.Equal("DrumMap", drmDoc.Root?.Name.LocalName);
            var mapItems = drmDoc.Root!.Elements("list").Single(e => e.Attribute("name")?.Value == "Map").Elements("item").ToArray();
            var orderItems = drmDoc.Root.Elements("list").Single(e => e.Attribute("name")?.Value == "Order").Elements("item").ToArray();
            Assert.Equal(128, mapItems.Length);
            Assert.Equal(128, orderItems.Length);

            // Verify exported .tsv content
            var tsvLines = File.ReadAllLines(tsvPath);
            Assert.Equal("Pitch\tNote\tName\tArticulation\tSeparator", tsvLines[0]);
            Assert.Equal(129, tsvLines.Length);
            Assert.Contains(tsvLines, l => l.StartsWith("36\t") && l.Contains("\tKick Drum\tKick Main\tSeparate"));

            // RT-05.3: Add test plugin & 4 empty kits via KitPanelViewModel
            var targetPlugin = new Plugin { ID = 2, Name = "ImportPlugin", DisplayOrder = 2 };
            map.Plugins.Add(targetPlugin);
            var undo = new UndoManager();
            var midi = new StubMidiService();
            var pitchFactory = new KitPitchesPanelFactory(map, dialog, CreateNoOp<IWindowService>(), undo, settings, midi);
            using var kitPanel = new KitPanelViewModel(map, dialog, undo, settings, midi, pitchFactory, targetPlugin);
            for (int i = 0; i < 4; i++)
            {
                kitPanel.AddCommand.Execute(null);
            }

            Assert.Equal(4, targetPlugin.Kits.Count);
            Assert.All(targetPlugin.Kits, k => Assert.Equal(128, k.Pitches.Count));

            // RT-05.4a: Import .pitchlist
            dialog.OpenFileResult = pitchlistPath;
            using (var importPanel = new KitPitchesPanelViewModel(map, dialog, CreateNoOp<IWindowService>(), undo, settings, midi, targetPlugin.Kits[0], false))
            {
                await importPanel.ImportCommand.ExecuteAsync(null);
            }

            Assert.Equal("SourceKit", targetPlugin.Kits[0].Name);
            Assert.Equal("Kick Drum (-)", targetPlugin.Kits[0].Pitches.Single(p => p.Pitch == 36).Name);
            Assert.Equal(0, targetPlugin.Kits[0].Pitches.Single(p => p.Pitch == 36).ArticulationID);

            // RT-05.4b: Import .drm
            dialog.OpenFileResult = drmPath;
            using (var importPanel = new KitPitchesPanelViewModel(map, dialog, CreateNoOp<IWindowService>(), undo, settings, midi, targetPlugin.Kits[1], false))
            {
                await importPanel.ImportCommand.ExecuteAsync(null);
            }

            Assert.Equal("SourceKit", targetPlugin.Kits[1].Name);
            Assert.Equal("Snare Hit (*)", targetPlugin.Kits[1].Pitches.Single(p => p.Pitch == 38).Name);

            // RT-05.4c: Import .tsv (restores Articulation & Separator!)
            dialog.OpenFileResult = tsvPath;
            using (var importPanel = new KitPitchesPanelViewModel(map, dialog, CreateNoOp<IWindowService>(), undo, settings, midi, targetPlugin.Kits[2], false))
            {
                await importPanel.ImportCommand.ExecuteAsync(null);
            }

            var importedKick = targetPlugin.Kits[2].Pitches.Single(p => p.Pitch == 36);
            Assert.Equal("Kick Drum", importedKick.Name);
            Assert.Equal(1, importedKick.ArticulationID);
            Assert.Equal(DrumSeparator.Separate, importedKick.Separator);

            // RT-05.4d: Import long-name .tsv -> truncated to 64 characters (ExModel.NAME_MAX_LENGTH)
            string longName = new string('A', 80);
            var longTsvPath = Path.Combine(tempDir, new string('K', 75) + ".tsv");
            File.WriteAllLines(longTsvPath,
            [
                "Pitch\tNote\tName\tArticulation\tSeparator",
                $"36\tC1\t{longName}\tKick Main\tNone"
            ]);
            dialog.OpenFileResult = longTsvPath;
            using (var importPanel = new KitPitchesPanelViewModel(map, dialog, CreateNoOp<IWindowService>(), undo, settings, midi, targetPlugin.Kits[3], false))
            {
                await importPanel.ImportCommand.ExecuteAsync(null);
            }

            Assert.Equal(ExModel.NAME_MAX_LENGTH, targetPlugin.Kits[3].Name.Length);
            Assert.Equal(ExModel.NAME_MAX_LENGTH, targetPlugin.Kits[3].Pitches.Single(p => p.Pitch == 36).Name.Length);
            Assert.Empty(dialog.Errors);
        }
        finally
        {
            if (Directory.Exists(tempDir))
            {
                Directory.Delete(tempDir, recursive: true);
            }
        }
    }

    [Fact]
    public async Task Rt05_5_ContextMenuBulkOperations_CopyClearAndAutoAssign()
    {
        await HeadlessTestSession.Instance.Value.Dispatch(async () =>
        {
            var map = CreateRichMap();
            var srcKit = map.Plugins[0].Kits[0];

            var dstKit = new Kit { ID = 2, Name = "DestKit", DisplayOrder = 2 };
            foreach (int p in Enumerable.Range(0, 128))
            {
                dstKit.Pitches.Add(new KitPitch { Pitch = p, DisplayOrder = p + 1 });
            }

            dstKit.Pitches.Single(p => p.Pitch == 36).Name = "Kick";
            dstKit.Pitches.Single(p => p.Pitch == 38).Name = "Snare";
            map.Plugins[0].Kits.Add(dstKit);

            var dialog = new RecordingDialog { ConfirmResult = true };
            var settings = new SettingService(null!, null!);
            using var panelVm = new KitPitchesPanelViewModel(map, dialog, CreateNoOp<IWindowService>(), new UndoManager(), settings, new StubMidiService(), dstKit, sameKit: false);
            var panel = new KitPitchesPanel { DataContext = panelVm };
            var host = new Window { Width = 1000, Height = 700, Content = panel };
            host.Show();
            try
            {
                Dispatcher.UIThread.RunJobs();
                host.UpdateLayout();

                // Verify ContextMenu binds to the expected bulk commands
                var grid = Assert.Single(panel.GetVisualDescendants().OfType<DataGrid>());
                Assert.NotNull(grid.ContextMenu);
                var menuItems = grid.ContextMenu.Items.OfType<MenuItem>().ToArray();
                Assert.Contains(menuItems, m => ReferenceEquals(m.Command, panelVm.CopyArticulationCommand));
                Assert.Contains(menuItems, m => ReferenceEquals(m.Command, panelVm.AutoAssignArticulationCommand));
                Assert.Contains(menuItems, m => ReferenceEquals(m.Command, panelVm.ClearArticulationAndSeparatorCommand));
                Assert.Contains(menuItems, m => ReferenceEquals(m.Command, panelVm.CompressForwardCommand));
                Assert.Contains(menuItems, m => ReferenceEquals(m.Command, panelVm.ResetOrdrByPitchCommand));

                // 1. Copy without ArticulationSource -> error dialog
                await panelVm.CopyArticulationCommand.ExecuteAsync(null);
                Assert.Single(dialog.Errors);
                dialog.Errors.Clear();

                // 2. Copy with ArticulationSource -> copies ArticulationID & Separator for named pitches only
                panelVm.ArticulationSource = srcKit;
                await panelVm.CopyArticulationCommand.ExecuteAsync(null);
                Assert.Empty(dialog.Errors);
                Assert.Equal(1, dstKit.Pitches.Single(p => p.Pitch == 36).ArticulationID);
                Assert.Equal(DrumSeparator.Separate, dstKit.Pitches.Single(p => p.Pitch == 36).Separator);
                Assert.Equal(2, dstKit.Pitches.Single(p => p.Pitch == 38).ArticulationID);
                Assert.Equal(0, dstKit.Pitches.Single(p => p.Pitch == 40).ArticulationID);

                // 3. ClearArticulationAndSeparator -> resets all
                await panelVm.ClearArticulationAndSeparatorCommand.ExecuteAsync(null);
                Assert.All(dstKit.Pitches, p =>
                {
                    Assert.Equal(0, p.ArticulationID);
                    Assert.Equal(DrumSeparator.None, p.Separator);
                });

                // 4. AutoAssignArticulation -> assigns matching pitches & shows info summary
                dialog.Infos.Clear();
                await panelVm.AutoAssignArticulationCommand.ExecuteAsync(null);
                Assert.Single(dialog.Infos);
                Assert.True(dstKit.Pitches.Single(p => p.Pitch == 36).ArticulationID > 0
                    || dstKit.Pitches.Single(p => p.Pitch == 38).ArticulationID > 0);
            }
            finally
            {
                host.Content = null;
                host.Close();
            }
        }, CancellationToken.None);
    }

    [Fact]
    public async Task Rt05_6_CompressForwardAndResetOrderByPitch_ReorderRowsAndRespectConfirm()
    {
        var map = CreateRichMap();
        var kit = map.Plugins[0].Kits[0];
        var dialog = new RecordingDialog { ConfirmResult = false };
        using var panelVm = new KitPitchesPanelViewModel(
            map, dialog, CreateNoOp<IWindowService>(), new UndoManager(), new SettingService(null!, null!), new StubMidiService(), kit, sameKit: false);

        // Cancelled CompressForward -> order unchanged (pitch 36 is still at DisplayOrder 37)
        await panelVm.CompressForwardCommand.ExecuteAsync(null);
        Assert.Equal(37, kit.Pitches.Single(p => p.Pitch == 36).DisplayOrder);

        // Confirmed CompressForward -> named pitches (36, 38) packed to DisplayOrder 1, 2
        dialog.ConfirmResult = true;
        await panelVm.CompressForwardCommand.ExecuteAsync(null);
        Assert.Equal(1, kit.Pitches.Single(p => p.Pitch == 36).DisplayOrder);
        Assert.Equal(2, kit.Pitches.Single(p => p.Pitch == 38).DisplayOrder);
        Assert.Equal(3, kit.Pitches.Single(p => p.Pitch == 0).DisplayOrder);

        // Cancelled ResetOrderByPitch -> stays compressed
        dialog.ConfirmResult = false;
        await panelVm.ResetOrdrByPitchCommand.ExecuteAsync(null);
        Assert.Equal(1, kit.Pitches.Single(p => p.Pitch == 36).DisplayOrder);

        // Confirmed ResetOrderByPitch -> DisplayOrder = Pitch + 1 for all 128 pitches
        dialog.ConfirmResult = true;
        await panelVm.ResetOrdrByPitchCommand.ExecuteAsync(null);
        Assert.All(kit.Pitches, p => Assert.Equal(p.Pitch + 1, p.DisplayOrder));
    }

    #region Helpers

    private static MapData CreateRichMap()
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
            Technique = StudioOneTechnique.circ
        };
        kickPart.Articulations.Add(new Articulation { ID = 1, Name = "Kick Main", DisplayOrder = 1, DrumMapOrder = 1 });

        var snarePart = new Part
        {
            ID = 2,
            Name = "Snare",
            DisplayOrder = 2,
            Color = "FF00FF00",
            ScorePitch = 67
        };
        snarePart.Articulations.Add(new Articulation { ID = 2, Name = "Snare Center", DisplayOrder = 1, DrumMapOrder = 2 });
        snarePart.Articulations.Add(new Articulation { ID = 3, Name = "Snare Alt", DisplayOrder = 2, DrumMapOrder = 3, Complement = 2 });

        map.Parts.Add(kickPart);
        map.Parts.Add(snarePart);

        var kit = new Kit { ID = 1, Name = "SourceKit", DisplayOrder = 1 };
        foreach (int p in Enumerable.Range(0, 128))
        {
            kit.Pitches.Add(new KitPitch { Pitch = p, DisplayOrder = p + 1 });
        }

        var p36 = kit.Pitches.Single(p => p.Pitch == 36);
        p36.Name = "Kick Drum";
        p36.ArticulationID = 1;
        p36.Separator = DrumSeparator.Separate;

        var p38 = kit.Pitches.Single(p => p.Pitch == 38);
        p38.Name = "Snare Hit";
        p38.ArticulationID = 2;
        p38.Separator = DrumSeparator.Duplicate;

        var plugin = new Plugin { ID = 1, Name = "SourcePlugin", DisplayOrder = 1 };
        plugin.Kits.Add(kit);
        map.Plugins.Add(plugin);
        return map;
    }

    private static T CreateNoOp<T>() where T : class => DispatchProxy.Create<T, NoOpProxy>();

    private class NoOpProxy : DispatchProxy
    {
        protected override object? Invoke(MethodInfo? targetMethod, object?[]? args)
        {
            var returnType = targetMethod?.ReturnType;
            if (returnType == null || returnType == typeof(void))
            {
                return null;
            }

            if (returnType == typeof(Task))
            {
                return Task.CompletedTask;
            }

            if (returnType.IsGenericType && returnType.GetGenericTypeDefinition() == typeof(Task<>))
            {
                var resultType = returnType.GetGenericArguments()[0];
                var defaultValue = resultType.IsValueType ? Activator.CreateInstance(resultType) : null;
                return typeof(Task).GetMethod(nameof(Task.FromResult))!.MakeGenericMethod(resultType).Invoke(null, [defaultValue]);
            }

            return returnType.IsValueType ? Activator.CreateInstance(returnType) : null;
        }
    }

    private sealed class ArticMapWindowService(Window defaultOwner, ArticulationMapViewModel articMapVm) : IWindowService
    {
        private readonly WindowService _inner = new(new Provider(articMapVm));

        public Task ShowWindowAsync<TWindow, TViewModel>(object? parameter = null, Window? owner = null)
            where TWindow : Window, new()
            where TViewModel : class
            => _inner.ShowWindowAsync<TWindow, TViewModel>(parameter, owner ?? defaultOwner);

        public Task ShowWindowWithCallbackAsync<TWindow, TViewModel, TResult>(
            object? parameter = null,
            Window? owner = null,
            Action<TResult?>? resultCallback = null)
            where TWindow : Window, new()
            where TViewModel : class
            => _inner.ShowWindowWithCallbackAsync<TWindow, TViewModel, TResult>(parameter, owner ?? defaultOwner, resultCallback);

        public void CloseWindow(Window window) => _inner.CloseWindow(window);

        private sealed class Provider(ArticulationMapViewModel vm) : IServiceProvider
        {
            public object? GetService(Type serviceType) => serviceType == typeof(ArticulationMapViewModel) ? vm : null;
        }
    }

    private sealed class RecordingDialog : IDialogService
    {
        public string? SelectedFolder { get; set; }
        public string? OpenFileResult { get; set; }
        public bool ConfirmResult { get; set; } = true;
        public List<string> Errors { get; } = [];
        public List<string> Infos { get; } = [];

        public Task<string?> ShowOpenFileDialog(string? title, string? filter = "", string? path = "") => Task.FromResult(OpenFileResult);
        public Task<string?> ShowSaveFileDialog(string? title, string? filter = "", string? path = "", string? suggestedFileName = "") => Task.FromResult<string?>(null);
        public Task<string?> ShowSelectFolderDialog(string? title, string? path = "") => Task.FromResult(SelectedFolder);
        public Task<bool?> ShowGenericDialogAsync(GenericDialogOptions options) => Task.FromResult<bool?>(true);
        public Task ShowInformationAsync(string message, string? title = null)
        {
            Infos.Add(message);
            return Task.CompletedTask;
        }
        public Task ShowAlertAsync(string message, string? title = null) => Task.CompletedTask;
        public Task ShowErrorAsync(string message, string? title = null)
        {
            Errors.Add(message);
            return Task.CompletedTask;
        }
        public Task<bool?> ShowWarningAsync(string message, string? title = null) => Task.FromResult<bool?>(true);
        public Task<bool?> ShowConfirmAsync(string message, string? title = null) => Task.FromResult<bool?>(ConfirmResult);
    }

    private sealed class StubMidiService : IMidiService
    {
        public event PropertyChangedEventHandler? PropertyChanged { add { } remove { } }
        public ObservableCollection<string> MidiInDevices { get; } = [];
        public ObservableCollection<string> MidiOutDevices { get; } = [];
        public string MidiInDevice { get; set; } = string.Empty;
        public string MidiOutDevice { get; set; } = string.Empty;
        public int MidiOutChannel { get; set; } = 10;
        public string MidiInDevState => string.Empty;
        public string MidiOutDevState => string.Empty;
        public int SoundCheckVelocity { get; set; } = 100;
        public int MidiInFixedPitch { get; set; }
        public bool FixedPitchEnabled { get; set; }
        public bool MidiThruEnabled { get; set; }
        public void SendNoteOn(int pitch, bool fixedPitch = false) { }
        public void SendNoteOff(int pitch, bool fixedPitch = false) { }
        public void SendProgramChange(Plugin plugin, Kit kit) { }
        public void SetSoundCheckPitch(int pitch) { }
        public void Dispose() { }
    }

    #endregion
}
