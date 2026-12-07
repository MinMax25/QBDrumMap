using System.Collections.ObjectModel;
using System.ComponentModel;
using System.Reflection;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Headless;
using Avalonia.Input;
using Avalonia.Input.Raw;
using Avalonia.Threading;
using Avalonia.VisualTree;
using libQBAvalonia.Controls;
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
using QBDrumMap.Views.Controls;
using Xunit;
using DrumSeparator = QBDrumMap.Class.MapModels.Separator;

namespace UnitTest;

public sealed class EditingSearchUndoTests
{
    public EditingSearchUndoTests()
    {
        LocalizationManager.Instance.RegisterResourceManager("QBDrumMap.Resources", QBDrumMap.Resources.ResourceManager);
        LocalizationManager.Instance.RegisterResourceManager("QBDrumMap.Name", QBDrumMap.Name.ResourceManager);
    }

    #region RT-03: Parts, Articulations, Score, Complement

    [Fact]
    public void Rt03_1_PartsViewModel_AddAndRenamePart_GeneratesUniqueNamesAndMarksModified()
    {
        var map = new MapData();
        var undo = new UndoManager();
        var settings = new SettingService(null!, null!);
        var dialog = new ConfigurableDialog();
        var factory = new PartPanelFactory(map, dialog, CreateNoOp<IWindowService>(), undo, settings);

        using var vm = new PartsViewModel(map, dialog, undo, factory);
        vm.AddCommand.Execute(null);
        vm.AddCommand.Execute(null);

        Assert.Equal(2, map.Parts.Count);
        Assert.NotEqual(map.Parts[0].Name, map.Parts[1].Name);
        Assert.Same(map.Parts[1], vm.SelectedPart);

        map.Parts[0].Name = "CustomKick";
        map.Parts[1].Name = "CustomSnare";
        Assert.Equal("CustomKick", map.Parts[0].Name);
        Assert.Equal("CustomSnare", map.Parts[1].Name);
        Assert.True(map.IsModified());
    }

    [Fact]
    public async Task Rt03_2_PartsPage_MultiSelectAndMoveCommands_UpdatesStatusBarAndOrder()
    {
        await HeadlessTestSession.Instance.Value.Dispatch(() =>
        {
            var map = new MapData();
            var p1 = new Part { ID = 1, Name = "Kick", DisplayOrder = 1 };
            var p2 = new Part { ID = 2, Name = "Snare", DisplayOrder = 2 };
            var p3 = new Part { ID = 3, Name = "HiHat", DisplayOrder = 3 };
            var p4 = new Part { ID = 4, Name = "Ride", DisplayOrder = 4 };
            map.Parts.Add(p1);
            map.Parts.Add(p2);
            map.Parts.Add(p3);
            map.Parts.Add(p4);

            var undo = new UndoManager();
            var settings = new SettingService(null!, null!);
            var dialog = new ConfigurableDialog();
            var factory = new PartPanelFactory(map, dialog, CreateNoOp<IWindowService>(), undo, settings);

            using var vm = new PartsViewModel(map, dialog, undo, factory);
            var page = new PartsPage(vm);
            var host = new Window { Width = 1000, Height = 700, Content = page };
            host.Show();
            try
            {
                Dispatcher.UIThread.RunJobs();
                host.UpdateLayout();

                var grid = page.FindControl<DataGrid>("PartsDataGrid")!;
                var statusBar = Assert.Single(
                    page.GetVisualDescendants().OfType<DataGridStatusBar>(),
                    sb => ReferenceEquals(sb.Grid, grid));

                grid.SelectedItems.Clear();
                grid.SelectedItems.Add(p2);
                grid.SelectedItems.Add(p3);
                Dispatcher.UIThread.RunJobs();

                Assert.Equal(2, vm.SelectedParts.Count);
                Assert.Contains("2", statusBar.GetVisualDescendants().OfType<TextBlock>().First(t => t.Name == "SelectedText").Text);

                vm.MoveTopCommand.Execute(null);
                Assert.Equal(new[] { "Snare", "HiHat", "Kick", "Ride" }, map.Parts.OrderBy(x => x.DisplayOrder).Select(x => x.Name).ToArray());

                // Edge: MoveUp at top keeps order stable
                vm.MoveUpCommand.Execute(null);
                Assert.Equal(new[] { "Snare", "HiHat", "Kick", "Ride" }, map.Parts.OrderBy(x => x.DisplayOrder).Select(x => x.Name).ToArray());

                vm.MoveBottomCommand.Execute(null);
                Assert.Equal(new[] { "Kick", "Ride", "Snare", "HiHat" }, map.Parts.OrderBy(x => x.DisplayOrder).Select(x => x.Name).ToArray());

                // Edge: MoveDown at bottom keeps order stable
                vm.MoveDownCommand.Execute(null);
                Assert.Equal(new[] { "Kick", "Ride", "Snare", "HiHat" }, map.Parts.OrderBy(x => x.DisplayOrder).Select(x => x.Name).ToArray());
            }
            finally
            {
                host.Content = null;
                host.Close();
            }
        }, CancellationToken.None);
    }

