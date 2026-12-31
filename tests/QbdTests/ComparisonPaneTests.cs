#nullable disable
using System.Reflection;
using System.Runtime.CompilerServices;
using Avalonia;
using Avalonia.Input;
using Avalonia.Media;
using Avalonia.Styling;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Hosting;
using libQBAvalonia.Settings;
using QBDrumMap.Models;
using Avalonia.Controls;
using Avalonia.Controls.Presenters;
using Avalonia.Controls.Primitives;
using Avalonia.Headless;
using Avalonia.Threading;
using Avalonia.VisualTree;
using libQBAvalonia.DialogServices;
using libQBAvalonia.Enums;
using libQBAvalonia.UndoRedo;
using libQBAvalonia.WindowServices;
using QBDrumMap.Class.MapModels;
using QBDrumMap.Contracts.Services;
using QBDrumMap.Services;
using QBDrumMap.ViewModels;
using QBDrumMap.ViewModels.Controls;
using QBDrumMap.Views.Controls;

namespace UnitTest;

public sealed class ComparisonPaneTests
{
    private sealed class FakeAudition : IMidiAuditionService
    {
        public List<string> Log { get; } = new();

        public AuditionResult Result { get; set; } = AuditionResult.Played;

        public bool NoteOffResult { get; set; } = true;

        public bool StopResult { get; set; } = true;

        public bool CanCompare(AuditionTarget first, AuditionTarget second)
            => first == null || second == null || first.DeviceName != second.DeviceName || first.PluginType == second.PluginType;

        public Task<AuditionResult> NoteOnAsync(AuditionTarget target, AuditionTarget counterpart, int pitch, int velocity)
        {
            Log.Add($"on {target.DeviceName}/{target.ProgramNumber} vs {counterpart?.DeviceName} {pitch} {velocity}");
            return Pending?.Task ?? Task.FromResult(Result);
        }

        public bool NoteOff()
        {
            Log.Add("off");
            return NoteOffResult;
        }

        public bool CancelResult { get; set; } = true;

        // nullでなければ、試聴の完了をテストから制御する
        public TaskCompletionSource<AuditionResult> Pending { get; set; }

        public bool Cancel()
        {
            Log.Add("cancel");
            return CancelResult;
        }

        public bool StopAll()
        {
            Log.Add("stop");
            return StopResult;
        }

        public void Dispose()
        {
        }
    }

    public class DialogProxy : DispatchProxy
    {
        public TaskCompletionSource<bool?> Confirm { get; set; }

        public bool Answer { get; set; } = true;

        public List<string> Calls { get; } = new();

        protected override object Invoke(MethodInfo targetMethod, object[] args)
        {
            Calls.Add(targetMethod.Name);
            return targetMethod.Name switch
            {
                nameof(IDialogService.ShowConfirmAsync) => Confirm?.Task ?? Task.FromResult<bool?>(Answer),
                nameof(IDialogService.ShowAlertAsync) => Task.CompletedTask,
                _ => throw new NotSupportedException(targetMethod.Name),
            };
        }
    }

    private sealed class NoTheme : IThemeSelectorService
    {
        public void SetTheme(BaseTheme theme, string colorname)
        {
        }
    }

    private sealed class FakeDriver : IMidiOutDriver
    {
        public List<string> Log { get; } = new();

        public IMidiOutPort Open(string deviceName) => new Port(Log);

        private sealed class Port(List<string> log) : IMidiOutPort
        {
            public bool SendShort(uint message)
            {
                log.Add(message.ToString("X6"));
                return true;
            }

            public Task<bool> SendSysExAsync(byte[] data)
            {
                log.Add(Convert.ToHexString(data));
                return Task.FromResult(true);
            }

            public void Reset()
            {
            }

            public void Dispose()
            {
            }
        }
    }

    private sealed class Fixture : IDisposable
    {
        public MapData Map { get; } = new();

        public UndoManager Undo { get; } = new();

        public FakeAudition Audition { get; } = new();

        public IDialogService Dialog { get; } = DispatchProxy.Create<IDialogService, DialogProxy>();

        public DialogProxy DialogState => (DialogProxy)(object)Dialog;

        public SettingService Settings { get; } = new(null, null);

        public Part Snare { get; } = new() { ID = 1, Name = "Snare", DisplayOrder = 1 };

        public Part Brush { get; } = new() { ID = 2, Name = "Brush", DisplayOrder = 2 };

        public Articulation Open { get; } = new() { ID = 1, Name = "Open", DisplayOrder = 1 };

        public Articulation Rim { get; } = new() { ID = 2, Name = "Rim", DisplayOrder = 2 };

        public Articulation Tap { get; } = new() { ID = 3, Name = "Tap", Complement = 1, DisplayOrder = 1 };

        public Plugin ReferencePlugin { get; }

        public Plugin TargetPlugin { get; }

        public ComparisonPaneViewModel Pane { get; }

