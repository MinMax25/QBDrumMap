#nullable disable
using Microsoft.Extensions.DependencyInjection;
using QBDrumMap.Class.MapModels;
using QBDrumMap.Contracts.Services;
using QBDrumMap.Services;

namespace UnitTest;

public class MidiOutputSharingTests
{
    private const string Port = "Port A";
    private const string GmOff = "F07E7F0902F7";
    private const string XgOn = "F043104C00007E00F7";

    // Note On/Off はチャンネル10
    private const uint NoteOn38 = 0x642699;
    private const uint NoteOff38 = 0x642689;

    private sealed class FakeDriver : IMidiOutDriver
    {
        public List<FakePort> Opened { get; } = new();

        public bool CanOpen { get; set; } = true;

        public FakePort Last => Opened[^1];

        public IMidiOutPort Open(string deviceName)
        {
            if (!CanOpen)
            {
                return null;
            }

            var port = new FakePort();
            Opened.Add(port);
            return port;
        }
    }

    private sealed class FakePort : IMidiOutPort
    {
        public List<string> Log { get; } = new();

        public bool IsDisposed { get; private set; }

        public bool FailShort { get; set; }

        public bool FailSysEx { get; set; }

        public bool SendShort(uint message)
        {
            if (FailShort || FailStatuses.Contains((int)(message & 0xF0)) || FailWhen?.Invoke(message) == true
                || ((message & 0xF0) == 0x80 && FailNoteOffCount-- > 0))
            {
                return false;
            }

            Log.Add(message.ToString("X6"));
            return true;
        }

        public Task<bool> SendSysExAsync(byte[] data)
        {
            Log.Add(Convert.ToHexString(data));
            return PendingSysEx?.Task ?? Task.FromResult(!FailSysEx);
        }

        // nullでなければ、SysExの完了をテストから制御する
        public TaskCompletionSource<bool> PendingSysEx { get; set; }

        // 指定した状態バイトの短いメッセージだけを失敗させる
        public HashSet<int> FailStatuses { get; } = new();

        public Func<uint, bool> FailWhen { get; set; }

        // 指定した回数だけNote Offを失敗させる
        public int FailNoteOffCount { get; set; }

        public void Reset() => Log.Add("reset");

        public void Dispose() => IsDisposed = true;
    }

    private static string Hex(uint message) => message.ToString("X6");

    // XG Jazz Kit相当(ch10、MSB 127、PG 32)
    private static AuditionTarget Target(PluginType type = PluginType.XG, int program = 32, string device = Port, int channel = 10)
        => new(device, channel, type, 127, 0, program);

    private static (FakeDriver Driver, MidiOutHub Hub, MidiAuditionService Service) Create(Func<TimeSpan, Task> delay = null)
    {
        var driver = new FakeDriver();
        var hub = new MidiOutHub(driver);
        return (driver, hub, new MidiAuditionService(hub, delay ?? (_ => Task.CompletedTask)));
    }

    private static List<string> Program(int program) => new() { "7F00B9", "0020B9", Hex((uint)(0xC9 | (program << 8))) };

    [Fact]
    public async Task FirstNote_SendsResetProgramAndNoteOn_ThenOnlyNoteOn()
    {
        var (driver, _, service) = Create();

        Assert.Equal(AuditionResult.Played, await service.NoteOnAsync(Target(), null, 38, 100));
        service.NoteOff();
        Assert.Equal(
            new[] { GmOff, XgOn }.Concat(Program(32)).Append(Hex(NoteOn38)).Append(Hex(NoteOff38)),
            driver.Last.Log);

        driver.Last.Log.Clear();
        await service.NoteOnAsync(Target(), null, 38, 100);
        Assert.Equal(new[] { Hex(NoteOn38) }, driver.Last.Log);
    }

    [Fact]
    public async Task SharedPort_ResendsProgramOnly_AndStopsPreviousNote()
    {
        var (driver, _, service) = Create();
        await service.NoteOnAsync(Target(), Target(program: 40), 38, 100);
        driver.Last.Log.Clear();

        await service.NoteOnAsync(Target(program: 40), Target(), 38, 100);

        Assert.Equal(new[] { Hex(NoteOff38) }.Concat(Program(40)).Append(Hex(NoteOn38)), driver.Last.Log);
        Assert.Single(driver.Opened);
    }

