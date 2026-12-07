using System.ComponentModel;
using System.Reflection;
using Avalonia.Controls;
using Avalonia.Data;
using Avalonia.Threading;
using libQBAvalonia.DialogServices;
using libQBAvalonia.UndoRedo;
using libQBAvalonia.WindowServices;
using QBDrumMap.Class.MapModels;
using QBDrumMap.Contracts.Services;
using QBDrumMap.ViewModels;
using Xunit;

namespace UnitTest;

public sealed class SaveStateComparisonTests
{
    [Fact]
    public void NewAndInitializedMapData_AreNotModified()
    {
        var map = new MapData();
        Assert.False(map.IsModified());

        map.Parts.Add(new Part { ID = 1, Name = "Kick", DisplayOrder = 1 });
        Assert.True(map.IsModified());

        map.Initialize();
        Assert.False(map.IsModified());
    }

    [Fact]
    public void EditingAndRevertingValuesAcrossAllModels_TogglesModifiedState()
    {
        var map = new MapData();
        var part = new Part { ID = 1, Name = "Snare", DisplayOrder = 1, ScorePitch = 60 };
        var articulation = new Articulation { ID = 1, Name = "Hit", DisplayOrder = 1, DrumMapOrder = 1 };
        part.Articulations.Add(articulation);
        map.Parts.Add(part);

        var plugin = new Plugin { ID = 1, Name = "PluginA", DisplayOrder = 1 };
        var kit = new Kit { ID = 1, Name = "KitA", DisplayOrder = 1 };
        var pitch = new KitPitch { Pitch = 38, Name = "SnareHit", ArticulationID = 1, DisplayOrder = 1 };
        kit.Pitches.Add(pitch);
        plugin.Kits.Add(kit);
        map.Plugins.Add(plugin);

        TestSupport.MarkSaved(map);
        Assert.False(map.IsModified());

        // Plugin
        plugin.Name = "PluginB";
        Assert.True(map.IsModified());
        plugin.Name = "PluginA";
        Assert.False(map.IsModified());

        // Kit
        kit.ProgramNumber = 5;
        Assert.True(map.IsModified());
        kit.ProgramNumber = 0;
        Assert.False(map.IsModified());

        // KitPitch
        pitch.Name = "SnareRim";
        Assert.True(map.IsModified());
        pitch.Name = "SnareHit";
        Assert.False(map.IsModified());

        // Part
        part.ScorePitch = 62;
        Assert.True(map.IsModified());
        part.ScorePitch = 60;
        Assert.False(map.IsModified());

        // Articulation
        articulation.Name = "Rimshot";
        Assert.True(map.IsModified());
        articulation.Name = "Hit";
        Assert.False(map.IsModified());
    }

    [Fact]
    public void AddThenRemove_ReturnsToUnmodified()
    {
        var map = new MapData();
        var part = new Part { ID = 1, Name = "TempPart", DisplayOrder = 1 };

        map.Parts.Add(part);
        Assert.True(map.IsModified());

        map.Parts.Remove(part);
        Assert.False(map.IsModified());
    }

    [Fact]
    public void ReorderAndRestoreDisplayOrder_TogglesModifiedState()
    {
        var map = new MapData();
        var a = new Part { ID = 1, Name = "A", DisplayOrder = 1 };
        var b = new Part { ID = 2, Name = "B", DisplayOrder = 2 };
        map.Parts.Add(a);
        map.Parts.Add(b);
        TestSupport.MarkSaved(map);
        Assert.False(map.IsModified());

        a.DisplayOrder = 2;
        b.DisplayOrder = 1;
        Assert.True(map.IsModified());

        a.DisplayOrder = 1;
        b.DisplayOrder = 2;
        Assert.False(map.IsModified());
    }

    [Fact]
    public void UndoAndRedoBackToBaseline_UpdatesModifiedState()
    {
        var map = new MapData();
        var part = new Part { ID = 1, Name = "Kick", DisplayOrder = 1 };
        map.Parts.Add(part);
        TestSupport.MarkSaved(map);

        var undo = new UndoManager();
        part.RegisterUndoManager(undo);

        part.Name = "KickEdited";
        Assert.True(map.IsModified());

        undo.Undo();
        Assert.Equal("Kick", part.Name);
        Assert.False(map.IsModified());

        undo.Redo();
        Assert.Equal("KickEdited", part.Name);
        Assert.True(map.IsModified());
    }

    [Fact]
    public async Task SaveFailure_KeepsPreviousBaseline_AndLoadFailure_KeepsDataAndBaseline()
    {
        using var dir = new TempDir();
        var map = new MapData();
        var part = new Part { ID = 1, Name = "Original", DisplayOrder = 1 };
        map.Parts.Add(part);
        Assert.True(await map.SaveAsync(dir.File("saved.qbd")));
        Assert.False(map.IsModified());

        part.Name = "Edited";
        Assert.True(map.IsModified());

        // Save to invalid directory -> fails, baseline unchanged
        var missingPath = Path.Combine(dir.Path, "nonexistent", "out.qbd");
        Assert.False(await map.SaveAsync(missingPath));
        Assert.True(map.IsModified());

        // Load broken file -> fails, existing data and baseline unchanged
        var brokenPath = dir.File("broken.qbd");
        await File.WriteAllTextAsync(brokenPath, "{ invalid json", TestContext.Current.CancellationToken);
        Assert.False(await map.LoadAsync(brokenPath));
        Assert.Equal("Edited", Assert.Single(map.Parts).Name);
        Assert.True(map.IsModified());

        // Revert to saved value -> matches preserved baseline
        part.Name = "Original";
        Assert.False(map.IsModified());
    }