        public Fixture()
        {
            Snare.Articulations.Add(Open);
            Snare.Articulations.Add(Rim);
            Brush.Articulations.Add(Tap);
            Map.Parts.Add(Snare);
            Map.Parts.Add(Brush);
            ReferencePlugin = AddPlugin(1, "Ref", "Port A", 32, (38, "Snare", 1), (40, "Rim Shot", 0));
            TargetPlugin = AddPlugin(2, "Target", "Port B", 40, (50, "Snare X", 0), (51, "Brush X", 3), (52, "", 0));
            Settings.IsPartComparisonPaneOpen = true;
            Pane = Factory().Create();
        }

        public ComparisonPaneFactory Factory() => new(Map, Undo, Dialog, Settings, Audition);

        public void Choose()
        {
            Pane.SelectedReference = Pane.KitOptions[0];
            Pane.SelectedTarget = Pane.KitOptions[1];
            Pane.SelectArticulation(Open);
            Audition.Log.Clear();
        }

        public CandidateRow Row(int pitch) => Pane.Candidates.Single(x => x.Pitch == pitch);

        // 候補行の試聴ボタンを押したのと同じ指示を出す。referenceはCtrlクリック
        public void Play(int rowPitch = 50, bool reference = false, int velocity = 100)
            => Pane.NoteOnCandidateCommand.Execute(new CandidateAudition(Row(rowPitch), velocity, reference));

        private Plugin AddPlugin(int id, string name, string device, int program, params (int Pitch, string Name, int Articulation)[] pitches)
        {
            var kit = new Kit { ID = id, Name = "Standard", DisplayOrder = 1, ProgramNumber = program };
            foreach (var (pitch, pitchName, articulation) in pitches)
            {
                kit.Pitches.Add(new KitPitch { Pitch = pitch, Name = pitchName, ArticulationID = articulation, DisplayOrder = pitch + 1 });
            }

            var plugin = new Plugin { ID = id, Name = name, DisplayOrder = id, MidiOutDevice = device, PluginType = PluginType.XG };
            plugin.Kits.Add(kit);
            Map.Plugins.Add(plugin);
            return plugin;
        }

        public void Dispose()
        {
            Pane.Dispose();
        }
    }

    [Fact]
    public void Pane_ShowsReferenceAndCandidates_AndFollowsArticulation()
    {
        using var f = new Fixture();
        f.Choose();

        Assert.Equal("38 Snare", f.Pane.ReferencePitchText);
        Assert.Equal(new[] { 50, 51 }, f.Pane.Candidates.Select(x => x.Pitch));
        Assert.Equal("Tap", f.Row(51).ArticulationName);

        // Rimは直接の割当がないため、同じPartの代表Pitchになる
        f.Pane.SelectArticulation(f.Rim);
        Assert.Equal("38 Snare", f.Pane.ReferencePitchText);

        // 名前の絞り込みは、割当済みかどうかに関係しない
        f.Pane.FilterName = "x";
        Assert.Equal(new[] { 50, 51 }, f.Pane.Candidates.Select(x => x.Pitch));
        f.Pane.FilterName = "brush";
        Assert.Equal(new[] { 51 }, f.Pane.Candidates.Select(x => x.Pitch));
        Assert.Equal(3, f.Row(51).KitPitch.ArticulationID);
    }

    // 複数のPitchに割当がある場合は、Exportと同じ代表Pitchを表示して鳴らす
    [Fact]
    public void ReferencePitch_FollowsTheRepresentativeOfMultipleAssignments()
    {
        using var f = new Fixture();
        f.Choose();
        var pitches = f.ReferencePlugin.Kits[0].Pitches;
        pitches.Single(x => x.Pitch == 38).Separator = QBDrumMap.Class.MapModels.Separator.Duplicate;
        pitches.Single(x => x.Pitch == 40).ArticulationID = f.Open.ID;

        var expected = ArticulationMap.GetArticulationMap(f.Map, f.ReferencePlugin.Kits[0]).Items.First(x => x.ID == f.Open.ID).Pitch;
        Assert.Equal(40, expected);
        Assert.Equal("40 Rim Shot", f.Pane.ReferencePitchText);
        f.Audition.Log.Clear();
        f.Play(reference: true);
        Assert.Equal(new[] { "on Port A/32 vs Port B 40 100" }, f.Audition.Log);
    }

    [Fact]
    public void Audition_PlaysTargetOrReference_WithTheGivenVelocity()
    {
        using var f = new Fixture();
        f.Choose();

        f.Play(velocity: 1);
        f.Pane.NoteOffCommand.Execute(null);
        f.Play(reference: true, velocity: 127);

        Assert.Equal(new[] { "on Port B/40 vs Port A 50 1", "off", "on Port A/32 vs Port B 38 127" }, f.Audition.Log);
    }

    [Fact]
    public void UnassignedReference_IgnoresCtrlClick_ButPlaysTheTarget()
    {
        using var f = new Fixture();
        f.Choose();
        f.ReferencePlugin.Kits[0].Pitches.Single(x => x.Pitch == 38).ArticulationID = 0;
        f.Audition.Log.Clear();

        f.Play(reference: true);
        Assert.Empty(f.Audition.Log);
        Assert.False(f.Pane.HasStatus);

        f.Play();
        Assert.Equal(new[] { "on Port B/40 vs Port A 50 100" }, f.Audition.Log);
    }

