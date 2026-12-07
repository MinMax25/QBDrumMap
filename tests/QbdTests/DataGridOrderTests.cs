using libQBAvalonia.Behaviors;
using System.Collections.ObjectModel;
using System.Reflection;
using Avalonia;
using Avalonia.Collections;
using Avalonia.Controls;
using Avalonia.Data;
using Avalonia.Headless;
using Avalonia.Input;
using Avalonia.Threading;
using Avalonia.VisualTree;
using Avalonia.Xaml.Interactivity;
using CommunityToolkit.Mvvm.ComponentModel;
using libQBAvalonia.UndoRedo;
using QBDrumMap.Behaviors;
using QBDrumMap.Class.MapModels;
using QBDrumMap.Contracts.Services;
using QBDrumMap.Services;
using QBDrumMap.ViewModels;
using QBDrumMap.ViewModels.Controls;
using QBDrumMap.Views.Controls;
using Xunit;

namespace UnitTest;

public class DataGridOrderTests
{
    [Fact]
    public async Task PitchHeaderClicksCycleAndRestoreDisplayOrder()
    {
        await HeadlessTestSession.Instance.Value.Dispatch(() =>
        {
            var map = new MapData();
            var undo = new UndoManager();
            var settings = new SettingService(null!, null!);
            var midi = DispatchProxy.Create<IMidiService, UnsavedConfirmationTests.DefaultProxy>();
            var kit = new Kit();
            var first = new KitPitch { Pitch = 0, Name = "Z", DisplayOrder = 2 };
            var second = new KitPitch { Pitch = 1, Name = "A", DisplayOrder = 1 };
            kit.Pitches.Add(first);
            kit.Pitches.Add(second);
            var plugin = new Plugin();
            plugin.Kits.Add(kit);
            map.Plugins.Add(plugin);
            TestSupport.MarkSaved(map);
            using var vm = new KitPitchesPanelViewModel(map, null!, null!, undo, settings, midi, kit, false);
            var panel = new KitPitchesPanel { DataContext = vm };
            var window = new Window { Width = 900, Height = 600, Content = panel };
            window.Show();
            try
            {
                Dispatcher.UIThread.RunJobs();
                window.UpdateLayout();
                var grid = Assert.Single(panel.GetVisualDescendants().OfType<DataGrid>());
                var headers = grid.GetVisualDescendants().OfType<DataGridColumnHeader>().ToArray();
                DataGridColumnHeader HeaderOf(string path) => Assert.Single(headers, header =>
                    DataGridColumn.GetColumnContainingElement(header) is DataGridBoundColumn { Binding: ReflectionBinding binding }
                    && binding.Path == path);
                var pitchHeader = HeaderOf(nameof(KitPitch.Pitch));
                var nameHeader = HeaderOf(nameof(KitPitch.Name));
                grid.SelectedItems.Add(first);
                void Click(DataGridColumnHeader header)
                {
                    var point = header.TranslatePoint(new Avalonia.Point(header.Bounds.Width / 2, header.Bounds.Height / 2), window)!.Value;
                    window.MouseDown(point, MouseButton.Left, RawInputModifiers.None);
                    window.MouseUp(point, MouseButton.Left, RawInputModifiers.None);
                    Dispatcher.UIThread.RunJobs();
                }

                Assert.Equal(new[] { second, first }, vm.PitchesView.Cast<KitPitch>());
                Click(pitchHeader);
                Assert.True(vm.IsSorted); Assert.False(vm.IsCommandEnabled);
                Assert.Contains(":sortascending", pitchHeader.Classes);
                Assert.Equal(new[] { first, second }, vm.PitchesView.Cast<KitPitch>());
                Click(pitchHeader);
                Assert.Contains(":sortdescending", pitchHeader.Classes);
                Assert.Equal(new[] { second, first }, vm.PitchesView.Cast<KitPitch>());
                Click(pitchHeader);
                Assert.False(vm.IsSorted); Assert.True(vm.IsCommandEnabled);
                Assert.DoesNotContain(":sortascending", pitchHeader.Classes);
                Assert.DoesNotContain(":sortdescending", pitchHeader.Classes);
                Assert.Equal(new[] { second, first }, vm.PitchesView.Cast<KitPitch>());
                Assert.Equal(nameof(KitPitch.DisplayOrder), Assert.Single(vm.PitchesView.SortDescriptions).PropertyPath);
                Click(pitchHeader);
                Assert.Contains(":sortascending", pitchHeader.Classes);
                Click(nameHeader);
                Assert.DoesNotContain(":sortascending", pitchHeader.Classes);
                Assert.Contains(":sortascending", nameHeader.Classes);
                Assert.Equal(new[] { second, first }, vm.PitchesView.Cast<KitPitch>());
                Assert.Contains(first, grid.SelectedItems.Cast<KitPitch>());
                Assert.Equal(2, first.DisplayOrder); Assert.Equal(1, second.DisplayOrder);
                Assert.False(map.IsModified()); Assert.False(undo.CanUndo);
                vm.FilterName = "Z";
                Assert.Equal(new[] { first }, vm.PitchesView.Cast<KitPitch>());
                Click(nameHeader);
                Click(nameHeader);
                Assert.False(vm.IsSorted);
                Assert.False(vm.IsCommandEnabled);
                Assert.Equal(new[] { first }, vm.PitchesView.Cast<KitPitch>());
                vm.FilterName = "";
                Assert.True(vm.IsCommandEnabled);
                Assert.Contains(first, grid.SelectedItems.Cast<KitPitch>());
                vm.MoveTopCommand.Execute(null);
                Assert.Equal(new[] { first, second }, vm.PitchesView.Cast<KitPitch>());
            }
            finally
            {
                panel.DataContext = null;
                window.Content = null;
                window.Close();
            }
        }, CancellationToken.None);
    }