    [Fact]
    public void NonExistentArticulationIdFromZeroBaseline_NormalizesToUnmodified()
    {
        var map = new MapData();
        var plugin = new Plugin { ID = 1, Name = "P1", DisplayOrder = 1 };
        var kit = new Kit { ID = 1, Name = "K1", DisplayOrder = 1 };
        var pitch = new KitPitch { Pitch = 36, Name = "Kick", ArticulationID = 0, DisplayOrder = 1 };
        kit.Pitches.Add(pitch);
        plugin.Kits.Add(kit);
        map.Plugins.Add(plugin);
        TestSupport.MarkSaved(map);

        // FixID normalizes non-existent ArticulationID to 0, so serialized save output is identical
        pitch.ArticulationID = 12345;
        Assert.False(map.IsModified());
    }

    [Fact]
    public async Task ComparisonFailure_ThrowsFromIsModified_AndStopsShellOperationSafely()
    {
        var map = new MapData();
        var part = new Part { ID = 1, Name = "P1", DisplayOrder = 1 };
        // Duplicate Articulation IDs cause FixID's dictionary insertion to throw ArgumentException
        part.Articulations.Add(new Articulation { ID = 1, Name = "A1", DisplayOrder = 1 });
        part.Articulations.Add(new Articulation { ID = 1, Name = "A2", DisplayOrder = 2 });
        map.Parts.Add(part);

        Assert.Throws<ArgumentException>(() => map.IsModified());

        var dialog = new RecordingDialog();
        using var shell = new ShellViewModel(
            DispatchProxy.Create<INavigationService, UnsavedConfirmationTests.DefaultProxy>(),
            dialog,
            null!,
            DispatchProxy.Create<ISettingService, UnsavedConfirmationTests.DefaultProxy>(),
            map,
            DispatchProxy.Create<IUndoManager, UnsavedConfirmationTests.DefaultProxy>());

        var canClose = await HeadlessTestSession.Instance.Value.Dispatch(
            async () => await shell.ConfirmCloseAsync(),
            TestContext.Current.CancellationToken);

        Assert.False(canClose);
        Assert.Equal(1, dialog.ErrorCalls);
        Assert.Equal(0, dialog.ConfirmationCalls);
    }

    [Fact]
    public void OwnerAndDuplicateNameValidation_RemainIntactAfterDirtyRemoval()
    {
        var map = new MapData();
        var p1 = new Part { ID = 1, Name = "Kick", DisplayOrder = 1 };
        var p2 = new Part { ID = 2, Name = "Snare", DisplayOrder = 2 };
        map.Parts.Add(p1);
        map.Parts.Add(p2);

        Assert.False(map.HasError());

        p2.Name = "Kick";
        Assert.True(p2.HasErrors);
        Assert.True(map.HasError());

        p2.Name = "Snare";
        Assert.False(p2.HasErrors);
        Assert.False(map.HasError());

        map.Parts.Remove(p2);
        // Owner detached on removal, so duplicate check against map no longer triggers
        p2.Name = "Kick";
        Assert.False(p2.HasErrors);
    }

    [Fact]
    public void RepeatedIsModifiedCalls_HaveNoSideEffectsOnModelUndoOrNotifications()
    {
        var map = new MapData();
        var part = new Part { ID = 1, Name = "Kick", DisplayOrder = 1 };
        map.Parts.Add(part);
        TestSupport.MarkSaved(map);

        var undo = new UndoManager();
        part.RegisterUndoManager(undo);

        var notifications = new List<string>();
        map.PropertyChanged += (_, e) => notifications.Add($"Map.{e.PropertyName}");
        part.PropertyChanged += (_, e) => notifications.Add($"Part.{e.PropertyName}");

        var dumpBefore = TestSupport.Dump(map);
        for (int i = 0; i < 5; i++)
        {
            Assert.False(map.IsModified());
        }

        Assert.Equal(dumpBefore, TestSupport.Dump(map));
        Assert.False(undo.CanUndo);
        Assert.False(undo.CanRedo);
        Assert.Empty(notifications);
    }