    [Theory]
    [InlineData(AuditionResult.Failed, "Comparison_Failed")]
    [InlineData(AuditionResult.StopFailed, "Comparison_StopFailed")]
    [InlineData(AuditionResult.Unavailable, "Comparison_Unavailable")]
    [InlineData(AuditionResult.Restricted, "Comparison_Restricted")]
    public void AuditionFailures_AreShownSeparately_AndClearedBySuccess(AuditionResult result, string key)
    {
        using var f = new Fixture();
        f.Choose();
        f.Audition.Result = result;

        f.Play(reference: true);
        Assert.Equal(key, f.Pane.StatusKey);

        f.Audition.Result = AuditionResult.Played;
        f.Play();
        Assert.False(f.Pane.HasStatus);
    }

    [Fact]
    public void SharedPortWithDifferentTypes_IsRestricted()
    {
        using var f = new Fixture();
        f.Choose();

        f.TargetPlugin.MidiOutDevice = "Port A";
        f.TargetPlugin.PluginType = PluginType.GS;

        Assert.True(f.Pane.IsRestricted);
        Assert.False(f.Pane.CanPlayCandidate);
        f.Play();
        f.Play(reference: true);
        Assert.DoesNotContain(f.Audition.Log, x => x.StartsWith("on", StringComparison.Ordinal));
    }

    [Fact]
    public void Collapse_Leave_AndLoad_StopAll_AndReportStopFailure()
    {
        using var f = new Fixture();
        f.Choose();

        f.Pane.Leave();
        f.Pane.IsOpen = false;
        Assert.Equal(new[] { "stop", "stop" }, f.Audition.Log);
        Assert.False(f.Pane.HasStatus);
        Assert.False(f.Settings.IsPartComparisonPaneOpen);

        f.Audition.StopResult = false;
        f.Pane.Leave();
        Assert.Equal("Comparison_StopFailed", f.Pane.StatusKey);
        Assert.Contains(nameof(IDialogService.ShowAlertAsync), f.DialogState.Calls);

        f.Audition.StopResult = true;
        f.Audition.Log.Clear();
        f.Map.Initialize();
        Assert.Contains("stop", f.Audition.Log);
        Assert.Empty(f.Pane.KitOptions);
        Assert.Empty(f.Pane.Candidates);
        Assert.Null(f.Pane.SelectedReference);
    }

    [Fact]
    public void NoteOffFailure_IsShown()
    {
        using var f = new Fixture();
        f.Choose();
        f.Audition.NoteOffResult = false;

        f.Pane.NoteOffCommand.Execute(null);

        Assert.Equal("Comparison_StopFailed", f.Pane.StatusKey);
    }

    [Fact]
    public async Task AssignAndRelease_ReflectUndoRedo()
    {
        using var f = new Fixture();
        f.Choose();
        var row = f.Row(50);

        await f.Pane.ToggleAssignmentCommand.ExecuteAsync(row);
        Assert.Same(row, f.Row(50));
        Assert.Equal("Open", row.ArticulationName);
        Assert.DoesNotContain(nameof(IDialogService.ShowConfirmAsync), f.DialogState.Calls);

        f.Undo.Undo();
        Assert.Equal(string.Empty, row.ArticulationName);
        f.Undo.Redo();
        Assert.Equal("Open", row.ArticulationName);

        await f.Pane.ToggleAssignmentCommand.ExecuteAsync(row);
        Assert.Equal(0, row.KitPitch.ArticulationID);
    }

    [Theory]
    [InlineData(true, 1)]
    [InlineData(false, 3)]
    public async Task Overwrite_AsksFirst(bool answer, int expected)
    {
        using var f = new Fixture();
        f.Choose();
        f.DialogState.Answer = answer;

        await f.Pane.ToggleAssignmentCommand.ExecuteAsync(f.Row(51));

        Assert.Contains(nameof(IDialogService.ShowConfirmAsync), f.DialogState.Calls);
        Assert.Equal(expected, f.Row(51).KitPitch.ArticulationID);
    }

    [Theory]
    [InlineData("articulation")]
    [InlineData("kit")]
    [InlineData("pitch")]
    public async Task SelectionChangeWhileConfirming_CancelsAssignment(string change)
    {
        using var f = new Fixture();
        f.Choose();
        f.DialogState.Confirm = new TaskCompletionSource<bool?>();
        var pitch = f.Row(51).KitPitch;

        var assigning = f.Pane.ToggleAssignmentCommand.ExecuteAsync(f.Row(51));
        if (change == "articulation") f.Pane.SelectArticulation(f.Rim);
        else if (change == "kit") f.Pane.SelectedTarget = f.Pane.KitOptions[0];
        else pitch.ArticulationID = 2;
        int before = pitch.ArticulationID;
        f.DialogState.Confirm.SetResult(true);
        await assigning;

        Assert.Equal(before, pitch.ArticulationID);
        Assert.Equal("Comparison_SelectionChanged", f.Pane.StatusKey);
    }

