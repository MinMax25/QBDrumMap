using Avalonia;
using System.ComponentModel;
using System.Reflection;
using Avalonia.Controls;
using Avalonia.Controls.Primitives;
using Avalonia.Headless;
using Avalonia.VisualTree;
using libQBAvalonia.UndoRedo;
using QBDrumMap.Class.Cubase;
using QBDrumMap.Class.MapModels;
using QBDrumMap.Class.StudioOne;
using QBDrumMap.Services;
using QBDrumMap.ViewModels;
using QBDrumMap.ViewModels.Controls;
using QBDrumMap.Views.Controls;
using Xunit;

namespace UnitTest;

// PartPanelのComboBox初期化時に、一時的なnullがモデルへ書き戻されないことを確認する。
// Windows実機でのみ発生する経路はHeadlessで再現できない可能性があるため、
// 実機確認は別途必要。
[Collection(nameof(ScoreOptionsUiCollection))]
public sealed class PartComboBoxDirtyTests
{
    private const string InstrumentKey = "test.instrument";
    private const string TechniqueKey = "test.technique";
    private const int NoteHeadSetKey = 3;

    private static Lazy<HeadlessUnitTestSession> Session => HeadlessTestSession.Instance;

    private static void ResetDirty(MapData map)
    {
        TestSupport.MarkSaved(map);
    }

    private sealed class Fixture : IDisposable
    {
        public MapData Map { get; } = new();
        public UndoManager Undo { get; } = new();
        public Part First { get; }
        public Part Second { get; }
        public List<string> Changes { get; } = [];
        public PartPanelViewModel FirstVm { get; }
        public PartPanelViewModel SecondVm { get; }
        public PartPanel Panel { get; }
        public Window Window { get; }

        public Fixture()
        {
            CubaseScore.EnsureContains(InstrumentKey, NoteHeadSetKey, TechniqueKey);

            First = new Part { ID = 1, Name = "First", InstrumentEntityID = InstrumentKey, NoteHeadSet = NoteHeadSetKey, TechniqueEntityID = TechniqueKey, ScorePitch = 60 };
            Second = new Part { ID = 2, Name = "Second" };
            Map.Parts.Add(First);
            Map.Parts.Add(Second);
            ResetDirty(Map);

            foreach (var part in new[] { First, Second })
            {
                part.PropertyChanged += (_, e) => Changes.Add($"{part.Name}.{e.PropertyName}");
            }

            FirstVm = new PartPanelViewModel(Map, null!, null!, Undo, new SettingService(null!, null!), First);
            SecondVm = new PartPanelViewModel(Map, null!, null!, Undo, new SettingService(null!, null!), Second);
            // 既定ではScore側Expanderが閉じており、ComboBoxが生成されない
            FirstVm.IsScoreExpanded = true;
            SecondVm.IsScoreExpanded = true;
            Panel = new PartPanel { DataContext = FirstVm };
            Window = new Window { Content = Panel, Width = 1000, Height = 900 };
            Window.Show();
            Window.UpdateLayout();
        }

        public ComboBox Combo(object itemsSource)
            => Panel.GetVisualDescendants().OfType<ComboBox>().First(c => ReferenceEquals(c.ItemsSource, itemsSource));

        public void Dispose()
        {
            Panel.DataContext = null;
            Window.Content = null;
            Window.Close();
            FirstVm.Dispose();
            SecondVm.Dispose();
        }
    }

    [Fact]
    public async Task ShowingAndSwitchingPartsDoesNotChangeTheModel()
    {
        await Session.Value.Dispatch(() =>
        {
            using var f = new Fixture();

            Assert.True(f.Changes.Count == 0, string.Join(", ", f.Changes));
            Assert.False(f.Map.IsModified());

            f.Panel.DataContext = f.SecondVm;
            f.Window.UpdateLayout();
            f.Panel.DataContext = f.FirstVm;
            f.Window.UpdateLayout();

            Assert.True(f.Changes.Count == 0, string.Join(", ", f.Changes));
            Assert.False(f.Map.IsModified());
            Assert.Equal(InstrumentKey, f.First.InstrumentEntityID);
            Assert.Equal(TechniqueKey, f.First.TechniqueEntityID);
            Assert.Equal(NoteHeadSetKey, f.First.NoteHeadSet);
            Assert.Equal(60, f.First.ScorePitch);
        }, CancellationToken.None);
    }

    [Fact]
    public async Task UserSelectionIsWrittenToTheModelAndMarksDirty()
    {
        await Session.Value.Dispatch(() =>
        {
            using var f = new Fixture();
            var combo = f.Combo(CubaseScore.InstrumentsComboSource);
            combo.SelectedValue = string.Empty;

            Assert.Equal(string.Empty, f.First.InstrumentEntityID);
            Assert.True(f.Map.IsModified());
        }, CancellationToken.None);
    }