    [Fact]
    public void PartsAndPartArticulationsMoveInViewWithoutMovingSource()
    {
        var map = new MapData();
        var a = new Part { ID = 1, Name = "A", DisplayOrder = 1 };
        var b = new Part { ID = 2, Name = "B", DisplayOrder = 2 };
        map.Parts.Add(a); map.Parts.Add(b);
        var undo = new UndoManager();
        var settings = new SettingService(null!, null!);
        var factory = new PartPanelFactory(map, null!, null!, undo, settings);
        using var vm = new PartsViewModel(map, null!, undo, factory);
        vm.SelectedParts.Add(b);
        vm.MoveTopCommand.Execute(null);
        Assert.Equal(new[] { b, a }, vm.PartsView.Cast<Part>());
        Assert.Equal(new[] { a, b }, map.Parts);
        vm.MoveDownCommand.Execute(null); Assert.Equal(new[] { a, b }, vm.PartsView.Cast<Part>());
        vm.MoveUpCommand.Execute(null); Assert.Equal(new[] { b, a }, vm.PartsView.Cast<Part>());
        vm.MoveBottomCommand.Execute(null); Assert.Equal(new[] { a, b }, vm.PartsView.Cast<Part>());
        vm.MoveDownCommand.Execute(null); Assert.Equal(new[] { a, b }, vm.PartsView.Cast<Part>());

        var x = new Articulation { ID = 1, Name = "X", DisplayOrder = 1 };
        var y = new Articulation { ID = 2, Name = "Y", DisplayOrder = 2 };
        a.Articulations.Add(x); a.Articulations.Add(y);
        using var panel = factory.Create(a);
        panel.SelectedArticulations.Add(y);
        panel.MoveTopCommand.Execute(null);
        Assert.Equal(new[] { y, x }, panel.ArticulationsView.Cast<Articulation>());
        Assert.Equal(new[] { x, y }, a.Articulations);
    }