    [Fact]
    public void StructureChanges_AreReflected()
    {
        using var f = new Fixture();
        f.Choose();
        var option = f.Pane.SelectedTarget;

        f.TargetPlugin.Name = "Renamed";
        Assert.Same(option, f.Pane.SelectedTarget);
        Assert.Equal("Renamed / Standard", option.DisplayName);

        f.Row(50).KitPitch.DisplayOrder = 100;
        Assert.Equal(new[] { 51, 50 }, f.Pane.Candidates.Select(x => x.Pitch));

        // Complementの変更は基準の解決結果に反映する
        f.Pane.SelectArticulation(f.Tap);
        Assert.Equal("38 Snare", f.Pane.ReferencePitchText);
        f.Tap.Complement = 0;
        Assert.Equal(-1, f.Pane.Comparison.ReferencePitch.Pitch);
        Assert.DoesNotContain("38", f.Pane.ReferencePitchText);

        f.Play();
        f.Map.Plugins.Remove(f.TargetPlugin);
        Assert.Null(f.Pane.SelectedTarget);
        Assert.Empty(f.Pane.Candidates);
        Assert.Single(f.Pane.KitOptions);
        Assert.Contains("cancel", f.Audition.Log);
    }

    [Fact]
    public void PartsViewModel_KeepsPaneAcrossParts_AndStopsOnLeave()
    {
        using var f = new Fixture();
        var factory = new PartPanelFactory(f.Map, f.Dialog, null, f.Undo, f.Settings);
        using var vm = new PartsViewModel(f.Map, f.Dialog, f.Undo, factory, f.Factory());
        vm.SelectedPart = f.Snare;
        var pane = vm.ContentViewModel.Comparison;
        pane.SelectedReference = pane.KitOptions[0];
        vm.ContentViewModel.SelectedArticulation = f.Open;
        Assert.Same(f.Open, pane.Comparison.SelectedArticulation);

        vm.SelectedPart = f.Brush;
        Assert.Same(pane, vm.ContentViewModel.Comparison);
        Assert.Null(pane.Comparison.SelectedArticulation);
        Assert.NotNull(pane.SelectedReference);

        f.Audition.Log.Clear();
        vm.OnNavigatedFrom();
        Assert.Equal(new[] { "stop" }, f.Audition.Log);
    }

    [Fact]
    public void RestoreProgram_ResendsOnlyWhenTheSoundSourceChanged()
    {
        var driver = new FakeDriver();
        var hub = new MidiOutHub(driver);
        using var midi = new MidiService(hub);
        var kit = new Kit { ProgramNumber = 32 };
        var plugin = new Plugin { MidiOutDevice = "Port A", PluginType = PluginType.XG };
        midi.SendProgramChange(plugin, kit);
        driver.Log.Clear();

        midi.RestoreProgram(plugin, kit);
        Assert.Empty(driver.Log);

        using (var lease = hub.Acquire("Port A"))
        {
            lease.Connection.SendProgram(10, 0, 0, 40);
        }

        driver.Log.Clear();
        midi.RestoreProgram(plugin, kit);
        Assert.Contains((0xC9 | (32 << 8)).ToString("X6"), driver.Log);
    }

    [Fact]
    public async Task View_TogglesPane_AndKeepsSelectionsWhenRecreated()
    {
        await HeadlessTestSession.Instance.Value.Dispatch(() =>
        {
            using var f = new Fixture();
            f.Settings.IsPartComparisonPaneOpen = false;
            using var snare = new PartPanelViewModel(f.Map, f.Dialog, null, f.Undo, f.Settings, f.Snare, f.Pane);
            var panel = new PartPanel { DataContext = snare };
            var window = new Window { Width = 1100, Height = 750, Content = panel };
            window.Show();
            try
            {
                Dispatcher.UIThread.RunJobs();
                var view = panel.GetVisualDescendants().OfType<ComparisonPane>().SingleOrDefault();
                Assert.False(view?.IsVisible == true);

                f.Pane.IsOpen = true;
                f.Pane.SelectedReference = f.Pane.KitOptions[0];
                f.Pane.SelectedTarget = f.Pane.KitOptions[1];
                snare.SelectedArticulation = f.Open;
                Dispatcher.UIThread.RunJobs();
                window.UpdateLayout();

                view = panel.GetVisualDescendants().OfType<ComparisonPane>().Single();
                Assert.True(view.IsVisible);
                Assert.Equal(440, view.Bounds.Width, 1.0);
                Assert.Same(f.Pane.SelectedReference, view.FindControl<ComboBox>("ReferenceKitBox").SelectedItem);
                Assert.Equal("38 Snare", view.FindControl<TextBlock>("ReferencePitchText").Text);
                Assert.Equal(2, view.GetVisualDescendants().OfType<VelocityButton>().Count());
                Assert.Empty(view.GetVisualDescendants().OfType<ButtonSound>());
                Assert.Empty(view.GetVisualDescendants().OfType<CheckBox>());
                Assert.Empty(view.GetVisualDescendants().OfType<Slider>());

                var toggle = panel.FindControl<ToggleButton>("ComparisonToggle");
                Assert.True(toggle.IsChecked);
                Assert.NotNull(ToolTip.GetTip(toggle));

                // Partの切替で画面の接続先が変わっても、基準Kitの選択は外れない
                using var brush = new PartPanelViewModel(f.Map, f.Dialog, null, f.Undo, f.Settings, f.Brush, f.Pane);
                panel.DataContext = brush;
                Dispatcher.UIThread.RunJobs();
                Assert.NotNull(f.Pane.SelectedReference);
                Assert.NotNull(f.Pane.SelectedTarget);

                // 狭い画面では収まる幅にするだけで、保存値は変えない
                window.Width = 560;
                Dispatcher.UIThread.RunJobs();
                window.UpdateLayout();
                Assert.True(view.Bounds.Width < 340);
                Assert.Equal(440, f.Pane.PaneWidth);
            }
            finally
            {
                window.Close();
            }
        }, CancellationToken.None);
    }

