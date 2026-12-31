#nullable disable
using System.Reflection;
using System.Runtime.CompilerServices;
using Avalonia;
using Avalonia.Input;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Hosting;
using libQBAvalonia.Settings;
using QBDrumMap.Models;
using Avalonia.Controls;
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

        public MidiService Midi { get; } = new(new MidiOutHub(new FakeDriver()));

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

        public ComparisonPaneFactory Factory() => new(Map, Undo, Dialog, Settings, Midi, Audition);

        public void Choose()
        {
            Pane.SelectedReference = Pane.KitOptions[0];
            Pane.SelectedTarget = Pane.KitOptions[1];
            Pane.SelectArticulation(Open);
            Audition.Log.Clear();
        }

        public CandidateRow Row(int pitch) => Pane.Candidates.Single(x => x.Pitch == pitch);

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
            Midi.Dispose();
        }
    }

    [Fact]
    public void Pane_ShowsReferenceAndCandidates_AndFollowsArticulation()
    {
        using var f = new Fixture();
        f.Choose();

        Assert.Equal(38, f.Pane.SelectedReferencePitch.Pitch);
        Assert.Equal(new[] { 50, 51 }, f.Pane.Candidates.Select(x => x.Pitch));
        Assert.Equal("Tap", f.Row(51).ArticulationName);

        // TapはBrushに直接割当がある比較対象と、割当がなくComplementから補う基準で結果が分かれる
        f.Pane.SelectArticulation(f.Tap);
        Assert.Equal(38, f.Pane.SelectedReferencePitch.Pitch);
        Assert.False(f.Pane.IsPinned);

        f.Pane.FilterName = "brush";
        Assert.Equal(new[] { 51 }, f.Pane.Candidates.Select(x => x.Pitch));
        f.Pane.FilterName = string.Empty;
        f.Pane.IsUnassignedOnly = true;
        Assert.Equal(new[] { 50 }, f.Pane.Candidates.Select(x => x.Pitch));
    }

    [Fact]
    public void ReferencePitch_CanBePinned()
    {
        using var f = new Fixture();
        f.Choose();

        f.Pane.SelectedReferencePitch = f.Pane.ReferencePitchOptions.Single(x => x.Pitch == 40);
        Assert.True(f.Pane.IsPinned);
        f.Pane.SelectArticulation(f.Rim);
        Assert.Equal(40, f.Pane.SelectedReferencePitch.Pitch);

        f.Pane.IsPinned = false;
        f.Pane.SelectArticulation(f.Open);
        Assert.Equal(38, f.Pane.SelectedReferencePitch.Pitch);
    }

    [Fact]
    public void Audition_SendsEachSideWithCounterpartAndSharedVelocity()
    {
        using var f = new Fixture();
        f.Choose();
        f.Pane.Velocity = 90;

        f.Pane.NoteOnReferenceCommand.Execute(null);
        f.Pane.NoteOffCommand.Execute(null);
        f.Pane.NoteOnCandidateCommand.Execute(f.Row(50));

        Assert.Equal(new[] { "on Port A/32 vs Port B 38 90", "off", "on Port B/40 vs Port A 50 90" }, f.Audition.Log);
        Assert.Equal(90, f.Midi.SoundCheckVelocity);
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

        f.Pane.NoteOnReferenceCommand.Execute(null);
        Assert.Equal(key, f.Pane.StatusKey);

        f.Audition.Result = AuditionResult.Played;
        f.Pane.NoteOnReferenceCommand.Execute(null);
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
        Assert.False(f.Pane.CanPlayReference);
        f.Pane.NoteOnCandidateCommand.Execute(f.Row(50));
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
        Assert.Equal(38, f.Pane.SelectedReferencePitch.Pitch);
        f.Tap.Complement = 0;
        Assert.Null(f.Pane.SelectedReferencePitch);
        Assert.False(f.Pane.CanPlayReference);

        f.Pane.NoteOnCandidateCommand.Execute(f.Row(50));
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
                Assert.Equal(38, ((KitPitch)view.FindControl<ComboBox>("ReferencePitchBox").SelectedItem).Pitch);
                Assert.False(view.FindControl<CheckBox>("PinCheckBox").IsChecked);
                Assert.Equal(3, view.GetVisualDescendants().OfType<ButtonSound>().Count());

                // Partの切替で画面の接続先が変わっても、基準Kitの選択は外れない
                using var brush = new PartPanelViewModel(f.Map, f.Dialog, null, f.Undo, f.Settings, f.Brush, f.Pane);
                panel.DataContext = brush;
                Dispatcher.UIThread.RunJobs();
                Assert.NotNull(f.Pane.SelectedReference);
                Assert.NotNull(f.Pane.SelectedTarget);
                Assert.False(f.Pane.IsPinned);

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
    [InlineData(true, "pitch")]
    [InlineData(true, "pin")]
    [InlineData(true, "kit")]
    [InlineData(true, "device")]
    [InlineData(false, "articulation")]
    [InlineData(false, "kit")]
    [InlineData(false, "filter")]
    [InlineData(false, "removed")]
    public void DisplayChange_CancelsSoundingAndPendingAudition(bool reference, string change)
    {
        using var f = new Fixture();
        f.Choose();
        f.Audition.Pending = new TaskCompletionSource<AuditionResult>();
        if (reference) f.Pane.NoteOnReferenceCommand.Execute(null);
        else f.Pane.NoteOnCandidateCommand.Execute(f.Row(50));
        f.Audition.Log.Clear();

        switch (change)
        {
            case "articulation": f.Pane.SelectArticulation(f.Rim); break;
            case "pitch": f.Pane.SelectedReferencePitch = f.Pane.ReferencePitchOptions.Single(x => x.Pitch == 40); break;
            case "pin": f.Pane.IsPinned = true; break;
            case "kit":
                if (reference) f.Pane.SelectedReference = f.Pane.KitOptions[1];
                else f.Pane.SelectedTarget = f.Pane.KitOptions[0];
                break;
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
        f.Pane.NoteOnCandidateCommand.Execute(f.Row(50));
        f.Audition.Log.Clear();

        f.Pane.Velocity = 80;
        f.TargetPlugin.Name = "Renamed";
        f.Pane.FilterName = "snare";
        f.Pane.IsPinned = true;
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
        f.Pane.NoteOnReferenceCommand.Execute(null);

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

    // 仕切りのドラッグ、開閉、試聴ボタンを押したまま対象が消える操作を画面で確認する
    [Fact]
    public async Task View_SplitterSavesWidth_AndRemovedButtonDoesNotStayPressed()
    {
        await HeadlessTestSession.Instance.Value.Dispatch(() =>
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

                ButtonSound CandidateButton(int pitch) => view.GetVisualDescendants().OfType<ButtonSound>()
                    .Single(x => x.IsEffectivelyVisible && x.CommandParameter is CandidateRow row && row.Pitch == pitch);

                var held = Center(CandidateButton(50));
                f.Audition.Log.Clear();
                window.MouseDown(held, MouseButton.Left);
                f.Pane.FilterName = "brush";
                Layout();
                Assert.Contains("cancel", f.Audition.Log);
                window.MouseUp(held, MouseButton.Left);

                f.Pane.FilterName = string.Empty;
                Layout();
                f.Audition.Log.Clear();
                var again = Center(CandidateButton(50));
                window.MouseDown(again, MouseButton.Left);
                window.MouseUp(again, MouseButton.Left);
                Assert.Equal(new[] { "on Port B/40 vs Port A 50 100", "off" }, f.Audition.Log);

                // 基準の試聴ボタンは、押している間に使えなくなっても次に押せる
                var referenceButton = view.FindControl<ButtonSound>("ReferencePlayButton");
                var reference = Center(referenceButton);
                window.MouseDown(reference, MouseButton.Left);
                f.Pane.SelectArticulation(null);
                Layout();
                Assert.False(referenceButton.IsEffectivelyEnabled);
                window.MouseUp(reference, MouseButton.Left);
                f.Pane.SelectArticulation(f.Open);
                Layout();
                f.Audition.Log.Clear();
                window.MouseDown(reference, MouseButton.Left);
                window.MouseUp(reference, MouseButton.Left);
                Assert.Equal(new[] { "on Port A/32 vs Port B 38 100", "off" }, f.Audition.Log);
            }
            finally
            {
                window.Close();
            }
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
        Assert.Equal(51, f.Pane.SelectedReferencePitch.Pitch);
        f.Pane.NoteOnCandidateCommand.Execute(f.Row(51));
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
        if (reference) f.Pane.NoteOnReferenceCommand.Execute(null);
        else f.Pane.NoteOnCandidateCommand.Execute(f.Row(50));
        f.Audition.Log.Clear();

        var other = reference ? f.TargetPlugin : f.ReferencePlugin;
        other.PluginType = PluginType.GS;
        other.MidiOutDevice = reference ? "Port A" : "Port B";

        Assert.True(f.Pane.IsRestricted);
        Assert.Equal(new[] { "cancel" }, f.Audition.Log);
    }
}