    [Fact]
    public async Task SwitchingDevice_SendsNoteOffToOriginalDevice()
    {
        var (driver, _, service) = Create();
        await service.NoteOnAsync(Target(), null, 38, 100);

        await service.NoteOnAsync(Target(device: "Port B"), null, 40, 100);

        Assert.Equal(Hex(NoteOff38), driver.Opened[0].Log[^1]);
        Assert.DoesNotContain(Hex(NoteOff38), driver.Opened[1].Log);
    }

    [Fact]
    public async Task DifferentTypesOnSamePort_AreRestricted()
    {
        var (driver, _, service) = Create();

        Assert.False(service.CanCompare(Target(), Target(PluginType.GS)));
        Assert.True(service.CanCompare(Target(), Target(PluginType.GS, device: "Port B")));
        Assert.Equal(AuditionResult.Restricted, await service.NoteOnAsync(Target(), Target(PluginType.GS), 38, 100));
        Assert.Empty(driver.Opened);
    }

    [Fact]
    public async Task PluginTypeNone_SendsNoReset()
    {
        var (driver, _, service) = Create();

        await service.NoteOnAsync(Target(PluginType.None), null, 38, 100);

        Assert.Equal(Program(32).Append(Hex(NoteOn38)), driver.Last.Log);
    }

    [Fact]
    public async Task ReleaseDuringResetWait_PlaysThenStopsImmediately()
    {
        var wait = new TaskCompletionSource();
        var (driver, _, service) = Create(_ => wait.Task);
        var playing = service.NoteOnAsync(Target(), null, 38, 100);
        Assert.False(playing.IsCompleted);
        Assert.Equal(new[] { GmOff, XgOn }, driver.Last.Log);

        service.NoteOff();
        wait.SetResult();

        Assert.Equal(AuditionResult.Played, await playing);
        Assert.Equal(new[] { Hex(NoteOn38), Hex(NoteOff38) }, driver.Last.Log.TakeLast(2));
    }

    [Fact]
    public async Task StopAllDuringResetWait_CancelsNoteAndClosesDevice()
    {
        var wait = new TaskCompletionSource();
        var (driver, _, service) = Create(_ => wait.Task);
        var playing = service.NoteOnAsync(Target(), null, 38, 100);

        service.StopAll();
        wait.SetResult();

        Assert.Equal(AuditionResult.Cancelled, await playing);
        Assert.DoesNotContain(Hex(NoteOn38), driver.Last.Log);
        Assert.True(driver.Last.IsDisposed);
    }

    [Fact]
    public async Task Dispose_SendsNoteOffAndClosesDevice()
    {
        var (driver, _, service) = Create();
        await service.NoteOnAsync(Target(), null, 38, 100);

        service.Dispose();

        Assert.Equal(Hex(NoteOff38), driver.Last.Log[^1]);
        Assert.True(driver.Last.IsDisposed);
        Assert.Equal(AuditionResult.Unavailable, await service.NoteOnAsync(Target(), null, 38, 100));
    }

    [Fact]
    public async Task ShortSendFailure_DiscardsDevice_AndNextNoteReopensAndResets()
    {
        var (driver, _, service) = Create();
        await service.NoteOnAsync(Target(), null, 38, 100);
        driver.Last.FailShort = true;

        // 前の音を止められないため、この要求では発音せず、接続はresetして閉じる
        Assert.Equal(AuditionResult.StopFailed, await service.NoteOnAsync(Target(), null, 38, 100));
        Assert.Equal("reset", driver.Last.Log[^1]);
        Assert.True(driver.Last.IsDisposed);

        Assert.Equal(AuditionResult.Played, await service.NoteOnAsync(Target(), null, 38, 100));
        Assert.Equal(2, driver.Opened.Count);
        Assert.Contains(XgOn, driver.Last.Log);
    }

    [Fact]
    public async Task SysExFailure_DoesNotPlayNote()
    {
        var (driver, hub, service) = Create();
        using var lease = hub.Acquire(Port);
        driver.Last.FailSysEx = true;

        Assert.Equal(AuditionResult.Failed, await service.NoteOnAsync(Target(), null, 38, 100));

        Assert.DoesNotContain(Hex(NoteOn38), driver.Last.Log);
        Assert.Null(lease.Connection.ResetType);
    }