    [Theory]
    [InlineData(true, "articulation")]
    [InlineData(true, "representative")]
    [InlineData(true, "kit")]
    [InlineData(true, "targetKit")]
    [InlineData(true, "device")]
    [InlineData(true, "filter")]
    [InlineData(false, "articulation")]
    [InlineData(false, "kit")]
    [InlineData(false, "filter")]
    [InlineData(false, "removed")]
    public void DisplayChange_CancelsSoundingAndPendingAudition(bool reference, string change)
    {
        using var f = new Fixture();
        f.Choose();
        f.Audition.Pending = new TaskCompletionSource<AuditionResult>();
        f.Play(reference: reference);
        f.Audition.Log.Clear();

        switch (change)
        {
            case "articulation": f.Pane.SelectArticulation(f.Rim); break;
            case "representative":
                var pitches = f.ReferencePlugin.Kits[0].Pitches;
                pitches.Single(x => x.Pitch == 40).ArticulationID = f.Open.ID;
                pitches.Single(x => x.Pitch == 38).ArticulationID = 0;
                break;
            case "kit":
                if (reference) f.Pane.SelectedReference = f.Pane.KitOptions[1];
                else f.Pane.SelectedTarget = f.Pane.KitOptions[0];
                break;
            case "targetKit": f.Pane.SelectedTarget = f.Pane.KitOptions[0]; break;
            case "device": f.ReferencePlugin.MidiOutDevice = "Port C"; break;
            case "filter": f.Pane.FilterName = "brush"; break;
            case "removed": f.TargetPlugin.Kits[0].Pitches.Single(x => x.Pitch == 50).Name = ""; f.Pane.Refresh(); break;
        }

        Assert.Equal(new[] { "cancel" }, f.Audition.Log);
    }

    [Fact]
    public void UnrelatedChange_DoesNotCancel_AndCancelFailureIsShown()
    {
        using var f = new Fixture();
        f.Choose();
        f.Play();
        f.Audition.Log.Clear();

        f.TargetPlugin.Name = "Renamed";
        f.Pane.FilterName = "snare";
        Assert.Empty(f.Audition.Log);

        f.Audition.CancelResult = false;
        f.Pane.SelectArticulation(f.Rim);
        Assert.Equal("Comparison_StopFailed", f.Pane.StatusKey);
        Assert.DoesNotContain(nameof(IDialogService.ShowAlertAsync), f.DialogState.Calls);
    }

    [Fact]
    public void StopFailureOnLoad_StaysVisible()
    {
        using var f = new Fixture();
        f.Choose();
        f.Audition.StopResult = false;

        f.Map.Initialize();

        Assert.Equal("Comparison_StopFailed", f.Pane.StatusKey);
        Assert.Contains(nameof(IDialogService.ShowAlertAsync), f.DialogState.Calls);
    }

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public async Task LateStopFailure_WhileHidden_IsNotified(bool collapse)
    {
        using var f = new Fixture();
        f.Choose();
        f.Audition.Pending = new TaskCompletionSource<AuditionResult>();
        f.Play(reference: true);

        if (collapse) f.Pane.IsOpen = false;
        else f.Pane.Leave();
        Assert.False(f.Pane.HasStatus);
        f.Audition.Pending.SetResult(AuditionResult.StopFailed);
        await Task.Yield();

        Assert.Equal("Comparison_StopFailed", f.Pane.StatusKey);
        Assert.Single(f.DialogState.Calls, nameof(IDialogService.ShowAlertAsync));

        // 戻っても表示は残る
        if (collapse) f.Pane.IsOpen = true;
        else f.Pane.Enter();
        Assert.Equal("Comparison_StopFailed", f.Pane.StatusKey);
    }

    // アプリの登録内容から、比較ペインを持つPartsViewModelを組み立てられる
    [Fact]
    public async Task AppServices_ResolvePartsViewModelWithComparisonPane()
    {
        await HeadlessTestSession.Instance.Value.Dispatch(() =>
        {
            var services = new ServiceCollection();
            var context = new HostBuilderContext(new Dictionary<object, object>())
            {
                Configuration = new ConfigurationBuilder().Build(),
            };
            var app = RuntimeHelpers.GetUninitializedObject(typeof(QBDrumMap.App));
            typeof(QBDrumMap.App)
                .GetMethod("ConfigureServices", BindingFlags.NonPublic | BindingFlags.Instance)
                .Invoke(app, [context, services]);

            using var provider = services.BuildServiceProvider();
            using var vm = provider.GetRequiredService<PartsViewModel>();
            Assert.NotNull(vm.ContentViewModel.Comparison);
        }, CancellationToken.None);
    }

