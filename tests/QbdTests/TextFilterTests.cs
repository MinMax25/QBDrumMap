using System.Reflection;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Headless;
using Avalonia.Input;
using Avalonia.VisualTree;
using libQBAvalonia.Controls;
using libQBAvalonia.UndoRedo;
using QBDrumMap.Class.MapModels;
using QBDrumMap.Contracts.Services;
using QBDrumMap.Services;
using QBDrumMap.ViewModels;
using QBDrumMap.ViewModels.Controls;
using QBDrumMap.Views.Controls;
using Xunit;

namespace UnitTest;

public sealed class TextFilterTests
{
    [Theory]
    [InlineData("snare rimshot", "RIM", true)]
    [InlineData("snare rimshot", "*SHOT", true)]
    [InlineData("snare rimshot", "*RIM", false)]
    [InlineData("snare rimshot", "SNARE*", true)]
    [InlineData("snare rimshot", "RIM*", false)]
    [InlineData("snare rimshot", "*RiM*", true)]
    [InlineData("snare rimshot", "sn*SHOT", true)]
    [InlineData("snare rimshot", "na*rim", false)]
    [InlineData("snare rimshot", "SN**ri*ot", true)]
    [InlineData("snare rimshot", "*", true)]
    [InlineData("snare rimshot", null, true)]
    [InlineData("snare rimshot", "", true)]
    [InlineData("snare rimshot", " \t", true)]
    [InlineData("İ", "i", false)]
    [InlineData("I", "i*", true)]
    [InlineData("a+b[1]", "a+*[1]", true)]
    [InlineData("a\nb", "a*b", false)]
    [InlineData("ab\n", "a*b", true)]
    public async Task ArticulationsUseTheSameTextFilter(string name, string? query, bool matches)
    {
        await HeadlessTestSession.Instance.Value.Dispatch(() =>
        {
            var map = new MapData();
            var part = new Part { ID = 1, Name = "Part" };
            part.Articulations.Add(new Articulation { ID = 1, Name = name });
            map.Parts.Add(part);
            using var vm = new SearchArticulationViewModel(map);
            try
            {
                vm.FilterArticulationName = query!;
                Assert.Equal(matches ? 1 : 0, vm.Articulations.Cast<Articulation>().Count());
                Assert.Null(vm.GetResult());
            }
            finally
            {
                vm.FilterArticulationName = string.Empty;
            }
        }, CancellationToken.None);
    }

