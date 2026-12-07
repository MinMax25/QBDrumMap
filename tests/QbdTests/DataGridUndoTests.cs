using Avalonia.Controls;
using Avalonia.Threading;
using Avalonia.VisualTree;
using libQBAvalonia.UndoRedo;
using QBDrumMap.Class.MapModels;
using QBDrumMap.Services;
using QBDrumMap.ViewModels;
using QBDrumMap.ViewModels.Controls;
using QBDrumMap.Views;
using Xunit;
using DrumSeparator = QBDrumMap.Class.MapModels.Separator;

namespace UnitTest;

public sealed class DataGridUndoTests
{
    [Fact]
    public async Task PartsDataGrid_MultiCharEdit_CommitsAsSingleUndoRedoStepWithTrim()
    {
        await HeadlessTestSession.Instance.Value.Dispatch(() =>
        {
            var map = new MapData();
            var part = new Part { ID = 1, Name = "Kick", DisplayOrder = 1 };
            map.Parts.Add(part);
            TestSupport.MarkSaved(map);

            var undo = new UndoManager();
            var settings = new SettingService(null!, null!);
            var factory = new PartPanelFactory(map, null!, null!, undo, settings);
            using var vm = new PartsViewModel(map, null!, undo, factory);
            var page = new PartsPage(vm);
            var window = new Window { Width = 1000, Height = 700, Content = page };
            window.Show();
            try
            {
                Dispatcher.UIThread.RunJobs();
                window.UpdateLayout();

                var grid = page.FindControl<DataGrid>("PartsDataGrid")!;
                var nameColumn = grid.Columns.OfType<DataGridTextColumn>().Single();
                grid.SelectedItem = part;
                grid.CurrentColumn = nameColumn;
                Dispatcher.UIThread.RunJobs();
                window.UpdateLayout();

                var cell = grid.GetVisualDescendants().OfType<DataGridCell>().Last();
                cell.Focus();
                Dispatcher.UIThread.RunJobs();

                Assert.True(grid.BeginEdit());
                Dispatcher.UIThread.RunJobs();

                var editor = Assert.Single(grid.GetVisualDescendants().OfType<TextBox>());
                editor.Text = "  S";
                Dispatcher.UIThread.RunJobs();
                editor.Text = "  Sn";
                Dispatcher.UIThread.RunJobs();
                editor.Text = "  Snare  ";
                Dispatcher.UIThread.RunJobs();

                // UpdateSourceTrigger=LostFocus: still uncommitted while editing
                Assert.Equal("Kick", part.Name);
                Assert.False(undo.CanUndo);
                Assert.False(map.IsModified());

                Assert.True(grid.CommitEdit(DataGridEditingUnit.Row, exitEditingMode: true));
                Dispatcher.UIThread.RunJobs();

                // Trimmed value committed once
                Assert.Equal("Snare", part.Name);
                Assert.True(map.IsModified());
                Assert.True(undo.CanUndo);

                // Single Undo reverts all characters back to original
                undo.Undo();
                Assert.Equal("Kick", part.Name);
                Assert.False(undo.CanUndo);
                Assert.False(map.IsModified());

                // Single Redo restores the full edited value
                undo.Redo();
                Assert.Equal("Snare", part.Name);
                Assert.True(map.IsModified());
            }
            finally
            {
                window.Content = null;
                window.Close();
            }
        }, TestContext.Current.CancellationToken);
    }

    [Fact]
    public async Task PartsDataGrid_CancelEditAndNoOpCommit_DoNotAddUndoHistory()
    {
        await HeadlessTestSession.Instance.Value.Dispatch(() =>
        {
            var map = new MapData();
            var part = new Part { ID = 1, Name = "Kick", DisplayOrder = 1 };
            map.Parts.Add(part);
            TestSupport.MarkSaved(map);

            var undo = new UndoManager();
            var settings = new SettingService(null!, null!);
            var factory = new PartPanelFactory(map, null!, null!, undo, settings);
            using var vm = new PartsViewModel(map, null!, undo, factory);
            var page = new PartsPage(vm);
            var window = new Window { Width = 1000, Height = 700, Content = page };
            window.Show();
            try
            {
                Dispatcher.UIThread.RunJobs();
                window.UpdateLayout();

                var grid = page.FindControl<DataGrid>("PartsDataGrid")!;
                var nameColumn = grid.Columns.OfType<DataGridTextColumn>().Single();
                grid.SelectedItem = part;
                grid.CurrentColumn = nameColumn;
                Dispatcher.UIThread.RunJobs();
                window.UpdateLayout();

                var cell = grid.GetVisualDescendants().OfType<DataGridCell>().Last();
                cell.Focus();
                Dispatcher.UIThread.RunJobs();

                // Edit then cancel (Esc equivalent)
                Assert.True(grid.BeginEdit());
                Dispatcher.UIThread.RunJobs();
                var editor = Assert.Single(grid.GetVisualDescendants().OfType<TextBox>());
                editor.Text = "Temporary";
                Dispatcher.UIThread.RunJobs();
                Assert.True(grid.CancelEdit(DataGridEditingUnit.Row));
                Dispatcher.UIThread.RunJobs();

                Assert.Equal("Kick", part.Name);
                Assert.False(undo.CanUndo);
                Assert.False(map.IsModified());

                // Begin edit then commit without change
                Assert.True(grid.BeginEdit());
                Dispatcher.UIThread.RunJobs();
                Assert.True(grid.CommitEdit(DataGridEditingUnit.Row, exitEditingMode: true));
                Dispatcher.UIThread.RunJobs();

                Assert.Equal("Kick", part.Name);
                Assert.False(undo.CanUndo);
                Assert.False(map.IsModified());
            }
            finally
            {
                window.Content = null;
                window.Close();
            }
        }, TestContext.Current.CancellationToken);
    }

    [Fact]
    public void KitPitch_ClearName_PreservesCompositeUndoRedoWithArticulationAndSeparator()
    {
        var undo = new UndoManager();
        var pitch = new KitPitch
        {
            Pitch = 38,
            Name = "Snare",
            ArticulationID = 10,
            Separator = DrumSeparator.Separate,
            DisplayOrder = 1
        };
        pitch.RegisterUndoManager(undo);

        pitch.Name = string.Empty;
        Assert.Equal(string.Empty, pitch.Name);
        Assert.Equal(0, pitch.ArticulationID);
        Assert.Equal(DrumSeparator.None, pitch.Separator);

        undo.Undo();
        Assert.Equal("Snare", pitch.Name);
        Assert.Equal(10, pitch.ArticulationID);
        Assert.Equal(DrumSeparator.Separate, pitch.Separator);

        undo.Redo();
        Assert.Equal(string.Empty, pitch.Name);
        Assert.Equal(0, pitch.ArticulationID);
        Assert.Equal(DrumSeparator.None, pitch.Separator);
    }
}