    [Fact]
    public void PaneLayoutSettings_AreSavedAndRestored()
    {
        var directory = Path.Combine(Path.GetTempPath(), "QBComparisonPaneTests", Guid.NewGuid().ToString("N"));
        var path = Path.Combine(directory, "Setting.toml");
        try
        {
            var first = new SettingService(new TomlSettingStore<AppSettings>(path), new NoTheme());
            first.Load();
            first.IsPartComparisonPaneOpen = true;
            first.PartComparisonPaneWidth = 512;
            first.Save();

            var second = new SettingService(new TomlSettingStore<AppSettings>(path), new NoTheme());
            second.Load();
            Assert.True(second.IsPartComparisonPaneOpen);
            Assert.Equal(512, second.PartComparisonPaneWidth);
        }
        finally
        {
            if (Directory.Exists(directory)) Directory.Delete(directory, recursive: true);
        }
    }

    // 仕切りのドラッグ、開閉、試聴ボタンの位置とCtrl、押したまま対象が消える操作を画面で確認する
    [Fact]
    public async Task View_SplitterSavesWidth_AndVelocityButtonPlaysByPositionAndCtrl()
    {
        await HeadlessTestSession.Instance.Value.Dispatch(async () =>
        {
            using var f = new Fixture();
            f.Choose();
            using var vm = new PartPanelViewModel(f.Map, f.Dialog, null, f.Undo, f.Settings, f.Snare, f.Pane);
            var panel = new PartPanel { DataContext = vm };
            var window = new Window { Width = 1100, Height = 750, Content = panel };
            window.Show();

            void Layout()
            {
                Dispatcher.UIThread.RunJobs();
                window.UpdateLayout();
            }

            Point Center(Visual visual)
                => visual.TranslatePoint(new Point(visual.Bounds.Width / 2, visual.Bounds.Height / 2), window).Value;

            try
            {
                vm.SelectedArticulation = f.Open;
                Layout();
                var view = panel.GetVisualDescendants().OfType<ComparisonPane>().Single();

                var splitter = panel.FindControl<GridSplitter>("ComparisonSplitter");
                var start = Center(splitter);
                window.MouseDown(start, MouseButton.Left);
                window.MouseMove(start.WithX(start.X - 60));
                window.MouseUp(start.WithX(start.X - 60), MouseButton.Left);
                Layout();
                Assert.Equal(500, f.Pane.PaneWidth, 2.0);
                f.Pane.IsOpen = false;
                Layout();
                f.Pane.IsOpen = true;
                Layout();
                Assert.Equal(500, view.Bounds.Width, 2.0);

                VelocityButton CandidateButton(int pitch) => view.GetVisualDescendants().OfType<VelocityButton>()
                    .Single(x => x.IsEffectivelyVisible && x.CommandParameter is CandidateRow row && row.Pitch == pitch);

                Point At(VelocityButton button, double x)
                    => button.TranslatePoint(new Point(x, button.Bounds.Height / 2), window).Value;

                IReadOnlyList<string> Click(Point point, RawInputModifiers pressed, RawInputModifiers released)
                {
                    f.Audition.Log.Clear();
                    window.MouseDown(point, MouseButton.Left, pressed);
                    window.MouseMove(point, released);
                    window.MouseUp(point, MouseButton.Left, released);
                    return f.Audition.Log.ToArray();
                }

                var candidate = CandidateButton(50);
                Assert.Equal(150, candidate.Bounds.Width, 1.0);
                Assert.NotNull(ToolTip.GetTip(candidate.FindControl<Button>("PlayButton")));
                const RawInputModifiers none = RawInputModifiers.None;
                const RawInputModifiers ctrl = RawInputModifiers.Control;

                // 両端は1と127、同じ位置は通常もCtrlも同じVelocity
                Assert.Equal(new[] { "on Port B/40 vs Port A 50 1", "off" }, Click(At(candidate, 1), none, none));
                Assert.Equal(new[] { "on Port B/40 vs Port A 50 127", "off" }, Click(At(candidate, 148), none, none));
                Assert.Equal(new[] { "on Port A/32 vs Port B 38 1", "off" }, Click(At(candidate, 1), ctrl, ctrl));
                Assert.Equal(new[] { "on Port A/32 vs Port B 38 127", "off" }, Click(At(candidate, 148), ctrl, ctrl));

                // 押している間のCtrlの変化では切り替えない
                Assert.Equal(new[] { "on Port B/40 vs Port A 50 64", "off" }, Click(At(candidate, 75), none, ctrl));
                Assert.Equal(new[] { "on Port A/32 vs Port B 38 64", "off" }, Click(At(candidate, 75), ctrl, none));

                // 押したまま行が消えた場合は止め、次も押せる
                var held = At(candidate, 75);
                f.Audition.Log.Clear();
                window.MouseDown(held, MouseButton.Left, ctrl);
                f.Pane.FilterName = "brush";
                Layout();
                Assert.Contains("cancel", f.Audition.Log);
                window.MouseUp(held, MouseButton.Left, ctrl);

                f.Pane.FilterName = string.Empty;
                Layout();
                Assert.Equal(new[] { "on Port B/40 vs Port A 50 64", "off" }, Click(At(CandidateButton(50), 75), none, none));

                // 割当ボタンは状態に応じたアイコンと説明を出す
                Button AssignButton() => view.GetVisualDescendants().OfType<Button>()
                    .Single(x => x.CommandParameter is CandidateRow row && row.Pitch == 50);
                int VisibleIcon() => AssignButton().GetVisualDescendants().OfType<PathIcon>().ToList().FindIndex(x => x.IsVisible);

                Assert.Equal(0, VisibleIcon());
                var tip = ToolTip.GetTip(AssignButton());
                await f.Pane.ToggleAssignmentCommand.ExecuteAsync(f.Row(50));
                Layout();
                Assert.Equal(1, VisibleIcon());
                Assert.NotEqual(tip, ToolTip.GetTip(AssignButton()));
            }
            finally
            {
                window.Close();
            }

            return true;
        }, CancellationToken.None);
    }