    [Fact]
    public void KitsAndFilteredPitchesKeepTheirOwnOrderAndFilter()
    {
        var map = new MapData(); var undo = new UndoManager();
        var settings = new SettingService(null!, null!);
        var midi = DispatchProxy.Create<IMidiService, UnsavedConfirmationTests.DefaultProxy>();
        var factory = new KitPitchesPanelFactory(map, null!, null!, undo, settings, midi);
        var plugin = new Plugin { Name = "P" };
        var a = new Kit { Name = "A", DisplayOrder = 1 }; var b = new Kit { Name = "B", DisplayOrder = 2 };
        plugin.Kits.Add(a); plugin.Kits.Add(b);
        using var kits = new KitPanelViewModel(map, null!, undo, settings, midi, factory, plugin);
        kits.SelectedKits.Add(b); kits.MoveTopCommand.Execute(null);
        Assert.Equal(new[] { b, a }, kits.KitsView.Cast<Kit>());
        Assert.Equal(new[] { a, b }, plugin.Kits);
        kits.MoveDownCommand.Execute(null); Assert.Equal(new[] { a, b }, kits.KitsView.Cast<Kit>());
        kits.MoveUpCommand.Execute(null); Assert.Equal(new[] { b, a }, kits.KitsView.Cast<Kit>());
        kits.MoveBottomCommand.Execute(null); Assert.Equal(new[] { a, b }, kits.KitsView.Cast<Kit>());

        var x = new KitPitch { Pitch = 0, Name = "Kick", DisplayOrder = 1 };
        var y = new KitPitch { Pitch = 1, Name = "Snare", DisplayOrder = 2 };
        a.Pitches.Add(x); a.Pitches.Add(y);
        using var pitches = factory.Create(a, false);
        pitches.SelectedPitches.Add(y); pitches.MoveTopCommand.Execute(null);
        Assert.Equal(new[] { y, x }, pitches.PitchesView.Cast<KitPitch>());
        Assert.Equal(new[] { x, y }, a.Pitches);
        pitches.MoveDownCommand.Execute(null); Assert.Equal(new[] { x, y }, pitches.PitchesView.Cast<KitPitch>());
        pitches.MoveUpCommand.Execute(null); Assert.Equal(new[] { y, x }, pitches.PitchesView.Cast<KitPitch>());
        pitches.MoveBottomCommand.Execute(null); Assert.Equal(new[] { x, y }, pitches.PitchesView.Cast<KitPitch>());
        pitches.MoveTopCommand.Execute(null);
        pitches.FilterName = "Kick";
        Assert.False(pitches.IsCommandEnabled);
        Assert.Equal(new[] { x }, pitches.PitchesView.Cast<KitPitch>());
        pitches.FilterName = "";
        Assert.True(pitches.IsCommandEnabled);
        Assert.Equal(new[] { y, x }, pitches.PitchesView.Cast<KitPitch>());
        pitches.IsSorted = true; pitches.PitchesView.SortDescriptions.Clear(); pitches.IsSorted = false;
        Assert.Equal(nameof(KitPitch.DisplayOrder), Assert.Single(pitches.PitchesView.SortDescriptions).PropertyPath);
    }

    [Fact]
    public void GlobalArticulationsUseDrumMapOrder()
    {
        var map = new MapData(); var part = new Part { ID = 1, Name = "Part" };
        var a = new Articulation { ID = 1, Name = "A", DisplayOrder = 1, DrumMapOrder = 1 };
        var b = new Articulation { ID = 2, Name = "B", DisplayOrder = 2, DrumMapOrder = 2 };
        part.Articulations.Add(a); part.Articulations.Add(b); map.Parts.Add(part);
        using var vm = new ArticulationsViewModel(map); vm.SelectedArticulations.Add(b); vm.MoveTopCommand.Execute(null);
        Assert.Equal(new[] { b, a }, vm.ArticulationsView.Cast<Articulation>());
        Assert.Equal(new[] { a, b }, part.Articulations);
        Assert.Equal(1, a.DisplayOrder); Assert.Equal(2, b.DisplayOrder);
    }