    [Theory]
    [InlineData(nameof(Part.InstrumentEntityID), "")]
    [InlineData(nameof(Part.TechniqueEntityID), "")]
    [InlineData(nameof(Part.NoteHeadSet), 0)]
    [InlineData(nameof(Part.ScorePitch), 0)]
    [InlineData(nameof(Part.NoteHead), StudioOneNoteHead.None)]
    [InlineData(nameof(Part.Technique), StudioOneTechnique.None)]
    [InlineData(nameof(Part.Voice), CubaseVoiceType.Up1)]
    public async Task ClearButtonAppliesTheDefaultAndSupportsUndoRedo(string propertyName, object cleared)
    {
        await Session.Value.Dispatch(() =>
        {
            using var f = new Fixture();
            f.First.NoteHead = StudioOneNoteHead.nhdX;
            f.First.Technique = StudioOneTechnique.circ;
            f.First.Voice = CubaseVoiceType.Down2;
            f.Undo.Clear();
            ResetDirty(f.Map);

            var property = typeof(Part).GetProperty(propertyName)!;
            var original = property.GetValue(f.First);
            var items = propertyName switch
            {
                nameof(Part.InstrumentEntityID) => (object)CubaseScore.InstrumentsComboSource,
                nameof(Part.TechniqueEntityID) => CubaseScore.TechniqueComboSource,
                nameof(Part.NoteHeadSet) => CubaseScore.NoteHeadSetComboSource,
                nameof(Part.ScorePitch) => f.FirstVm.ScoreNotePitches,
                nameof(Part.NoteHead) => f.FirstVm.StudioOneNoteHeads,
                nameof(Part.Technique) => f.FirstVm.StudioOneTechniques,
                _ => f.FirstVm.VoiceTypes
            };
            f.Window.UpdateLayout();
            var combo = f.Combo(items);
            combo.BringIntoView();
            f.Window.UpdateLayout();
            var button = Assert.Single(combo.GetVisualDescendants().OfType<Button>(), candidate => candidate.Name == "ClearButton");
            Assert.True(button.IsVisible);
            var point = button.TranslatePoint(new Point(button.Bounds.Width / 2, button.Bounds.Height / 2), f.Window)!.Value;
            f.Window.MouseDown(point, Avalonia.Input.MouseButton.Left, Avalonia.Input.RawInputModifiers.None);
            f.Window.MouseUp(point, Avalonia.Input.MouseButton.Left, Avalonia.Input.RawInputModifiers.None);

            Assert.False(combo.IsDropDownOpen);
            Assert.False(button.IsVisible);
            Assert.Equal(cleared, property.GetValue(f.First));
            Assert.True(f.Map.IsModified());

            f.Undo.Undo();
            Assert.Equal(original, property.GetValue(f.First));
            Assert.False(f.Undo.CanUndo);

            f.Undo.Redo();
            Assert.Equal(cleared, property.GetValue(f.First));
        }, CancellationToken.None);
    }

    [Fact]
    public async Task SwitchingBetweenPartsWithNonDefaultValuesDoesNotChangeTheModel()
    {
        await Session.Value.Dispatch(() =>
        {
            using var f = new Fixture();
            f.Second.InstrumentEntityID = InstrumentKey;
            f.Second.TechniqueEntityID = TechniqueKey;
            f.Second.NoteHeadSet = NoteHeadSetKey;
            f.Second.ScorePitch = 62;
            foreach (var part in new[] { f.First, f.Second })
            {
                part.Voice = CubaseVoiceType.Down2;
                part.NoteHead = StudioOneNoteHead.nhdX;
                part.Technique = StudioOneTechnique.circ;
            }

            ResetDirty(f.Map);
            f.Changes.Clear();

            for (var i = 0; i < 3; i++)
            {
                f.Panel.DataContext = f.SecondVm;
                f.Window.UpdateLayout();
                f.Panel.DataContext = f.FirstVm;
                f.Window.UpdateLayout();
            }

            Assert.True(f.Changes.Count == 0, string.Join(", ", f.Changes));
            Assert.False(f.Map.IsModified());
            Assert.Equal(CubaseVoiceType.Down2, f.First.Voice);
            Assert.Equal(CubaseVoiceType.Down2, f.Second.Voice);
        }, CancellationToken.None);
    }

    // SelectingItemsControlが選択を再構築する際のClearValue経路（実機のスタックトレースと同じ）を直接再現する。
    // 全ComboBoxで、一時的なnullがモデルへ書き戻されないことを確認する。
    [Fact]
    public async Task ClearingComboBoxSelectionDoesNotWriteBackToTheModel()
    {
        await Session.Value.Dispatch(() =>
        {
            using var f = new Fixture();
            f.First.Voice = CubaseVoiceType.Down2;
            f.First.NoteHead = StudioOneNoteHead.nhdX;
            f.First.Technique = StudioOneTechnique.circ;
            ResetDirty(f.Map);
            f.Changes.Clear();
            f.Window.UpdateLayout();

            var combos = f.Panel.GetVisualDescendants().OfType<ComboBox>().ToList();
            Assert.Equal(7, combos.Count);

            foreach (var combo in combos)
            {
                combo.ClearValue(SelectingItemsControl.SelectedItemProperty);
                combo.ClearValue(SelectingItemsControl.SelectedValueProperty);
                f.Window.UpdateLayout();
            }

            Assert.True(f.Changes.Count == 0, string.Join(", ", f.Changes));
            Assert.False(f.Map.IsModified());
        }, CancellationToken.None);
    }