    [Fact]
    public async Task OpenFailure_IsUnavailable()
    {
        var (driver, _, service) = Create();
        driver.CanOpen = false;

        Assert.Equal(AuditionResult.Unavailable, await service.NoteOnAsync(Target(), null, 38, 100));
    }

    [Fact]
    public void Hub_SharesConnection_AndClosesAfterLastRelease()
    {
        var driver = new FakeDriver();
        using var hub = new MidiOutHub(driver);
        var first = hub.Acquire(Port);
        var second = hub.Acquire(Port);

        Assert.Same(first.Connection, second.Connection);
        first.Dispose();
        first.Dispose();
        Assert.False(driver.Last.IsDisposed);
        second.Dispose();
        Assert.True(driver.Last.IsDisposed);
    }

    private static (Plugin Plugin, Kit Kit) XgPlugin()
    {
        var kit = new Kit { ID = 1, Name = "Jazz", BankSelectMSB = 127, ProgramNumber = 32 };
        return (new Plugin { ID = 1, Name = "XG", PluginType = PluginType.XG, MidiOutDevice = Port }, kit);
    }

    [Fact]
    public void MidiService_KeepsProgramChangeAndSoundCheckContract()
    {
        var driver = new FakeDriver();
        using var hub = new MidiOutHub(driver);
        using var midi = new MidiService(hub);
        var (plugin, kit) = XgPlugin();

        midi.SendProgramChange(plugin, kit);
        Assert.Equal("Connected", midi.MidiOutDevState);
        Assert.Equal(new[] { GmOff, XgOn }.Concat(Program(32)), driver.Last.Log);

        driver.Last.Log.Clear();
        midi.SendNoteOn(38);
        Assert.Empty(driver.Last.Log);

        midi.MidiThruEnabled = true;
        midi.SendNoteOn(38);
        midi.SendNoteOff(38);
        Assert.Equal(new[] { Hex(NoteOn38), Hex(NoteOff38) }, driver.Last.Log);

        midi.MidiOutDevice = string.Empty;
        Assert.True(driver.Last.IsDisposed);
        Assert.Equal("Not Connected", midi.MidiOutDevState);
    }

    [Fact]
    public async Task Audition_SharesPortWithMidiService_AndSeesItsState()
    {
        var (driver, hub, service) = Create();
        using var midi = new MidiService(hub);
        var (plugin, kit) = XgPlugin();
        midi.SendProgramChange(plugin, kit);
        driver.Last.Log.Clear();

        // Plugin画面側が送った状態と同じなら再送しない。MidiThruEnabledが偽でも鳴る
        await service.NoteOnAsync(AuditionTarget.From(plugin, kit), null, 38, 100);

        Assert.Equal(new[] { Hex(NoteOn38) }, driver.Last.Log);
        Assert.Single(driver.Opened);

        // Plugin画面が出力を手放しても、試聴側が使う間は閉じない
        midi.MidiOutDevice = string.Empty;
        Assert.False(driver.Last.IsDisposed);
        service.StopAll();
        Assert.True(driver.Last.IsDisposed);
    }

    [Fact]
    public void DiRegistration_SharesOneHubBetweenSoundCheckAndAudition()
    {
        var services = new ServiceCollection();
        DIAttributeRegistrar.Register(services, new[]
        {
            typeof(WinMmMidiOutDriver), typeof(MidiOutHub), typeof(MidiService), typeof(MidiAuditionService),
        });
        using var provider = services.BuildServiceProvider(validateScopes: true);

        Assert.IsType<MidiService>(provider.GetRequiredService<IMidiService>());
        Assert.IsType<MidiAuditionService>(provider.GetRequiredService<IMidiAuditionService>());
        Assert.Same(provider.GetRequiredService<MidiOutHub>(), provider.GetRequiredService<MidiOutHub>());
        Assert.IsType<WinMmMidiOutDriver>(provider.GetRequiredService<IMidiOutDriver>());
    }