    // 基準と比較対象が同じKit・同じPitchでも、候補の試聴は候補として扱う
    [Fact]
    public void CandidateRemoval_Cancels_WhenKitAndPitchMatchReference()
    {
        using var f = new Fixture();
        f.Choose();
        f.Pane.SelectedReference = f.Pane.KitOptions[1];
        f.Pane.SelectArticulation(f.Tap);
        Assert.Equal(51, f.Pane.Comparison.ReferencePitch.Pitch);
        f.Play(51);
        f.Audition.Log.Clear();

        f.Pane.FilterName = "snare";

        Assert.Equal(new[] { "cancel" }, f.Audition.Log);
    }

    // 相手側の変更で比較できなくなった場合も、鳴っている音と準備中の要求を止める
    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public void Restriction_FromTheOtherSide_Cancels(bool reference)
    {
        using var f = new Fixture();
        f.Choose();
        f.Audition.Pending = new TaskCompletionSource<AuditionResult>();
        f.Play(reference: reference);
        f.Audition.Log.Clear();

        var other = reference ? f.TargetPlugin : f.ReferencePlugin;
        other.PluginType = PluginType.GS;
        other.MidiOutDevice = reference ? "Port A" : "Port B";

        Assert.True(f.Pane.IsRestricted);
        Assert.Equal(new[] { "cancel" }, f.Audition.Log);
    }

    [Theory]
    [InlineData(-10, 1)]
    [InlineData(0, 1)]
    [InlineData(4, 1)]
    [InlineData(75, 64)]
    [InlineData(146, 127)]
    [InlineData(200, 127)]
    public void Velocity_IsDecidedByTheHorizontalPosition(double x, int expected)
        => Assert.Equal(expected, VelocityButton.ToVelocity(x, 150));

    // 表示中も隣のツールバーボタンと同じ配色にして、開閉はアイコンの形で示す
    [Fact]
    public async Task View_ComparisonToggle_UsesToolbarColors_AndShowsStateByIcon()
    {
        await HeadlessTestSession.Instance.Value.Dispatch(() =>
        {
            using var f = new Fixture();
            using var vm = new PartPanelViewModel(f.Map, f.Dialog, null, f.Undo, f.Settings, f.Snare, f.Pane);
            var panel = new PartPanel { DataContext = vm };
            var window = new Window { Width = 1100, Height = 600, Content = panel };
            window.Show();
            try
            {
                var toggle = panel.FindControl<ToggleButton>("ComparisonToggle");

                (string Background, string Foreground) Colors(Button button)
                {
                    var presenter = button.GetVisualDescendants().OfType<ContentPresenter>().First(x => x.Name == "PART_ContentPresenter");
                    return (presenter.Background?.ToString(), presenter.Foreground?.ToString());
                }

                int VisibleIcon() => toggle.GetVisualDescendants().OfType<PathIcon>().ToList().FindIndex(x => x.IsVisible);

                foreach (var open in new[] { true, false })
                {
                    f.Pane.IsOpen = open;
                    Dispatcher.UIThread.RunJobs();
                    window.UpdateLayout();

                    var neighbor = panel.GetVisualDescendants().OfType<Button>()
                        .First(x => x.Classes.Contains("CommandPanel") && x.IsEffectivelyEnabled);
                    Assert.Equal(open, toggle.IsChecked);
                    Assert.Equal(Colors(neighbor), Colors(toggle));
                    Assert.Equal(open ? 1 : 0, VisibleIcon());
                    Assert.Equal(neighbor.Bounds.Size, toggle.Bounds.Size);
                    Assert.NotNull(ToolTip.GetTip(toggle));
                }
            }
            finally
            {
                window.Close();
            }
        }, CancellationToken.None);
    }