    // 実際のPartsViewModelとPartsPageで、選択Partの切替がモデルを変更しないことを確認する。
    [Fact]
    public async Task SelectingPartsOnTheRealPartsPageDoesNotChangeTheModel()
    {
        await Session.Value.Dispatch(() =>
        {
            CubaseScore.EnsureContains(InstrumentKey, NoteHeadSetKey, TechniqueKey);
            var map = new MapData();
            var parts = new[]
            {
                new Part { ID = 1, Name = "Gongdrum", DisplayOrder = 1, Voice = CubaseVoiceType.Up1 },
                new Part { ID = 2, Name = "Kick", DisplayOrder = 2, Voice = CubaseVoiceType.Down1, NoteHead = StudioOneNoteHead.nhdX, InstrumentEntityID = InstrumentKey },
                new Part { ID = 3, Name = "Snare", DisplayOrder = 3, Voice = CubaseVoiceType.Up2, Technique = StudioOneTechnique.circ, TechniqueEntityID = TechniqueKey, NoteHeadSet = NoteHeadSetKey, ScorePitch = 62 },
            };
            foreach (var part in parts)
            {
                map.Parts.Add(part);
            }

            ResetDirty(map);
            var changes = new List<string>();
            foreach (var part in parts)
            {
                var captured = part;
                part.PropertyChanged += (_, e) => changes.Add($"{captured.Name}.{e.PropertyName}");
            }

            var undo = new UndoManager();
            var settings = new SettingService(null!, null!);
            settings.IsPartScoreViewExtended = true;
            var factory = new PartPanelFactory(map, null!, null!, undo, settings);
            using var vm = new PartsViewModel(map, null!, undo, factory);
            var page = new QBDrumMap.Views.PartsPage { DataContext = vm };
            var window = new Window { Content = page, Width = 1200, Height = 900 };
            window.Show();
            window.UpdateLayout();

            foreach (var part in new[] { parts[1], parts[2], parts[0], parts[1], parts[2] })
            {
                vm.SelectedPart = part;
                window.UpdateLayout();
            }

            Assert.True(changes.Count == 0, string.Join(", ", changes));
            Assert.False(map.IsModified());
            Assert.Equal(CubaseVoiceType.Down1, parts[1].Voice);
            Assert.Equal(CubaseVoiceType.Up2, parts[2].Voice);

            // 表示中のComboBoxが選択中Part(Snare)の値と一致していること
            var combos = page.GetVisualDescendants().OfType<ComboBox>().ToList();
            Assert.Contains(combos, c => Equals(c.SelectedItem, CubaseVoiceType.Up2));
            Assert.Contains(combos, c => Equals(c.SelectedItem, StudioOneTechnique.circ));
            Assert.Contains(combos, c => Equals(c.SelectedValue, TechniqueKey));
            Assert.Contains(combos, c => Equals(c.SelectedValue, NoteHeadSetKey));
            Assert.Contains(combos, c => Equals(c.SelectedValue, 62));

            page.DataContext = null;
            window.Content = null;
            window.Close();
        }, CancellationToken.None);
    }

    [Fact]
    public async Task UserSelectionInEveryComboBoxIsWrittenToItsProperty()
    {
        await Session.Value.Dispatch(() =>
        {
            using var f = new Fixture();
            f.Window.UpdateLayout();

            foreach (var combo in f.Panel.GetVisualDescendants().OfType<ComboBox>().ToList())
            {
                var count = combo.ItemCount;
                Assert.True(count > 1);
                combo.SelectedIndex = (combo.SelectedIndex + 1) % count;
                f.Window.UpdateLayout();
            }

            var changed = f.Changes.Select(c => c.Split('.')[1]).Distinct().Order().ToList();
            var expected = new[]
            {
                nameof(Part.ScorePitch), nameof(Part.NoteHead), nameof(Part.Technique),
                nameof(Part.InstrumentEntityID), nameof(Part.Voice), nameof(Part.NoteHeadSet), nameof(Part.TechniqueEntityID),
            }.Order().ToList();
            Assert.Equal(expected, changed);
            Assert.True(f.Map.IsModified());
        }, CancellationToken.None);
    }
}

// The panels bind the static Cubase options also replaced by language/settings tests.
[CollectionDefinition(nameof(ScoreOptionsUiCollection), DisableParallelization = true)]
public sealed class ScoreOptionsUiCollection
{
}