    [Fact]
    public async Task Rt03_3_PartPanel_ScoreExpanderAndScoreControls_PersistExpandedStateAndUpdatePreview()
    {
        await HeadlessTestSession.Instance.Value.Dispatch(() =>
        {
            var map = new MapData();
            var part = new Part
            {
                ID = 1,
                Name = "Snare",
                DisplayOrder = 1,
                Color = "FFFF0000",
                ScorePitch = 64,
                NoteHead = StudioOneNoteHead.nhdX,
                Technique = StudioOneTechnique.circ
            };
            map.Parts.Add(part);

            var undo = new UndoManager();
            var settings = new SettingService(null!, null!) { IsPartScoreViewExtended = false };
            var dialog = new ConfigurableDialog();

            using var vm = new PartPanelViewModel(map, dialog, CreateNoOp<IWindowService>(), undo, settings, part);
            var panel = new PartPanel { DataContext = vm };
            var host = new Window { Width = 900, Height = 750, Content = panel };
            host.Show();
            try
            {
                Dispatcher.UIThread.RunJobs();
                host.UpdateLayout();

                var expander = Assert.Single(panel.GetVisualDescendants().OfType<Expander>());
                Assert.False(expander.IsExpanded);

                // Toggle Expander UI -> updates SettingService.IsPartScoreViewExtended
                expander.IsExpanded = true;
                Dispatcher.UIThread.RunJobs();
                Assert.True(settings.IsPartScoreViewExtended);
                Assert.True(vm.IsScoreExpanded);

                var selector = Assert.Single(panel.GetVisualDescendants().OfType<ScorePitchSelector>());
                Assert.Equal(64, selector.ScorePitch);
                Assert.Equal(StudioOneNoteHead.nhdX, selector.NoteHead);
                Assert.Equal(StudioOneTechnique.circ, selector.Technique);

                // Change score fields -> preview control updates via binding
                part.ScorePitch = 67;
                part.NoteHead = StudioOneNoteHead.nhDi;
                part.Technique = StudioOneTechnique.stac;
                Dispatcher.UIThread.RunJobs();

                Assert.Equal(67, selector.ScorePitch);
                Assert.Equal(StudioOneNoteHead.nhDi, selector.NoteHead);
                Assert.Equal(StudioOneTechnique.stac, selector.Technique);

                // ClearColorCommand resets color to transparent
                vm.ClearColorCommand.Execute(null);
                Assert.Equal("00000000", part.Color);
            }
            finally
            {
                host.Content = null;
                host.Close();
            }
        }, CancellationToken.None);
    }

    [Fact]
    public async Task Rt03_4_SearchArticulation_RealTextBoxInputFiltersRowsAndSetsPartComplement()
    {
        await HeadlessTestSession.Instance.Value.Dispatch(async () =>
        {
            var map = new MapData();
            var part = new Part { ID = 1, Name = "Snare", DisplayOrder = 1 };
            var targetArtic = new Articulation { ID = 1, Name = "TestArtic1", DisplayOrder = 1 };
            var kickArtic = new Articulation { ID = 2, Name = "Kick Main", DisplayOrder = 2 };
            var rimArtic = new Articulation { ID = 3, Name = "Snare Rimshot", DisplayOrder = 3 };
            part.Articulations.Add(targetArtic);
            part.Articulations.Add(kickArtic);
            part.Articulations.Add(rimArtic);
            map.Parts.Add(part);

            using var searchVm = new SearchArticulationViewModel(map) { FilterArticulationName = string.Empty };
            var owner = new Window { Width = 800, Height = 600 };
            owner.Show();

            var windowService = new SingleOwnerWindowService(owner, searchVm);
            var dialog = new ConfigurableDialog();
            var settings = new SettingService(null!, null!);
            using var panelVm = new PartPanelViewModel(map, dialog, windowService, new UndoManager(), settings, part);

            var commandTask = panelVm.SearchComplementCommand.ExecuteAsync(targetArtic);
            var searchWindow = Assert.IsType<SearchArticulation>(Assert.Single(owner.OwnedWindows));
            try
            {
                Dispatcher.UIThread.RunJobs();
                searchWindow.UpdateLayout();

                var filterBox = Assert.Single(searchWindow.GetVisualDescendants().OfType<TextBox>());
                var grid = Assert.Single(searchWindow.GetVisualDescendants().OfType<DataGrid>());
                var statusBar = Assert.Single(searchWindow.GetVisualDescendants().OfType<DataGridStatusBar>());

                Assert.Equal(3, searchVm.Articulations.Count);

                // Type into the real TextBox via Avalonia Headless text input
                filterBox.Focus();
                Dispatcher.UIThread.RunJobs();
                searchWindow.KeyTextInput("Rimshot");
                Dispatcher.UIThread.RunJobs();
                searchWindow.UpdateLayout();

                Assert.Equal("Rimshot", filterBox.Text);
                Assert.Equal("Rimshot", searchVm.FilterArticulationName);
                Assert.Same(rimArtic, Assert.Single(searchVm.Articulations.OfType<Articulation>()));
                Assert.Contains("1", statusBar.GetVisualDescendants().OfType<TextBlock>().First(t => t.Name == "RowsText").Text);

                // Click the Confirm button for the filtered row
                var confirmBtn = Assert.Single(
                    grid.GetVisualDescendants().OfType<Button>(),
                    b => ReferenceEquals(b.CommandParameter, rimArtic));
                var center = confirmBtn.TranslatePoint(new Point(confirmBtn.Bounds.Width / 2, confirmBtn.Bounds.Height / 2), searchWindow)!.Value;
                searchWindow.MouseDown(center, MouseButton.Left, RawInputModifiers.None);
                searchWindow.MouseUp(center, MouseButton.Left, RawInputModifiers.None);

                await commandTask.WaitAsync(TimeSpan.FromSeconds(3));
                Assert.Equal(rimArtic.ID, targetArtic.Complement);
            }
            finally
            {
                searchVm.FilterArticulationName = string.Empty;
                if (searchWindow.IsVisible)
                {
                    searchWindow.Close();
                }

                owner.Close();
            }
        }, CancellationToken.None);
    }