    [Fact]
    public async Task PitchFiltersUseAndAndTheClearButtonRestoresRowsAndMoveAvailability()
    {
        await HeadlessTestSession.Instance.Value.Dispatch(() =>
        {
            var map = new MapData();
            var part = new Part { ID = 1, Name = "Part" };
            part.Articulations.Add(new Articulation { ID = 1, Name = "Snare Hit" });
            part.Articulations.Add(new Articulation { ID = 2, Name = "Kick Hit" });
            map.Parts.Add(part);
            var kit = new Kit { ID = 1, Name = "Kit" };
            kit.Pitches.Add(new KitPitch { Pitch = 0, DisplayOrder = 1, Name = "Rim Main", ArticulationID = 1 });
            kit.Pitches.Add(new KitPitch { Pitch = 1, DisplayOrder = 2, Name = "Other", ArticulationID = 1 });
            kit.Pitches.Add(new KitPitch { Pitch = 2, DisplayOrder = 3, Name = "Rim Aux", ArticulationID = 2 });
            kit.Pitches.Add(new KitPitch { Pitch = 3, DisplayOrder = 4, Name = "Rim Unassigned" });
            var plugin = new Plugin { ID = 1, Name = "Plugin" };
            plugin.Kits.Add(kit);
            map.Plugins.Add(plugin);
            TestSupport.MarkSaved(map);
            Assert.False(map.IsModified());

            var undo = new UndoManager();
            var history = new Articulation { Name = "Before" };
            undo.RegisterPropertyChange(() => history.Name, "Before", "After");
            undo.Undo();
            Assert.False(undo.CanUndo);
            Assert.True(undo.CanRedo);

            var midi = DispatchProxy.Create<IMidiService, UnsavedConfirmationTests.DefaultProxy>();
            using var vm = new KitPitchesPanelViewModel(map, null!, null!, undo, new SettingService(null!, null!), midi, kit, false);
            var panel = new KitPitchesPanel { DataContext = vm };
            var window = new Window { Content = panel, Width = 1000, Height = 800 };
            window.Show();
            try
            {
                var status = Assert.Single(panel.GetVisualDescendants().OfType<DataGridStatusBar>());
                Assert.NotNull(status.Counts);
                Assert.False(status.Counts.IsFiltered);
                vm.FilterName = "*";
                Assert.True(status.Counts.IsFiltered);
                Assert.Equal(4, status.Counts.VisibleCount);

                vm.FilterName = "rIm";
                vm.FilterArticulation = "SNARE";
                Assert.Equal(new[] { 0 }, Pitches(vm));
                Assert.Equal(1, status.Counts.VisibleCount);
                Assert.Equal(4, status.Counts.TotalCount);
                Assert.False(vm.IsCommandEnabled);

                vm.FilterArticulation = "*";
                Assert.Equal(new[] { 0, 2 }, Pitches(vm));
                vm.FilterArticulation = " \t";
                Assert.Equal(new[] { 0, 2, 3 }, Pitches(vm));
                vm.IsSorted = true;
                vm.FilterArticulation = null!;
                window.UpdateLayout();

                // 入力欄のバインド先は公開APIで取得できないため、書き込みが FilterName へ届く欄を選んで値を戻す
                bool WritesToFilterName(TextBox box)
                {
                    var original = box.Text;
                    var marker = Guid.NewGuid().ToString("N");
                    box.SetCurrentValue(TextBox.TextProperty, marker);
                    var matched = vm.FilterName == marker;
                    box.SetCurrentValue(TextBox.TextProperty, original);
                    return matched;
                }
                var filterBoxes = panel.GetVisualDescendants().OfType<TextBox>()
                    .Where(box => box.Classes.Contains("qb-clear-text")).ToArray();
                var input = Assert.Single(filterBoxes, WritesToFilterName);
                Assert.Equal("rIm", vm.FilterName);
                var clear = Assert.Single(input.GetVisualDescendants().OfType<Button>(), button => button.Name == "QbClearTextButton");
                var point = clear.TranslatePoint(new Point(clear.Bounds.Width / 2, clear.Bounds.Height / 2), window)!.Value;
                window.MouseDown(point, MouseButton.Left, RawInputModifiers.None);
                window.MouseUp(point, MouseButton.Left, RawInputModifiers.None);
                Assert.Equal(string.Empty, vm.FilterName);
                Assert.Equal(new[] { 0, 1, 2, 3 }, Pitches(vm));
                Assert.False(status.Counts.IsFiltered);
                Assert.Equal(4, status.Counts.VisibleCount);
                Assert.False(vm.IsCommandEnabled);

                vm.IsSorted = false;
                Assert.True(vm.IsCommandEnabled);
                vm.FilterName = "   ";
                Assert.True(vm.IsCommandEnabled);
                Assert.Equal(new[] { 0, 1, 2, 3 }, Pitches(vm));
                Assert.False(map.IsModified());
                Assert.False(undo.CanUndo);
                Assert.True(undo.CanRedo);
            }
            finally
            {
                panel.DataContext = null;
                window.Content = null;
                window.Close();
            }
        }, CancellationToken.None);
    }

    private static int[] Pitches(KitPitchesPanelViewModel vm) =>
        vm.PitchesView.Cast<KitPitch>().Select(pitch => pitch.Pitch).ToArray();
}