    [Fact]
    public async Task ReorderedPartsAndKitsSurviveSaveAndReload()
    {
        var path = Path.Combine(Path.GetTempPath(), $"qbd-order-{Guid.NewGuid():N}.qbd");
        try
        {
            var map = new MapData();
            var a = new Part { ID = 1, Name = "A", DisplayOrder = 1 };
            var b = new Part { ID = 2, Name = "B", DisplayOrder = 2 };
            map.Parts.Add(a); map.Parts.Add(b);
            var plugin = new Plugin { ID = 1, Name = "Plugin", DisplayOrder = 1 };
            var first = new Kit { ID = 1, Name = "First", DisplayOrder = 1 };
            var second = new Kit { ID = 2, Name = "Second", DisplayOrder = 2 };
            plugin.Kits.Add(first); plugin.Kits.Add(second); map.Plugins.Add(plugin);
            var partsView = new DataGridCollectionView(map.Parts);
            var kitsView = new DataGridCollectionView(plugin.Kits);
            map.Parts.MoveTop(new ObservableCollection<Part> { b }, x => x.DisplayOrder, partsView.Refresh);
            plugin.Kits.MoveTop(new ObservableCollection<Kit> { second }, x => x.DisplayOrder, kitsView.Refresh);
            Assert.True(await map.SaveAsync(path));
            var loaded = new MapData(); Assert.True(await loaded.LoadAsync(path));
            Assert.Equal(new[] { "B", "A" }, loaded.Parts.OrderBy(x => x.DisplayOrder).Select(x => x.Name));
            Assert.Equal(new[] { "Second", "First" }, loaded.Plugins.Single().Kits.OrderBy(x => x.DisplayOrder).Select(x => x.Name));
        }
        finally
        {
            if (File.Exists(path)) File.Delete(path);
        }
    }

    private sealed class SelectionModel : ObservableObject
    {
        private Part? _selected;
        public ObservableCollection<Part> SelectedRows { get; } = [];
        public Part? Selected { get => _selected; set => SetProperty(ref _selected, value); }
    }

    [Fact]
    public async Task MultipleSelectionSurvivesViewRefreshAndProgrammaticSelection()
    {
        await HeadlessTestSession.Instance.Value.Dispatch(() =>
        {
            var a = new Part { DisplayOrder = 1 }; var b = new Part { DisplayOrder = 2 }; var c = new Part { DisplayOrder = 3 };
            var source = new ObservableCollection<Part> { a, b, c };
            var view = new DataGridCollectionView(source);
            view.SortDescriptions.Add(DataGridSortDescription.FromPath(nameof(Part.DisplayOrder)));
            var model = new SelectionModel();
            var grid = new DataGrid { ItemsSource = view, SelectionMode = DataGridSelectionMode.Extended };
            var behavior = new PluginDataGridBehavior();
            behavior.Bind(DataGridExtendBehavior.SelectedRowsProperty, new Binding(nameof(SelectionModel.SelectedRows)) { Source = model, Mode = BindingMode.TwoWay });
            behavior.Bind(DataGridExtendBehavior.SelectedRowProperty, new Binding(nameof(SelectionModel.Selected)) { Source = model, Mode = BindingMode.TwoWay });
            Interaction.GetBehaviors(grid).Add(behavior);
            var window = new Window { Content = grid }; window.Show(); window.UpdateLayout();
            grid.SelectedItems.Clear(); grid.SelectedItems.Add(a); grid.SelectedItems.Add(b);
            Assert.Equal(new[] { a, b }, model.SelectedRows); Assert.Null(model.Selected);
            source.MoveBottom(model.SelectedRows, x => x.DisplayOrder, view.Refresh);
            Assert.Equal(new[] { a, b }, model.SelectedRows); Assert.Null(model.Selected);
            model.Selected = c;
            Assert.Same(c, grid.SelectedItem); Assert.Equal(new[] { c }, model.SelectedRows);
            window.Close();
        }, CancellationToken.None);
    }
}