    [Fact]
    public async Task SameTypeResetDuringWait_DoesNotPlayOnOldWait()
    {
        var waits = new List<TaskCompletionSource>();
        var (driver, hub, service) = Create(_ =>
        {
            waits.Add(new TaskCompletionSource());
            return waits[^1].Task;
        });
        using var lease = hub.Acquire(Port);
        var playing = service.NoteOnAsync(Target(), null, 38, 100);

        // 待機中にPlugin画面が同じ種別のResetを送る
        lease.Connection.SendProgramChange(PluginType.XG, 10, 127, 0, 0);
        waits[0].SetResult();

        Assert.False(playing.IsCompleted);
        Assert.DoesNotContain(Hex(NoteOn38), driver.Last.Log);
        Assert.Equal(2, waits.Count);

        waits[1].SetResult();
        Assert.Equal(AuditionResult.Played, await playing);
        Assert.Equal(Program(32).Append(Hex(NoteOn38)), driver.Last.Log.TakeLast(4));
        Assert.Single(driver.Last.Log, x => x == Hex(NoteOn38));
    }

    [Fact]
    public async Task SettleTime_StartsWhenSysExCompletes()
    {
        var driver = new FakeDriver();
        var now = new DateTime(2026, 1, 1);
        using var hub = new MidiOutHub(driver, () => now);
        var delays = new List<TimeSpan>();
        using var service = new MidiAuditionService(hub, x =>
        {
            delays.Add(x);
            return Task.CompletedTask;
        });
        using var lease = hub.Acquire(Port);
        var sending = new TaskCompletionSource<bool>(TaskCreationOptions.RunContinuationsAsynchronously);
        driver.Last.PendingSysEx = sending;

        var playing = service.NoteOnAsync(Target(), null, 38, 100);
        Assert.DoesNotContain(Hex(NoteOn38), driver.Last.Log);

        now = now.AddSeconds(1);
        sending.SetResult(true);

        Assert.Equal(AuditionResult.Played, await playing);
        Assert.Equal(new[] { MidiOutConnection.ResetSettleTime }, delays);
    }

    [Fact]
    public async Task ConcurrentSends_KeepRecordedStateEqualToLastSentProgram()
    {
        var (driver, hub, _) = Create();
        using var lease = hub.Acquire(Port);

        await Task.WhenAll(Enumerable.Range(0, 200).Select(i => Task.Run(
            () => lease.Connection.SendProgramChange(PluginType.XG, 10, 127, 0, i % 2))));

        // 1回分の送信(SysEx 2件とProgram Change 3件)が他と混ざらない
        var blocks = driver.Last.Log.Chunk(5).ToList();
        Assert.Equal(200, blocks.Count);
        Assert.All(blocks, x => Assert.Equal(new[] { GmOff, XgOn }, x.Take(2)));
        Assert.All(blocks, x => Assert.StartsWith("00", x[4]));

        int last = Convert.ToInt32(blocks[^1][4], 16) >> 8;
        int generation = await lease.Connection.WaitUntilReadyAsync(_ => Task.CompletedTask);
        driver.Last.Log.Clear();
        Assert.True(lease.Connection.TryPlay(generation, PluginType.XG, 10, 127, 0, last, 38, 100));
        Assert.Equal(new[] { Hex(NoteOn38) }, driver.Last.Log);
    }

    [Fact]
    public async Task NoteOffFailure_FallsBackToAllNotesOff()
    {
        var (driver, _, service) = Create();
        await service.NoteOnAsync(Target(), null, 38, 100);
        driver.Last.FailStatuses.Add(0x80);
        driver.Last.Log.Clear();

        Assert.True(service.NoteOff());

        Assert.Equal(new[] { "007BB9" }, driver.Last.Log);
    }

    [Fact]
    public async Task NoteOffFailure_IsReported_AndUnsharedPortIsResetOnClose()
    {
        var (driver, _, service) = Create();
        await service.NoteOnAsync(Target(), null, 38, 100);
        driver.Last.FailShort = true;

        Assert.False(service.NoteOff());

        // 共有していない接続は、閉じる時にresetで止める
        Assert.False(service.StopAll());
        Assert.Equal("reset", driver.Last.Log[^1]);
        Assert.True(driver.Last.IsDisposed);
    }