    [Fact]
    public async Task ShellWindowCommitActiveEdits_CommitsPendingTextBoxBeforeConfirmClose()
    {
        await HeadlessTestSession.Instance.Value.Dispatch(async () =>
        {
            var map = new MapData();
            var part = new Part { ID = 1, Name = "Kick", DisplayOrder = 1 };
            map.Parts.Add(part);
            TestSupport.MarkSaved(map);
            Assert.False(map.IsModified());

            var dialog = new RecordingDialog();
            using var shell = new ShellViewModel(
                DispatchProxy.Create<INavigationService, UnsavedConfirmationTests.DefaultProxy>(),
                dialog,
                null!,
                DispatchProxy.Create<ISettingService, UnsavedConfirmationTests.DefaultProxy>(),
                map,
                DispatchProxy.Create<IUndoManager, UnsavedConfirmationTests.DefaultProxy>());

            var window = new QBDrumMap.Views.ShellWindow(shell);
            var textBox = new TextBox
            {
                DataContext = part
            };
            textBox.Bind(TextBox.TextProperty, new Binding(nameof(Part.Name))
            {
                Mode = BindingMode.TwoWay,
                UpdateSourceTrigger = UpdateSourceTrigger.LostFocus
            });
            window.GetEnabledPageHost().Children.Add(textBox);
            window.Show();
            try
            {
                Dispatcher.UIThread.RunJobs();
                window.UpdateLayout();
                textBox.Focus();
                Dispatcher.UIThread.RunJobs();
                textBox.Text = "KickEdited";
                Dispatcher.UIThread.RunJobs();

                // LostFocus trigger has not committed yet while focused
                Assert.Equal("Kick", part.Name);
                Assert.False(map.IsModified());

                var canClose = await shell.ConfirmCloseAsync();
                Dispatcher.UIThread.RunJobs();

                Assert.Equal("KickEdited", part.Name);
                Assert.True(map.IsModified());
                Assert.Equal(1, dialog.ConfirmationCalls);
                Assert.False(canClose);
            }
            finally
            {
                window.Close();
            }
        }, TestContext.Current.CancellationToken);
    }

    [Theory]
    [InlineData("New")]
    [InlineData("Open")]
    [InlineData("Save")]
    [InlineData("Close")]
    public async Task CommitActiveEditsFailure_StopsOperationWithoutProceeding(string operation)
    {
        await HeadlessTestSession.Instance.Value.Dispatch(async () =>
        {
            var map = new MapData();
            map.Parts.Add(new Part { ID = 1, Name = "Keep", DisplayOrder = 1 });
            TestSupport.MarkSaved(map);

            var dialog = new RecordingDialog();
            using var shell = new ShellViewModel(
                DispatchProxy.Create<INavigationService, UnsavedConfirmationTests.DefaultProxy>(),
                dialog,
                null!,
                DispatchProxy.Create<ISettingService, UnsavedConfirmationTests.DefaultProxy>(),
                map,
                DispatchProxy.Create<IUndoManager, UnsavedConfirmationTests.DefaultProxy>());

            bool wasInProgressDuringCommit = false;
            shell.CommitActiveEditsHandler = () =>
            {
                wasInProgressDuringCommit = shell.IsFileOperationInProgress;
                return false;
            };

            if (operation == "New")
            {
                await shell.NewFileCommand.ExecuteAsync(null);
            }
            else if (operation == "Open")
            {
                await shell.OpenFileCommand.ExecuteAsync(null);
            }
            else if (operation == "Save")
            {
                await shell.SaveFileCommand.ExecuteAsync(null);
            }
            else
            {
                Assert.False(await shell.ConfirmCloseAsync());
            }

            Assert.False(wasInProgressDuringCommit);
            Assert.False(shell.IsFileOperationInProgress);
            Assert.Single(map.Parts);
            Assert.Equal(0, dialog.ConfirmationCalls);
            Assert.Equal(0, dialog.ErrorCalls);
        }, TestContext.Current.CancellationToken);
    }

    private sealed class RecordingDialog : IDialogService
    {
        public int ConfirmationCalls { get; private set; }
        public int ErrorCalls { get; private set; }

        public Task<ThreeButtonDialogResult> ShowThreeButtonDialogAsync(ThreeButtonDialogOptions options)
        {
            ConfirmationCalls++;
            return Task.FromResult(ThreeButtonDialogResult.Third);
        }

        public Task<string?> ShowOpenFileDialog(string? title, string? filter = "", string? path = "") => Task.FromResult<string?>(null);
        public Task<string?> ShowSaveFileDialog(string? title, string? filter = "", string? path = "", string? suggestedFileName = "") => Task.FromResult<string?>(null);
        public Task<string?> ShowSelectFolderDialog(string? title, string? path = "") => Task.FromResult<string?>(null);
        public Task<bool?> ShowGenericDialogAsync(GenericDialogOptions options) => Task.FromResult<bool?>(null);
        public Task ShowInformationAsync(string message, string? title = null) => Task.CompletedTask;
        public Task ShowAlertAsync(string message, string? title = null) => Task.CompletedTask;
        public Task ShowErrorAsync(string message, string? title = null)
        {
            ErrorCalls++;
            return Task.CompletedTask;
        }
        public Task<bool?> ShowWarningAsync(string message, string? title = null) => Task.FromResult<bool?>(null);
        public Task<bool?> ShowConfirmAsync(string message, string? title = null) => Task.FromResult<bool?>(null);
    }
}
