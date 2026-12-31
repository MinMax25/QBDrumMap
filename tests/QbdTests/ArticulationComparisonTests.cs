#nullable disable
using libQBAvalonia.UndoRedo;
using QBDrumMap.Class.MapModels;
using QBDrumMap.ViewModels.Controls;
using DrumSeparator = QBDrumMap.Class.MapModels.Separator;

namespace UnitTest;

public sealed class ArticulationComparisonTests
{
    private sealed class Fixture : IDisposable
    {
        public MapData Map { get; } = new();

        public UndoManager Undo { get; } = new();

        public ArticulationComparisonViewModel Comparison { get; }

        // Snare: 1=Open, 2=Rim(直接割当なし)。Brush: 3=Tap(ComplementはOpen)
        public Articulation Open { get; } = new() { ID = 1, Name = "Open", DisplayOrder = 1 };

        public Articulation Rim { get; } = new() { ID = 2, Name = "Rim", DisplayOrder = 2 };

        public Articulation Tap { get; } = new() { ID = 3, Name = "Tap", Complement = 1, DisplayOrder = 1 };

        public KitChoice Reference { get; }

        public KitChoice Target { get; }

        public Fixture()
        {
            var snare = new Part { ID = 1, Name = "Snare", DisplayOrder = 1 };
            snare.Articulations.Add(Open);
            snare.Articulations.Add(Rim);
            var brush = new Part { ID = 2, Name = "Brush", DisplayOrder = 2 };
            brush.Articulations.Add(Tap);
            Map.Parts.Add(snare);
            Map.Parts.Add(brush);

            // Kit名はPlugin間で重複させる
            Reference = AddKit(1, "A", (38, "Snare", 1), (40, "Rim Shot", 0));
            Target = AddKit(2, "B", (50, "Snare X", 0), (51, "Brush X", 3), (52, "", 0));
            Comparison = new ArticulationComparisonViewModel(Map, Undo)
            {
                ReferenceKit = Reference,
                TargetKit = Target,
                SelectedArticulation = Open,
            };
        }

        public KitPitch Pitch(int number) => Target.Kit.Pitches.Single(x => x.Pitch == number);

        private KitChoice AddKit(int id, string pluginName, params (int Pitch, string Name, int Articulation)[] pitches)
        {
            var kit = new Kit { ID = id, Name = "Standard", DisplayOrder = 1 };
            foreach (var (pitch, name, articulation) in pitches)
            {
                kit.Pitches.Add(new KitPitch { Pitch = pitch, Name = name, ArticulationID = articulation, DisplayOrder = pitch + 1 });
            }

            var plugin = new Plugin { ID = id, Name = pluginName, DisplayOrder = id };
            plugin.Kits.Add(kit);
            Map.Plugins.Add(plugin);
            return new KitChoice(plugin, kit);
        }

        public void Dispose() => Comparison.Dispose();
    }

    [Fact]
    public void KitChoices_DistinguishSameKitNames()
    {
        using var f = new Fixture();

        Assert.Equal(new[] { "A / Standard", "B / Standard" }, f.Comparison.KitChoices.Select(x => x.DisplayName));
        Assert.Contains(f.Target, f.Comparison.KitChoices);

        // 後ろのPluginの同名Kitを指定しても、先頭の同名Kitを参照しない
        f.Comparison.SelectedArticulation = f.Tap;
        Assert.Equal(new ResolvedPitch(51, PitchSource.Direct), f.Comparison.Resolve(f.Target));
    }

    private static ArticulationComparisonViewModel Select(Fixture f, Articulation articulation)
    {
        f.Comparison.SelectedArticulation = articulation;
        return f.Comparison;
    }

    [Fact]
    public void ReferencePitch_FollowsArticulation_AndShowsSource()
    {
        using var f = new Fixture();

        Assert.Equal(new ResolvedPitch(38, PitchSource.Direct), f.Comparison.ReferencePitch);
        Assert.Equal(new ResolvedPitch(38, PitchSource.Neighbor), Select(f, f.Rim).ReferencePitch);
        Assert.Equal(new ResolvedPitch(38, PitchSource.Complement), Select(f, f.Tap).ReferencePitch);
        Assert.Same(f.Reference, f.Comparison.ReferenceKit);
    }