    [Fact]
    public async Task NoteOffFailure_OnSharedPort_DoesNotResetOtherUser()
    {
        var (driver, hub, service) = Create();
        using var other = hub.Acquire(Port);
        await service.NoteOnAsync(Target(), null, 38, 100);
        driver.Last.FailShort = true;

        Assert.False(service.StopAll());
        Assert.DoesNotContain("reset", driver.Last.Log);
        Assert.True(other.Connection.HasStuckNotes);

        driver.Last.FailShort = false;
        driver.Last.Log.Clear();
        await service.NoteOnAsync(Target(), null, 40, 100);

        Assert.Equal("002689", driver.Last.Log.First(x => x.EndsWith("2689")));
        Assert.False(other.Connection.HasStuckNotes);
    }

    [Fact]
    public async Task CancelledRequest_DoesNotDisposeConnectionOfNextRequest()
    {
        var waits = new List<TaskCompletionSource>();
        var (driver, _, service) = Create(_ =>
        {
            waits.Add(new TaskCompletionSource());
            return waits[^1].Task;
        });
        var first = service.NoteOnAsync(Target(), null, 38, 100);
        var second = service.NoteOnAsync(Target(), null, 40, 100);

        waits.ForEach(x => x.SetResult());

        Assert.Equal(AuditionResult.Cancelled, await first);
        Assert.Equal(AuditionResult.Played, await second);
        Assert.False(driver.Last.IsDisposed);
        Assert.Single(driver.Opened);
    }

    [Fact]
    public async Task SendFailureWithoutSoundingNote_IsFailed()
    {
        var (driver, _, service) = Create();
        await service.NoteOnAsync(Target(), null, 38, 100);
        service.NoteOff();
        driver.Last.FailShort = true;

        Assert.Equal(AuditionResult.Failed, await service.NoteOnAsync(Target(), null, 38, 100));
        Assert.True(driver.Last.IsDisposed);
    }

    // Note OffとAll Notes Offだけが届かない状態
    private static bool IsStopMessage(uint message) => (message & 0xF0) == 0x80 || (message & 0xFFF0) == 0x7BB0;

    [Fact]
    public async Task StuckNoteBeforePlay_FailsWithoutSendingProgramOrNote()
    {
        var wait = new TaskCompletionSource();
        var (driver, hub, service) = Create(_ => wait.Task);
        using var lease = hub.Acquire(Port);
        var playing = service.NoteOnAsync(Target(), null, 38, 100);
        driver.Last.FailWhen = IsStopMessage;
        Assert.False(lease.Connection.ReleaseNote(10, 50, 100));
        driver.Last.Log.Clear();

        wait.SetResult();

        Assert.Equal(AuditionResult.Failed, await playing);
        Assert.Empty(driver.Last.Log);
    }

    [Fact]
    public async Task StateInvalidatedDuringRecovery_RequiresPreparationAgain()
    {
        var (driver, hub, _) = Create();
        using var lease = hub.Acquire(Port);
        lease.Connection.SendProgramChange(PluginType.XG, 10, 127, 0, 32);
        driver.Last.FailWhen = IsStopMessage;
        Assert.False(lease.Connection.ReleaseNote(10, 50, 100));
        lease.Connection.SendReset(PluginType.XG);
        int generation = await lease.Connection.WaitUntilReadyAsync(_ => Task.CompletedTask);

        // 再試行の1回目が失敗し、2回目で止まる
        driver.Last.FailWhen = null;
        driver.Last.FailNoteOffCount = 1;
        driver.Last.Log.Clear();

        Assert.Null(lease.Connection.TryPlay(generation, PluginType.XG, 10, 127, 0, 32, 38, 100));
        Assert.DoesNotContain(Hex(NoteOn38), driver.Last.Log);
        Assert.False(lease.Connection.HasStuckNotes);
        Assert.Null(lease.Connection.ResetType);
    }