    // 候補の縦スクロールバーは、行の右端の割当ボタンに重ならない
    [Theory]
    [InlineData(2)]
    [InlineData(60)]
    public async Task View_AssignButton_IsNotCoveredByTheScrollBar(int rows)
    {
        await HeadlessTestSession.Instance.Value.Dispatch(() =>
        {
            using var f = new Fixture();
            for (int i = 0; i < rows - 2; i++)
            {
                f.TargetPlugin.Kits[0].Pitches.Add(new KitPitch { Pitch = 60 + i, Name = "Extra " + i, DisplayOrder = 61 + i });
            }

            using var vm = new PartPanelViewModel(f.Map, f.Dialog, null, f.Undo, f.Settings, f.Snare, f.Pane);
            var panel = new PartPanel { DataContext = vm };
            var window = new Window { Width = 1100, Height = 600, Content = panel };
            window.Show();
            try
            {
                f.Choose();
                vm.SelectedArticulation = f.Open;

                foreach (var (windowWidth, paneWidth) in new[] { (1100, 440d), (640, 440d), (1100, 600d), (1100, 360d) })
                {
                    window.Width = windowWidth;
                    f.Pane.PaneWidth = paneWidth;
                    f.Pane.IsOpen = false;
                    f.Pane.IsOpen = true;
                    for (int i = 0; i < 2; i++)
                    {
                        Dispatcher.UIThread.RunJobs();
                        window.UpdateLayout();
                    }

                    var grid = panel.GetVisualDescendants().OfType<ComparisonPane>().Single().FindControl<DataGrid>("CandidatesGrid");
                    Rect InGrid(Visual visual) => new(visual.TranslatePoint(new Point(0, 0), grid).Value, visual.Bounds.Size);

                    var scrollBar = grid.GetVisualDescendants().OfType<ScrollBar>().Single(x => x.Name == "PART_VerticalScrollbar");
                    var assign = grid.GetVisualDescendants().OfType<Button>()
                        .First(x => x.IsEffectivelyVisible && x.CommandParameter is CandidateRow row && row.Pitch == 50);
                    var bounds = InGrid(assign);

                    Assert.Equal(rows > 10, scrollBar.IsVisible);
                    double limit = scrollBar.IsVisible ? InGrid(scrollBar).Left : grid.Bounds.Width;
                    Assert.True(bounds.Right <= limit, $"window={windowWidth} pane={paneWidth} button={bounds} limit={limit}");

                    // ボタンの右端を実際に押して、割当が切り替わる
                    var pitch = f.Row(50).KitPitch;
                    int before = pitch.ArticulationID;
                    window.CaptureRenderedFrame();
                    var edge = assign.TranslatePoint(new Point(assign.Bounds.Width - 2, assign.Bounds.Height / 2), window).Value;
                    window.MouseDown(edge, MouseButton.Left);
                    window.MouseUp(edge, MouseButton.Left);
                    Dispatcher.UIThread.RunJobs();
                    Assert.NotEqual(before, pitch.ArticulationID);
                }
            }
            finally
            {
                window.Close();
            }
        }, CancellationToken.None);
    }

    // 警告の文字は、ライトとダークのどちらの背景でも読める
    [Theory]
    [InlineData(false, "#FFFFFF")]
    [InlineData(true, "#292D33")]
    public async Task View_WarningText_IsReadableInBothThemes(bool dark, string background)
    {
        await HeadlessTestSession.Instance.Value.Dispatch(() =>
        {
            using var f = new Fixture();
            using var vm = new PartPanelViewModel(f.Map, f.Dialog, null, f.Undo, f.Settings, f.Snare, f.Pane);
            var window = new Window
            {
                Width = 1000,
                Height = 600,
                RequestedThemeVariant = dark ? ThemeVariant.Dark : ThemeVariant.Light,
                Content = new PartPanel { DataContext = vm },
            };
            window.Show();
            try
            {
                Dispatcher.UIThread.RunJobs();
                var view = window.GetVisualDescendants().OfType<ComparisonPane>().Single();

                static double Luminance(Color color)
                {
                    static double Channel(byte value)
                    {
                        double s = value / 255.0;
                        return s <= 0.03928 ? s / 12.92 : Math.Pow((s + 0.055) / 1.055, 2.4);
                    }

                    return (0.2126 * Channel(color.R)) + (0.7152 * Channel(color.G)) + (0.0722 * Channel(color.B));
                }

                foreach (var name in new[] { "RestrictedText", "StatusText" })
                {
                    var brush = Assert.IsAssignableFrom<ISolidColorBrush>(view.FindControl<TextBlock>(name).Foreground);
                    double text = Luminance(brush.Color);
                    double back = Luminance(Color.Parse(background));
                    double contrast = (Math.Max(text, back) + 0.05) / (Math.Min(text, back) + 0.05);

                    // 通常の大きさの文字に必要とされる比(WCAG AA)
                    Assert.True(contrast >= 4.5, $"{name} {brush.Color} contrast={contrast:0.00}");
                }
            }
            finally
            {
                window.Close();
            }
        }, CancellationToken.None);
    }
}
