using Avalonia.Controls;
using libQBAvalonia.Controls;
using Avalonia.Headless;
using Avalonia.Media;
using Avalonia.VisualTree;
using libQBAvalonia.UndoRedo;
using QBDrumMap.Class.MapModels;
using QBDrumMap.Class.StudioOne;
using QBDrumMap.Services;
using QBDrumMap.ViewModels.Controls;
using QBDrumMap.Views.Controls;
using Xunit;

namespace UnitTest;

[Collection(nameof(ScoreOptionsUiCollection))]
public sealed class PartColorPickerTests
{
    private static Lazy<HeadlessUnitTestSession> Session => HeadlessTestSession.Instance;

    private static PartPanelViewModel CreateViewModel(Part part, UndoManager? undo = null)
        => new(new MapData(), null!, null!, undo ?? new UndoManager(), new SettingService(null!, null!), part);

    [Theory]
    [InlineData("FF0000FF", 255, 255, 0, 0)]
    [InlineData("80123456", 128, 86, 52, 18)]
    [InlineData("00000000", 0, 0, 0, 0)]
    [InlineData(null, 0, 0, 0, 0)]
    [InlineData("", 0, 0, 0, 0)]
    public async Task ExistingCodeDisplaysWithoutChangingTheModel(string? code, byte a, byte r, byte g, byte b)
    {
        await Session.Value.Dispatch(() =>
        {
            var part = new Part { Color = code! };
            using var vm = CreateViewModel(part);
            var panel = new PartPanel { DataContext = vm };
            var window = new Window { Content = panel, Width = 1000, Height = 800 };
            window.Show();
            window.UpdateLayout();

            var picker = panel.FindControl<FlyoutColorPicker>("PartColorPicker");
            Assert.NotNull(picker);
            Assert.True(picker!.IsAlphaEnabled);
            Assert.True(picker.IsAlphaVisible);
            Assert.Equal(Color.FromArgb(a, r, g, b), picker.Color);
            Assert.Equal(code, part.Color);

            panel.DataContext = null;
            window.Content = null;
            window.Close();
        }, CancellationToken.None);
    }

    [Fact]
    public async Task PickerChangesAndPartSwitchesKeepColorsIndependent()
    {
        await Session.Value.Dispatch(() =>
        {
            var first = new Part { Color = "80123456" };
            var second = new Part { Color = "FF0000FF" };
            var undo = new UndoManager();
            using var firstVm = CreateViewModel(first, undo);
            using var secondVm = CreateViewModel(second);
            var panel = new PartPanel { DataContext = firstVm };
            var window = new Window { Content = panel, Width = 1000, Height = 800 };
            window.Show();
            window.UpdateLayout();
            var picker = panel.FindControl<FlyoutColorPicker>("PartColorPicker")!;

            picker.SetCurrentValue(FlyoutColorPicker.ColorProperty, Color.FromArgb(0x42, 0x11, 0x22, 0x33));
            Assert.Equal("42332211", first.Color);
            panel.DataContext = secondVm;
            window.UpdateLayout();
            Assert.Equal(Color.FromArgb(0xFF, 0xFF, 0, 0), picker.Color);
            Assert.Equal("42332211", first.Color);
            Assert.Equal("FF0000FF", second.Color);
            panel.DataContext = firstVm;
            window.UpdateLayout();
            Assert.Equal(Color.FromArgb(0x42, 0x11, 0x22, 0x33), picker.Color);
            Assert.Equal("FF0000FF", second.Color);

            panel.DataContext = null;
            window.Content = null;
            window.Close();
        }, CancellationToken.None);
    }

    [Fact]
    public async Task PopupChangesAreOneUndoAndNoChangePreservesRedo()
    {
        await Session.Value.Dispatch(() =>
        {
            var part = new Part { Color = "80123456" };
            var undo = new UndoManager();
            using var vm = CreateViewModel(part, undo);
            vm.IsScoreExpanded = true;
            var panel = new PartPanel { DataContext = vm };
            var window = new Window { Content = panel, Width = 1000, Height = 800 };
            window.Show();
            window.UpdateLayout();
            var picker = panel.FindControl<FlyoutColorPicker>("PartColorPicker")!;
            var button = Assert.Single(picker.GetVisualDescendants().OfType<DropDownButton>());
            var flyout = Assert.IsType<Flyout>(button.Flyout);
            var editor = Assert.IsType<ColorView>(flyout.Content);

            undo.Clear();
            flyout.ShowAt(button);
            editor.SetCurrentValue(ColorView.ColorProperty, Color.FromArgb(0x42, 0x11, 0x22, 0x33));
            Assert.Equal("42332211", part.Color);
            Assert.False(undo.CanUndo);
            editor.SetCurrentValue(ColorView.ColorProperty, Color.FromArgb(0x33, 0x44, 0x55, 0x66));
            Assert.Equal("33665544", part.Color);
            Assert.False(undo.CanUndo);
            flyout.Hide();
            Assert.True(undo.CanUndo);
            undo.Undo();
            Assert.Equal("80123456", part.Color);
            Assert.False(undo.CanUndo);
            Assert.True(undo.CanRedo);
            flyout.ShowAt(button);
            flyout.Hide();
            Assert.False(undo.CanUndo);
            Assert.True(undo.CanRedo);
            undo.Redo();
            Assert.Equal("33665544", part.Color);
            Assert.False(undo.CanRedo);

            panel.DataContext = null;
            window.Content = null;
            window.Close();
        }, CancellationToken.None);
    }