    [Fact]
    public async Task ReleaseDuringResetWait_ReportsNoteOffFailure()
    {
        var wait = new TaskCompletionSource();
        var (driver, _, service) = Create(_ => wait.Task);
        var playing = service.NoteOnAsync(Target(), null, 38, 100);
        service.NoteOff();
        driver.Last.FailWhen = IsStopMessage;

        wait.SetResult();

        Assert.Equal(AuditionResult.StopFailed, await playing);
        Assert.Contains(Hex(NoteOn38), driver.Last.Log);
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task PreviousNoteNotStopped_BlocksNoteOnOtherPort_UntilRecovered(bool afterStopAll)
    {
        var (driver, hub, service) = Create();
        using var other = hub.Acquire(Port);
        await service.NoteOnAsync(Target(), null, 38, 100);
        driver.Opened[0].FailWhen = IsStopMessage;
        if (afterStopAll)
        {
            // 接続を手放した後も、停止できていないことを引き継ぐ
            Assert.False(service.StopAll());
        }

        Assert.Equal(AuditionResult.StopFailed, await service.NoteOnAsync(Target(device: "Port B"), null, 40, 100));
        Assert.Single(driver.Opened);

        driver.Opened[0].FailWhen = null;
        driver.Opened[0].Log.Clear();
        Assert.Equal(AuditionResult.Played, await service.NoteOnAsync(Target(device: "Port B"), null, 40, 100));
        Assert.Equal(new[] { "002689" }, driver.Opened[0].Log);
    }

    private sealed class FakeWinMm : IWinMmOutApi
    {
        public int StillPlaying { get; set; }

        public int Freed { get; private set; }

        public List<string> Calls { get; } = new();

        public bool TryOpen(string deviceName, out IntPtr handle)
        {
            handle = 1;
            return true;
        }

        public int ShortMsg(IntPtr handle, uint message) => 0;

        public IntPtr Allocate(byte[] data) => 100;

        public void Free(IntPtr header) => Freed++;

        public int Prepare(IntPtr handle, IntPtr header) => 0;

        public int LongMsg(IntPtr handle, IntPtr header) => 0;

        public int Unprepare(IntPtr handle, IntPtr header)
        {
            const int MidiErrStillPlaying = 65;
            return StillPlaying-- > 0 ? MidiErrStillPlaying : 0;
        }

        public int Reset(IntPtr handle)
        {
            Calls.Add("reset");
            StillPlaying = 0;
            return 0;
        }

        public int Close(IntPtr handle)
        {
            Calls.Add("close");
            return 0;
        }
    }

    [Fact]
    public async Task SysExBuffer_IsFreedOnlyAfterUnprepareSucceeds()
    {
        var api = new FakeWinMm { StillPlaying = 3 };
        using var port = new WinMmMidiOutDriver(api).Open(Port);

        var sending = port.SendSysExAsync(new byte[] { 0xF0, 0xF7 });
        Assert.False(sending.IsCompleted);
        Assert.Equal(0, api.Freed);

        Assert.True(await sending);
        Assert.Equal(1, api.Freed);
    }

    [Fact]
    public async Task Close_ResetsPendingSysExBeforeFreeing()
    {
        var api = new FakeWinMm { StillPlaying = int.MaxValue };
        var port = new WinMmMidiOutDriver(api).Open(Port);
        var sending = port.SendSysExAsync(new byte[] { 0xF0, 0xF7 });

        port.Dispose();

        Assert.False(await sending);
        Assert.Equal(new[] { "reset", "close" }, api.Calls);
        Assert.Equal(1, api.Freed);
        Assert.False(port.SendShort(0));
    }

    // 表示対象の切替では、待機中の発音を取り消して接続は保つ
    [Fact]
    public async Task Cancel_DropsPendingNote_StopsSounding_AndKeepsConnection()
    {
        var wait = new TaskCompletionSource();
        var (driver, _, service) = Create(_ => wait.Task);
        var pending = service.NoteOnAsync(Target(), null, 38, 100);

        Assert.True(service.Cancel());
        wait.SetResult();
        Assert.Equal(AuditionResult.Cancelled, await pending);
        Assert.DoesNotContain(Hex(NoteOn38), driver.Last.Log);
        Assert.False(driver.Last.IsDisposed);

        Assert.Equal(AuditionResult.Played, await service.NoteOnAsync(Target(), null, 38, 100));
        driver.Last.Log.Clear();
        Assert.True(service.Cancel());
        Assert.Equal(new[] { Hex(NoteOff38) }, driver.Last.Log);
        Assert.Single(driver.Opened);
    }
}