    [Fact]
    public void PinnedReferencePitch_IsKeptAcrossArticulations_AndReleasedWithKit()
    {
        using var f = new Fixture();
        f.Comparison.PinnedReferencePitch = 40;

        Assert.Equal(new ResolvedPitch(40, PitchSource.None), Select(f, f.Tap).ReferencePitch);

        f.Comparison.ReferenceKit = f.Target;
        Assert.Null(f.Comparison.PinnedReferencePitch);
        Assert.Equal(new ResolvedPitch(51, PitchSource.Direct), f.Comparison.ReferencePitch);
    }

    [Fact]
    public void Candidates_ExcludeEmptyPitch_AndFilter()
    {
        using var f = new Fixture();

        Assert.Equal(new[] { 50, 51 }, f.Comparison.Candidates.Select(x => x.Pitch));
        f.Pitch(51).DisplayOrder = 0;
        Assert.Equal(new[] { 51, 50 }, f.Comparison.Candidates.Select(x => x.Pitch));
        f.Comparison.IsUnassignedOnly = true;
        Assert.Equal(new[] { 50 }, f.Comparison.Candidates.Select(x => x.Pitch));
        f.Comparison.IsUnassignedOnly = false;
        f.Comparison.FilterName = "brush";
        Assert.Equal(new[] { 51 }, f.Comparison.Candidates.Select(x => x.Pitch));
    }

    [Fact]
    public void Assign_AndRelease_AreSingleUndoSteps_AndKeepSaveState()
    {
        using var f = new Fixture();
        TestSupport.MarkSaved(f.Map);
        var pitch = f.Pitch(50);

        Assert.Equal(AssignmentResult.Changed, f.Comparison.Assign(pitch));
        Assert.Equal(1, pitch.ArticulationID);
        Assert.True(f.Map.IsModified());
        f.Undo.Undo();
        Assert.Equal(0, pitch.ArticulationID);
        Assert.False(f.Undo.CanUndo);
        Assert.False(f.Map.IsModified());
        f.Undo.Redo();
        Assert.Equal(1, pitch.ArticulationID);

        Assert.Equal(AssignmentResult.Changed, f.Comparison.Release(pitch));
        f.Undo.Undo();
        Assert.Equal(1, pitch.ArticulationID);
        f.Undo.Undo();
        Assert.Equal(0, pitch.ArticulationID);
        Assert.False(f.Undo.CanUndo);
    }

