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
            if (FailShort)
            {
                return false;
            }

            Log.Add(message.ToString("X6"));
            return true;
        }

        public Task<bool> SendSysExAsync(byte[] data)
        {
            Log.Add(Convert.ToHexString(data));
            return Task.FromResult(!FailSysEx);
        }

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

        Assert.Equal(AuditionResult.Failed, await service.NoteOnAsync(Target(), null, 38, 100));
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
}