    [Fact]
    public async Task Rt03_5_And_7_ScoreComplementDrumMapOrderAndPitchArticulation_RoundTripToQbd()
    {
        var tempDir = Path.Combine(Path.GetTempPath(), $"qbdrummap-rt03-{Guid.NewGuid():N}");
        Directory.CreateDirectory(tempDir);
        try
        {
            var map = new MapData();
            var part = new Part
            {
                ID = 1,
                Name = "TestPart",
                DisplayOrder = 1,
                Color = "FF112233",
                ScorePitch = 64,
                NoteHead = StudioOneNoteHead.nhdX,
                Technique = StudioOneTechnique.circ,
                Voice = CubaseVoiceType.Down1
            };
            var a1 = new Articulation { ID = 1, Name = "TestArtic1", DisplayOrder = 1, DrumMapOrder = 2, Complement = 2 };
            var a2 = new Articulation { ID = 2, Name = "TestArtic2", DisplayOrder = 2, DrumMapOrder = 1 };
            part.Articulations.Add(a1);
            part.Articulations.Add(a2);
            map.Parts.Add(part);

            var plugin = new Plugin { ID = 1, Name = "GM", DisplayOrder = 1 };
            var kit = new Kit { ID = 1, Name = "GM", DisplayOrder = 1 };
            kit.Pitches.Add(new KitPitch { Pitch = 120, Name = "TestHit", ArticulationID = a1.ID, DisplayOrder = 1 });
            plugin.Kits.Add(kit);
            map.Plugins.Add(plugin);

            var filePath = Path.Combine(tempDir, "PartsEdited.qbd");
            Assert.True(await map.SaveAsync(filePath));

            var reloaded = new MapData();
            Assert.True(await reloaded.LoadAsync(filePath));

            var loadedPart = Assert.Single(reloaded.Parts);
            Assert.Equal("FF112233", loadedPart.Color);
            Assert.Equal(64, loadedPart.ScorePitch);
            Assert.Equal(StudioOneNoteHead.nhdX, loadedPart.NoteHead);
            Assert.Equal(StudioOneTechnique.circ, loadedPart.Technique);
            Assert.Equal(CubaseVoiceType.Down1, loadedPart.Voice);

            var loadedA1 = loadedPart.Articulations.Single(x => x.Name == "TestArtic1");
            var loadedA2 = loadedPart.Articulations.Single(x => x.Name == "TestArtic2");
            Assert.Equal(loadedA2.ID, loadedA1.Complement);
            Assert.Equal(2, loadedA1.DrumMapOrder);
            Assert.Equal(1, loadedA2.DrumMapOrder);

            var loadedPitch = reloaded.Plugins[0].Kits[0].Pitches.Single(x => x.Pitch == 120);
            Assert.Equal("TestHit", loadedPitch.Name);
            Assert.Equal(loadedA1.ID, loadedPitch.ArticulationID);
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
    public async Task Rt03_8_ClearComplementAndDeletePart_CascadesKitPitchArticulationReset()
    {
        var map = new MapData();
        var part = new Part { ID = 1, Name = "TargetPart", DisplayOrder = 1 };
        var a1 = new Articulation { ID = 10, Name = "ArticA", DisplayOrder = 1, Complement = 20 };
        part.Articulations.Add(a1);
        map.Parts.Add(part);

        var otherPart = new Part { ID = 2, Name = "KeepPart", DisplayOrder = 2 };
        var a2 = new Articulation { ID = 20, Name = "ArticB", DisplayOrder = 1 };
        otherPart.Articulations.Add(a2);
        map.Parts.Add(otherPart);

        var plugin = new Plugin { ID = 1, Name = "P1", DisplayOrder = 1 };
        var kit = new Kit { ID = 1, Name = "K1", DisplayOrder = 1 };
        var pitchTarget = new KitPitch { Pitch = 36, Name = "HitA", ArticulationID = 10, DisplayOrder = 1 };
        var pitchKeep = new KitPitch { Pitch = 38, Name = "HitB", ArticulationID = 20, DisplayOrder = 2 };
        kit.Pitches.Add(pitchTarget);
        kit.Pitches.Add(pitchKeep);
        plugin.Kits.Add(kit);
        map.Plugins.Add(plugin);

        var dialog = new ConfigurableDialog { ConfirmResult = false };
        var undo = new UndoManager();
        var settings = new SettingService(null!, null!);
        using var panelVm = new PartPanelViewModel(map, dialog, CreateNoOp<IWindowService>(), undo, settings, part);

        // ClearComplement cancelled -> preserved
        await panelVm.ClearComplementCommand.ExecuteAsync(a1);
        Assert.Equal(20, a1.Complement);

        // ClearComplement confirmed -> cleared to 0
        dialog.ConfirmResult = true;
        await panelVm.ClearComplementCommand.ExecuteAsync(a1);
        Assert.Equal(0, a1.Complement);

        // Delete Part cancelled -> preserved
        var factory = new PartPanelFactory(map, dialog, CreateNoOp<IWindowService>(), undo, settings);
        using var partsVm = new PartsViewModel(map, dialog, undo, factory);
        partsVm.SelectedPart = part;
        dialog.ConfirmResult = false;
        await partsVm.DeleteSelectedPartsCommand.ExecuteAsync(null);
        Assert.Equal(2, map.Parts.Count);
        Assert.Equal(10, pitchTarget.ArticulationID);

        // Delete Part confirmed -> part removed AND referencing KitPitch.ArticulationID reset to 0
        dialog.ConfirmResult = true;
        await partsVm.DeleteSelectedPartsCommand.ExecuteAsync(null);
        Assert.Single(map.Parts);
        Assert.Equal(0, pitchTarget.ArticulationID);
        Assert.Equal(20, pitchKeep.ArticulationID);
    }

    #endregion

    #region RT-04: Plugin, Kit, Pitch, Search Bulk Apply, Undo/Redo, Delete

    [Fact]
    public void Rt04_1_PluginViewModel_AddAndFourDirectionMove_UpdatesDisplayOrder()
    {
        var map = new MapData();
        var undo = new UndoManager();
        var settings = new SettingService(null!, null!);
        var dialog = new ConfigurableDialog();
        var midi = new StubMidiService();
        var pitchFactory = new KitPitchesPanelFactory(map, dialog, CreateNoOp<IWindowService>(), undo, settings, midi);
        var kitFactory = new KitPanelFactory(map, dialog, undo, settings, midi, pitchFactory);

        using var vm = new PluginViewModel(map, dialog, undo, kitFactory);
        vm.AddCommand.Execute(null);
        vm.AddCommand.Execute(null);
        vm.AddCommand.Execute(null);

        Assert.Equal(3, map.Plugins.Count);
        Assert.Equal(new[] { "Plugin1", "Plugin2", "Plugin3" }, map.Plugins.OrderBy(x => x.DisplayOrder).Select(x => x.Name).ToArray());

        vm.SelectedPlugin = map.Plugins[2]; // Plugin3
        vm.MoveTopCommand.Execute(null);
        Assert.Equal(new[] { "Plugin3", "Plugin1", "Plugin2" }, map.Plugins.OrderBy(x => x.DisplayOrder).Select(x => x.Name).ToArray());

        vm.MoveDownCommand.Execute(null);
        Assert.Equal(new[] { "Plugin1", "Plugin3", "Plugin2" }, map.Plugins.OrderBy(x => x.DisplayOrder).Select(x => x.Name).ToArray());

        vm.MoveBottomCommand.Execute(null);
        Assert.Equal(new[] { "Plugin1", "Plugin2", "Plugin3" }, map.Plugins.OrderBy(x => x.DisplayOrder).Select(x => x.Name).ToArray());

        vm.MoveUpCommand.Execute(null);
        Assert.Equal(new[] { "Plugin1", "Plugin3", "Plugin2" }, map.Plugins.OrderBy(x => x.DisplayOrder).Select(x => x.Name).ToArray());
    }

    [Fact]
    public void Rt04_2_And_3_KitPanel_AddKitCreates128Pitches_SupportsMoveProgramChangeAndPitchEdit()
    {
        var map = new MapData();
        var plugin = new Plugin { ID = 1, Name = "TestPlugin", DisplayOrder = 1 };
        map.Plugins.Add(plugin);

        var undo = new UndoManager();
        var settings = new SettingService(null!, null!);
        var dialog = new ConfigurableDialog();
        var midi = new StubMidiService();
        var pitchFactory = new KitPitchesPanelFactory(map, dialog, CreateNoOp<IWindowService>(), undo, settings, midi);

        using var vm = new KitPanelViewModel(map, dialog, undo, settings, midi, pitchFactory, plugin);
        vm.AddCommand.Execute(null);
        vm.AddCommand.Execute(null);

        Assert.Equal(2, plugin.Kits.Count);
        var kit1 = plugin.Kits[0];
        var kit2 = plugin.Kits[1];
        Assert.Equal(128, kit1.Pitches.Count);
        Assert.Equal(Enumerable.Range(0, 128), kit1.Pitches.Select(p => p.Pitch));
        Assert.Equal(Enumerable.Range(1, 128), kit1.Pitches.Select(p => p.DisplayOrder));

        kit1.BankSelectMSB = 10;
        kit1.BankSelectLSB = 20;
        kit1.ProgramNumber = 5;
        Assert.Equal(10, kit1.BankSelectMSB);
        Assert.Equal(20, kit1.BankSelectLSB);
        Assert.Equal(5, kit1.ProgramNumber);

        vm.SelectedKit = kit2;
        vm.MoveTopCommand.Execute(null);
        Assert.Equal(new[] { kit2.Name, kit1.Name }, plugin.Kits.OrderBy(x => x.DisplayOrder).Select(x => x.Name).ToArray());

        // RT-04.3: Edit pitch Name & Separator
        var p36 = kit1.Pitches.Single(p => p.Pitch == 36);
        var p38 = kit1.Pitches.Single(p => p.Pitch == 38);
        p36.Name = "SharedSnare";
        p36.Separator = DrumSeparator.Separate;
        p38.Name = "SharedSnare";
        p38.Separator = DrumSeparator.Duplicate;

        Assert.Equal("SharedSnare", p36.Name);
        Assert.Equal(DrumSeparator.Separate, p36.Separator);
        Assert.Equal(DrumSeparator.Duplicate, p38.Separator);
    }

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public async Task Rt04_4_SearchArticulation_RealTextBoxInputAndSameNameBulkApply(bool confirmBulkApply)
    {
        await HeadlessTestSession.Instance.Value.Dispatch(async () =>
        {
            var map = new MapData();
            var part = new Part { ID = 1, Name = "Snare", DisplayOrder = 1 };
            var snareHit = new Articulation { ID = 11, Name = "Snare Hit", DisplayOrder = 1 };
            var kickHit = new Articulation { ID = 12, Name = "Kick Hit", DisplayOrder = 2 };
            part.Articulations.Add(snareHit);
            part.Articulations.Add(kickHit);
            map.Parts.Add(part);

            var plugin = new Plugin { ID = 1, Name = "P1", DisplayOrder = 1 };
            var kit = new Kit { ID = 1, Name = "K1", DisplayOrder = 1 };
            var p38 = new KitPitch { Pitch = 38, Name = "SnareCenter", DisplayOrder = 1 };
            var p40 = new KitPitch { Pitch = 40, Name = "SnareCenter", DisplayOrder = 2 };
            var p36 = new KitPitch { Pitch = 36, Name = "Kick", DisplayOrder = 3 };
            kit.Pitches.Add(p38);
            kit.Pitches.Add(p40);
            kit.Pitches.Add(p36);
            plugin.Kits.Add(kit);
            map.Plugins.Add(plugin);

            using var searchVm = new SearchArticulationViewModel(map) { FilterArticulationName = string.Empty };
            var owner = new Window { Width = 800, Height = 600 };
            owner.Show();

            var windowService = new SingleOwnerWindowService(owner, searchVm);
            var dialog = new ConfigurableDialog { ConfirmResult = confirmBulkApply };
            var settings = new SettingService(null!, null!);
            using var panelVm = new KitPitchesPanelViewModel(map, dialog, windowService, new UndoManager(), settings, new StubMidiService(), kit, sameKit: false);

            var task = panelVm.SearchArticulationCommand.ExecuteAsync(p38);
            var searchWindow = Assert.IsType<SearchArticulation>(Assert.Single(owner.OwnedWindows));
            try
            {
                Dispatcher.UIThread.RunJobs();
                searchWindow.UpdateLayout();

                var filterBox = Assert.Single(searchWindow.GetVisualDescendants().OfType<TextBox>());
                var grid = Assert.Single(searchWindow.GetVisualDescendants().OfType<DataGrid>());

                filterBox.Focus();
                Dispatcher.UIThread.RunJobs();
                searchWindow.KeyTextInput("Snare");
                Dispatcher.UIThread.RunJobs();
                searchWindow.UpdateLayout();

                Assert.Single(searchVm.Articulations.OfType<Articulation>());

                var confirmBtn = Assert.Single(
                    grid.GetVisualDescendants().OfType<Button>(),
                    b => ReferenceEquals(b.CommandParameter, snareHit));
                var center = confirmBtn.TranslatePoint(new Point(confirmBtn.Bounds.Width / 2, confirmBtn.Bounds.Height / 2), searchWindow)!.Value;
                searchWindow.MouseDown(center, MouseButton.Left, RawInputModifiers.None);
                searchWindow.MouseUp(center, MouseButton.Left, RawInputModifiers.None);

                await task.WaitAsync(TimeSpan.FromSeconds(3));

                Assert.Equal(1, dialog.ConfirmCalls);
                Assert.Equal(snareHit.ID, p38.ArticulationID);
                Assert.Equal(confirmBulkApply ? snareHit.ID : 0, p40.ArticulationID);
                Assert.Equal(0, p36.ArticulationID);
            }
            finally
            {
                searchVm.FilterArticulationName = string.Empty;
                if (searchWindow.IsVisible)
                {
                    searchWindow.Close();
                }

                owner.Close();
            }
        }, CancellationToken.None);
    }

    [Fact]
    public async Task Rt04_5_ClearArticulationAndCancelSearch_RespectConfirmationAndPreserveOnCancel()
    {
        var map = new MapData();
        var part = new Part { ID = 1, Name = "Kick", DisplayOrder = 1 };
        var a1 = new Articulation { ID = 5, Name = "Kick", DisplayOrder = 1 };
        part.Articulations.Add(a1);
        map.Parts.Add(part);

        var kit = new Kit { ID = 1, Name = "K1", DisplayOrder = 1 };
        var p36 = new KitPitch { Pitch = 36, Name = "Kick", ArticulationID = 5, DisplayOrder = 1 };
        kit.Pitches.Add(p36);
        map.Plugins.Add(new Plugin { ID = 1, Name = "P1", DisplayOrder = 1, Kits = { kit } });

        var dialog = new ConfigurableDialog { ConfirmResult = false };
        var cancelWindowService = new CallbackNullWindowService();
        using var panelVm = new KitPitchesPanelViewModel(map, dialog, cancelWindowService, new UndoManager(), new SettingService(null!, null!), new StubMidiService(), kit, sameKit: false);

        // Search cancelled -> ArticulationID unchanged
        await panelVm.SearchArticulationCommand.ExecuteAsync(p36);
        Assert.Equal(5, p36.ArticulationID);

        // ClearArticulation cancelled -> ArticulationID unchanged
        await panelVm.ClearArticulationCommand.ExecuteAsync(p36);
        Assert.Equal(5, p36.ArticulationID);

        // ClearArticulation confirmed -> ArticulationID reset to 0
        dialog.ConfirmResult = true;
        await panelVm.ClearArticulationCommand.ExecuteAsync(p36);
        Assert.Equal(0, p36.ArticulationID);
    }

    [Fact]
    public async Task Rt04_8_ShellWindow_CtrlZAndCtrlY_UndoRedoPitchEditAndExcludeDisplayOrder()
    {
        await HeadlessTestSession.Instance.Value.Dispatch(() =>
        {
            var map = new MapData();
            var kit = new Kit { ID = 1, Name = "K1", DisplayOrder = 1 };
            var p36 = new KitPitch { Pitch = 36, Name = "KickOrig", DisplayOrder = 1 };
            var p38 = new KitPitch { Pitch = 38, Name = "SnareOrig", DisplayOrder = 2 };
            kit.Pitches.Add(p36);
            kit.Pitches.Add(p38);
            map.Plugins.Add(new Plugin { ID = 1, Name = "P1", DisplayOrder = 1, Kits = { kit } });

            var undo = new UndoManager();
            var settings = new SettingService(null!, null!);
            var dialog = new ConfigurableDialog();

            using var panelVm = new KitPitchesPanelViewModel(map, dialog, CreateNoOp<IWindowService>(), undo, settings, new StubMidiService(), kit, sameKit: false);
            using var shellVm = new ShellViewModel(new StubNavigationService(), dialog, CreateNoOp<IWindowService>(), settings, map, undo);
            var window = new ShellWindow(shellVm);
            window.Show();
            try
            {
                Dispatcher.UIThread.RunJobs();

                // Select pitch so UndoManager is registered on p36
                panelVm.SelectedPitch = p36;
                p36.Name = "KickEdited";

                // Move p36 down -> DisplayOrder changes, MUST NOT be registered in Undo stack
                panelVm.MoveDownCommand.Execute(null);
                Assert.Equal(2, p36.DisplayOrder);

                // Press real Ctrl+Z on ShellWindow -> undoes Name edit, does NOT revert DisplayOrder
                window.KeyPressQwerty(PhysicalKey.Z, RawInputModifiers.Control);
                Dispatcher.UIThread.RunJobs();
                Assert.Equal("KickOrig", p36.Name);
                Assert.Equal(2, p36.DisplayOrder);

                // Press real Ctrl+Y on ShellWindow -> redoes Name edit
                window.KeyPressQwerty(PhysicalKey.Y, RawInputModifiers.Control);
                Dispatcher.UIThread.RunJobs();
                Assert.Equal("KickEdited", p36.Name);
                Assert.Equal(2, p36.DisplayOrder);
            }
            finally
            {
                window.Close();
            }
        }, CancellationToken.None);
    }

    [Fact]
    public async Task Rt04_9_KitPitchesPanel_DeleteKeyClearsFieldsWhileKeeping128Rows()
    {
        await HeadlessTestSession.Instance.Value.Dispatch(() =>
        {
            var map = new MapData();
            var kit = new Kit { ID = 1, Name = "K1", DisplayOrder = 1 };
            foreach (int p in Enumerable.Range(0, 128))
            {
                kit.Pitches.Add(new KitPitch { Pitch = p, DisplayOrder = p + 1 });
            }

            var p42 = kit.Pitches.Single(p => p.Pitch == 42);
            p42.Name = "ClosedHH";
            p42.ArticulationID = 7;
            p42.Separator = DrumSeparator.Separate;
            map.Plugins.Add(new Plugin { ID = 1, Name = "P1", DisplayOrder = 1, Kits = { kit } });

            var dialog = new ConfigurableDialog { ConfirmResult = false };
            using var panelVm = new KitPitchesPanelViewModel(map, dialog, CreateNoOp<IWindowService>(), new UndoManager(), new SettingService(null!, null!), new StubMidiService(), kit, sameKit: false);
            var panel = new KitPitchesPanel { DataContext = panelVm };
            var host = new Window { Width = 1000, Height = 700, Content = panel };
            host.Show();
            try
            {
                Dispatcher.UIThread.RunJobs();
                host.UpdateLayout();

                var grid = Assert.Single(panel.GetVisualDescendants().OfType<DataGrid>());
                grid.SelectedItem = p42;
                Dispatcher.UIThread.RunJobs();

                // Delete key with Confirm=false -> preserved
                grid.RaiseEvent(new KeyEventArgs { RoutedEvent = InputElement.KeyDownEvent, Key = Key.Delete });
                Dispatcher.UIThread.RunJobs();
                Assert.Equal("ClosedHH", p42.Name);
                Assert.Equal(7, p42.ArticulationID);
                Assert.Equal(DrumSeparator.Separate, p42.Separator);

                // Delete key with Confirm=true -> cleared while 128 rows remain
                dialog.ConfirmResult = true;
                grid.RaiseEvent(new KeyEventArgs { RoutedEvent = InputElement.KeyDownEvent, Key = Key.Delete });
                Dispatcher.UIThread.RunJobs();

                Assert.Equal(128, kit.Pitches.Count);
                Assert.Null(p42.Name);
                Assert.Equal(0, p42.ArticulationID);
                Assert.Equal(DrumSeparator.None, p42.Separator);
            }
            finally
            {
                host.Content = null;
                host.Close();
            }
        }, CancellationToken.None);
    }

    [Fact]
    public async Task Rt04_10_DeleteKitAndDeletePlugin_RespectConfirmationDialog()
    {
        var map = new MapData();
        var plugin = new Plugin { ID = 1, Name = "TestPlugin", DisplayOrder = 1 };
        var kit1 = new Kit { ID = 1, Name = "TestKit1", DisplayOrder = 1 };
        var kit2 = new Kit { ID = 2, Name = "TestKit2", DisplayOrder = 2 };
        plugin.Kits.Add(kit1);
        plugin.Kits.Add(kit2);
        map.Plugins.Add(plugin);

        var undo = new UndoManager();
        var settings = new SettingService(null!, null!);
        var dialog = new ConfigurableDialog { ConfirmResult = false };
        var midi = new StubMidiService();
        var pitchFactory = new KitPitchesPanelFactory(map, dialog, CreateNoOp<IWindowService>(), undo, settings, midi);
        var kitFactory = new KitPanelFactory(map, dialog, undo, settings, midi, pitchFactory);

        using var pluginVm = new PluginViewModel(map, dialog, undo, kitFactory);
        pluginVm.SelectedPlugin = plugin;
        var kitVm = pluginVm.ContentViewModel;
        kitVm.SelectedKit = kit2;

        // Kit delete cancelled
        await kitVm.DeleteSelectedKitsCommand.ExecuteAsync(null);
        Assert.Equal(2, plugin.Kits.Count);

        // Kit delete confirmed
        dialog.ConfirmResult = true;
        await kitVm.DeleteSelectedKitsCommand.ExecuteAsync(null);
        Assert.Single(plugin.Kits);
        Assert.DoesNotContain(plugin.Kits, k => k.Name == "TestKit2");

        // Plugin delete cancelled
        dialog.ConfirmResult = false;
        await pluginVm.DeleteSelectedPluginsCommand.ExecuteAsync(null);
        Assert.Single(map.Plugins);

        // Plugin delete confirmed
        dialog.ConfirmResult = true;
        await pluginVm.DeleteSelectedPluginsCommand.ExecuteAsync(null);
        Assert.Empty(map.Plugins);
    }

    [Fact]
    public async Task Rt04_11_ShellViewModel_NewAndOpen_ClearUndoRedoHistory()
    {
        var tempDir = Path.Combine(Path.GetTempPath(), $"qbdrummap-rt0411-{Guid.NewGuid():N}");
        Directory.CreateDirectory(tempDir);
        try
        {
            await HeadlessTestSession.Instance.Value.Dispatch(async () =>
            {
                var qbdPath = Path.Combine(tempDir, "sample.qbd");
                var seedMap = new MapData();
                seedMap.Plugins.Add(new Plugin { ID = 1, Name = "SeedPlugin", DisplayOrder = 1 });
                Assert.True(await seedMap.SaveAsync(qbdPath));

                var map = new MapData();
                var p = new Plugin { ID = 1, Name = "OrigPlugin", DisplayOrder = 1 };
                map.Plugins.Add(p);

                var undo = new UndoManager();
                p.RegisterUndoManager(undo);
                p.Name = "EditedPlugin";
                Assert.True(undo.CanUndo);

                var dialog = new ConfigurableDialog
                {
                    ThreeButtonResult = ThreeButtonDialogResult.Second, // Don't Save
                    OpenFileResult = qbdPath
                };
                var settings = new SettingService(null!, null!);
                using var shellVm = new ShellViewModel(new StubNavigationService(), dialog, CreateNoOp<IWindowService>(), settings, map, undo);

                // File > New clears Undo/Redo stack
                await shellVm.NewFileCommand.ExecuteAsync(null);
                Assert.False(undo.CanUndo);
                Assert.False(undo.CanRedo);
                shellVm.UndoCommand.Execute(null);
                Assert.Empty(map.Plugins);

                // Edit again, then File > Open clears Undo/Redo stack
                var p2 = new Plugin { ID = 1, Name = "BeforeOpen", DisplayOrder = 1 };
                map.Plugins.Add(p2);
                p2.RegisterUndoManager(undo);
                p2.Name = "BeforeOpenEdited";
                Assert.True(undo.CanUndo);

                await shellVm.OpenFileCommand.ExecuteAsync(null);
                Assert.False(undo.CanUndo);
                Assert.False(undo.CanRedo);
                Assert.Equal("SeedPlugin", Assert.Single(map.Plugins).Name);
            }, TestContext.Current.CancellationToken);
        }
        finally
        {
            if (Directory.Exists(tempDir))
            {
                Directory.Delete(tempDir, recursive: true);
            }
        }
    }

    #endregion

    #region Helpers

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

    private sealed class SingleOwnerWindowService(Window defaultOwner, SearchArticulationViewModel searchVm) : IWindowService
    {
        private readonly WindowService _inner = new(new SearchVmProvider(searchVm));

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

        private sealed class SearchVmProvider(SearchArticulationViewModel vm) : IServiceProvider
        {
            public object? GetService(Type serviceType) => serviceType == typeof(SearchArticulationViewModel) ? vm : null;
        }
    }

    private sealed class CallbackNullWindowService : IWindowService
    {
        public Task ShowWindowAsync<TWindow, TViewModel>(object? parameter = null, Window? owner = null)
            where TWindow : Window, new()
            where TViewModel : class
            => Task.CompletedTask;

        public Task ShowWindowWithCallbackAsync<TWindow, TViewModel, TResult>(
            object? parameter = null,
            Window? owner = null,
            Action<TResult?>? resultCallback = null)
            where TWindow : Window, new()
            where TViewModel : class
        {
            resultCallback?.Invoke(default);
            return Task.CompletedTask;
        }

        public void CloseWindow(Window window)
        {
        }
    }

    private sealed class ConfigurableDialog : IDialogService
    {
        public bool ConfirmResult { get; set; } = true;
        public int ConfirmCalls { get; private set; }
        public string? OpenFileResult { get; set; }
        public ThreeButtonDialogResult ThreeButtonResult { get; set; } = ThreeButtonDialogResult.Third;

        public Task<string?> ShowOpenFileDialog(string? title, string? filter = "", string? path = "") => Task.FromResult(OpenFileResult);
        public Task<string?> ShowSaveFileDialog(string? title, string? filter = "", string? path = "", string? suggestedFileName = "") => Task.FromResult<string?>(null);
        public Task<string?> ShowSelectFolderDialog(string? title, string? path = "") => Task.FromResult<string?>(null);
        public Task<bool?> ShowGenericDialogAsync(GenericDialogOptions options) => Task.FromResult<bool?>(true);
        public Task<ThreeButtonDialogResult> ShowThreeButtonDialogAsync(ThreeButtonDialogOptions options) => Task.FromResult(ThreeButtonResult);
        public Task ShowInformationAsync(string message, string? title = null) => Task.CompletedTask;
        public Task ShowAlertAsync(string message, string? title = null) => Task.CompletedTask;
        public Task ShowErrorAsync(string message, string? title = null) => Task.CompletedTask;
        public Task<bool?> ShowWarningAsync(string message, string? title = null) => Task.FromResult<bool?>(true);
        public Task<bool?> ShowConfirmAsync(string message, string? title = null)
        {
            ConfirmCalls++;
            return Task.FromResult<bool?>(ConfirmResult);
        }
    }

    private sealed class StubNavigationService : INavigationService
    {
        public event EventHandler<string>? Navigated { add { } remove { } }
        public void Initialize(Panel enabledHost, ContentControl disabledHost) { }
        public void UnsubscribeNavigation() { }
        public bool NavigateTo(string pageKey, object? parameter = null) => true;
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