    [Fact]
    public void PitchRegisteredByAnotherPage_GetsNoDuplicateHistory_AndStaysRegistered()
    {
        using var f = new Fixture();
        var pitch = f.Pitch(50);
        var otherPage = new UndoManager();
        pitch.RegisterUndoManager(otherPage);

        f.Comparison.Assign(pitch);

        Assert.False(otherPage.CanUndo);
        f.Undo.Undo();
        Assert.False(f.Undo.CanUndo);
        Assert.Equal(0, pitch.ArticulationID);

        // 元の登録は維持され、他画面の編集は従来どおり記録される
        pitch.ArticulationID = 2;
        Assert.True(otherPage.CanUndo);
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void UndoRedo_DoesNotWriteIntoAnotherPagesHistory(bool release)
    {
        using var f = new Fixture();
        var pitch = f.Pitch(50);
        if (release)
        {
            pitch.ArticulationID = f.Open.ID;
        }

        int before = pitch.ArticulationID;
        int after = release ? 0 : f.Open.ID;

        // 他画面の履歴には、元に戻す操作とやり直す操作が1件ずつある
        var otherPage = new UndoManager();
        var part = f.Map.Parts[0];
        part.RegisterUndoManager(otherPage);
        part.Name = "Snare 1";
        part.Name = "Snare 2";
        otherPage.Undo();
        pitch.RegisterUndoManager(otherPage);

        Assert.Equal(AssignmentResult.Changed, release ? f.Comparison.Release(pitch) : f.Comparison.Assign(pitch));
        f.Undo.Undo();
        Assert.Equal(before, pitch.ArticulationID);
        f.Undo.Redo();
        Assert.Equal(after, pitch.ArticulationID);
        f.Undo.Undo();
        Assert.Equal(before, pitch.ArticulationID);
        Assert.False(f.Undo.CanUndo);

        // 他画面の履歴は、件数も内容も変わらない
        Assert.True(otherPage.CanRedo);
        otherPage.Redo();
        Assert.Equal("Snare 2", part.Name);
        otherPage.Undo();
        otherPage.Undo();
        Assert.Equal("Snare", part.Name);
        Assert.False(otherPage.CanUndo);

        // 元の登録は維持される
        pitch.ArticulationID = f.Rim.ID;
        Assert.True(otherPage.CanUndo);
    }

    [Fact]
    public void SharedUndoManager_UndoRedoOnRegisteredPitch_KeepsOneStep()
    {
        using var f = new Fixture();
        var pitch = f.Pitch(50);
        pitch.RegisterUndoManager(f.Undo);

        f.Comparison.Assign(pitch);
        f.Undo.Undo();

        Assert.False(f.Undo.CanUndo);
        Assert.True(f.Undo.CanRedo);
        f.Undo.Redo();
        Assert.Equal(1, pitch.ArticulationID);
        f.Undo.Undo();
        Assert.False(f.Undo.CanUndo);
    }

    [Fact]
    public void NoChange_OrInvalidTarget_CreatesNoHistory()
    {
        using var f = new Fixture();
        var other = f.Pitch(51);
        var foreign = f.Reference.Kit.Pitches[1];

        Assert.Equal(AssignmentResult.NeedsConfirmation, f.Comparison.Assign(other));
        Assert.Equal(AssignmentResult.Unchanged, f.Comparison.Release(other));
        Assert.Equal(AssignmentResult.Rejected, f.Comparison.Assign(foreign));
        Assert.Equal(AssignmentResult.Rejected, f.Comparison.Assign(f.Pitch(52)));
        Assert.Equal(AssignmentResult.Unchanged, Select(f, f.Tap).Assign(other));
        f.Map.Parts[0].Articulations.Remove(f.Open);
        Assert.Equal(AssignmentResult.Rejected, Select(f, f.Open).Assign(f.Pitch(50)));

        // 他の場所で編集中は変更しない
        f.Map.SetEditState(f, true);
        Assert.Equal(AssignmentResult.Rejected, f.Comparison.Assign(other, overwrite: true));
        f.Map.SetEditState(f, false);

        Assert.False(f.Undo.CanUndo);
        Assert.Equal(3, other.ArticulationID);
        Assert.Equal(0, foreign.ArticulationID);
    }

    [Fact]
    public void Overwrite_RestoresPreviousArticulationOnUndo_AndKeepsOtherKit()
    {
        using var f = new Fixture();
        var other = f.Pitch(51);
        other.Separator = DrumSeparator.Duplicate;

        Assert.Equal(AssignmentResult.Changed, f.Comparison.Assign(other, overwrite: true));
        Assert.Equal(1, f.Reference.Kit.Pitches[0].ArticulationID);
        Assert.Equal(DrumSeparator.Duplicate, other.Separator);

        f.Undo.Undo();
        Assert.Equal(3, other.ArticulationID);
    }

    [Fact]
    public void UndoRedo_UpdatesCandidatesAndResolution()
    {
        using var f = new Fixture();
        f.Comparison.IsUnassignedOnly = true;
        var changed = new List<string>();
        f.Comparison.PropertyChanged += (_, e) => changed.Add(e.PropertyName);
        f.Comparison.Assign(f.Pitch(50));
        Assert.Empty(f.Comparison.Candidates);
        changed.Clear();

        f.Undo.Undo();

        Assert.Contains(nameof(ArticulationComparisonViewModel.Candidates), changed);
        Assert.Single(f.Comparison.Candidates);
    }

    [Fact]
    public async Task Assignment_SurvivesSaveAndReload_AndReloadClearsSelection()
    {
        using var f = new Fixture();
        using var dir = new TempDir();
        f.Comparison.Assign(f.Pitch(50));
        Assert.True(await f.Map.SaveAsync(dir.File("a.qbd")));
        Assert.False(f.Map.IsModified());

        Assert.True(await f.Map.LoadAsync(dir.File("a.qbd")));

        Assert.Null(f.Comparison.ReferenceKit);
        Assert.Null(f.Comparison.TargetKit);
        Assert.Null(f.Comparison.SelectedArticulation);
        Assert.Equal(1, f.Map.Plugins[1].Kits[0].Pitches.Single(x => x.Pitch == 50).ArticulationID);
    }

    [Fact]
    public void Refresh_DropsDeletedKit()
    {
        using var f = new Fixture();
        f.Map.Plugins.Remove(f.Target.Plugin);
        Assert.Equal(AssignmentResult.Rejected, f.Comparison.Assign(f.Target.Kit.Pitches[0]));

        f.Comparison.Refresh();

        Assert.Null(f.Comparison.TargetKit);
        Assert.Same(f.Reference, f.Comparison.ReferenceKit);
    }
}