    [Fact]
    public async Task ChangingTheDataContextClosesTheOldPartEdit()
    {
        await Session.Value.Dispatch(() =>
        {
            var first = new Part { Color = "80123456" };
            var second = new Part { Color = "FF0000FF" };
            var undo = new UndoManager();
            using var firstVm = CreateViewModel(first, undo);
            using var secondVm = CreateViewModel(second, undo);
            firstVm.IsScoreExpanded = true;
            secondVm.IsScoreExpanded = true;
            var panel = new PartPanel { DataContext = firstVm };
            var window = new Window { Content = panel, Width = 1000, Height = 800 };
            window.Show();
            try
            {
                window.UpdateLayout();
                var picker = panel.FindControl<FlyoutColorPicker>("PartColorPicker")!;
                var button = Assert.Single(picker.GetVisualDescendants().OfType<DropDownButton>());
                var flyout = Assert.IsType<Flyout>(button.Flyout);
                var editor = Assert.IsType<ColorView>(flyout.Content);
                undo.Clear();
                flyout.ShowAt(button);
                editor.SetCurrentValue(ColorView.ColorProperty, Color.FromArgb(0x42, 0x11, 0x22, 0x33));
                Assert.False(undo.CanUndo);

                panel.DataContext = secondVm;
                Assert.False(flyout.IsOpen);
                Assert.Equal("42332211", first.Color);
                Assert.Equal("FF0000FF", second.Color);
                Assert.True(undo.CanUndo);
                undo.Undo();
                Assert.Equal("80123456", first.Color);
                Assert.False(undo.CanUndo);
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
    public void ReturningToOriginalColorCreatesNoUndo()
    {
        var part = new Part { Color = "80123456" };
        var undo = new UndoManager();
        using var vm = CreateViewModel(part, undo);
            vm.IsScoreExpanded = true;
        vm.BeginColorEdit();
        vm.SelectedColor = Color.FromArgb(0x42, 0x11, 0x22, 0x33);
        vm.SelectedColor = Color.FromArgb(0x80, 0x56, 0x34, 0x12);
        vm.EndColorEdit();
        Assert.Equal("80123456", part.Color);
        Assert.False(undo.CanUndo);
    }

    [Fact]
    public void ClearAndUndoRestoreTheExactPreviousCode()
    {
        var map = new MapData();
        var part = new Part { Color = "80123456" };
        var undo = new UndoManager();
        var settings = new SettingService(null!, null!);
        using var vm = new PartPanelViewModel(map, null!, null!, undo, settings, part);

        vm.ClearColorCommand.Execute(null);
        Assert.Equal("00000000", part.Color);
        undo.Undo();
        Assert.Equal("80123456", part.Color);
        undo.Redo();
        Assert.Equal("00000000", part.Color);
    }

    [Fact]
    public async Task ColorAndAlphaSurviveQbdSaveAndReload()
    {
        var path = Path.Combine(Path.GetTempPath(), $"qb-color-{Guid.NewGuid():N}.qbd");
        try
        {
            var map = new MapData();
            map.Parts.Add(new Part { ID = 1, Name = "Part", Color = "42332211", DisplayOrder = 1 });
            Assert.True(await map.SaveAsync(path));
            var loaded = new MapData();
            Assert.True(await loaded.LoadAsync(path));
            Assert.Equal("42332211", Assert.Single(loaded.Parts).Color);
            Assert.Equal(Color.FromArgb(0x42, 0x11, 0x22, 0x33), StudioOneColorConverter.GetStudioOneColor(loaded.Parts[0].Color));
        }
        finally
        {
            if (File.Exists(path))
            {
                File.Delete(path);
            }
        }
    }
}
