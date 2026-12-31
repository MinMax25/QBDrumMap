using libMidi.Messages.enums;
using libQBAvalonia.Attributes;
using QBDrumMap.Class.MapModels;
using QBDrumMap.Contracts.Services;
using QBDrumMap.Extensions;

namespace QBDrumMap.Services;

// 出力先ごとに1本の接続を持ち、利用者がいなくなった時点で閉じる
[DISingleton]
public sealed class MidiOutHub : IDisposable
{
    private readonly IMidiOutDriver _driver;
    private readonly Func<DateTime> _now;
    private readonly object _gate = new();
    private readonly Dictionary<string, MidiOutConnection> _connections = new(StringComparer.Ordinal);
    private bool _disposed;

    public MidiOutHub(IMidiOutDriver driver)
        : this(driver, () => DateTime.UtcNow)
    {
    }

    internal MidiOutHub(IMidiOutDriver driver, Func<DateTime> now)
    {
        _driver = driver;
        _now = now;
    }

    // 開けない場合はnullを返す
    public MidiOutLease Acquire(string deviceName)
    {
        if (string.IsNullOrWhiteSpace(deviceName))
        {
            return null;
        }

        lock (_gate)
        {
            if (_disposed)
            {
                return null;
            }

            if (!_connections.TryGetValue(deviceName, out var connection))
            {
                var port = _driver.Open(deviceName);
                if (port == null)
                {
                    return null;
                }

                connection = new MidiOutConnection(deviceName, port, _now);
                _connections.Add(deviceName, connection);
            }

            connection.ReferenceCount++;
            return new MidiOutLease(this, connection);
        }
    }

    internal void Release(MidiOutConnection connection)
    {
        lock (_gate)
        {
            if (--connection.ReferenceCount > 0 || !_connections.Remove(connection.DeviceName))
            {
                return;
            }

            connection.Close();
        }
    }

    public void Dispose()
    {
        lock (_gate)
        {
            if (_disposed)
            {
                return;
            }

            _disposed = true;
            foreach (var connection in _connections.Values)
            {
                connection.Close();
            }

            _connections.Clear();
        }
    }
}

public sealed class MidiOutLease : IDisposable
{
    private readonly MidiOutHub _hub;
    private bool _released;

    internal MidiOutLease(MidiOutHub hub, MidiOutConnection connection)
    {
        _hub = hub;
        Connection = connection;
    }

    public MidiOutConnection Connection { get; }

    public void Dispose()
    {
        if (_released)
        {
            return;
        }

        _released = true;
        _hub.Release(Connection);
    }
}

// 接続と、このアプリが送った内容から推定した音源の状態。
// 別のアプリや本体操作で音源の状態が変わっても検知できない
public sealed class MidiOutConnection
{
    // XG System On / GS Reset は約50ms、GM系は100ms程度が目安とされるため長い方に合わせる
    public static readonly TimeSpan ResetSettleTime = TimeSpan.FromMilliseconds(100);

    private readonly IMidiOutPort _port;
    private readonly Func<DateTime> _now;
    private readonly object _gate = new();

    // Resetは出力先全体、Bank/PGはチャンネル単位
    private readonly (int Msb, int Lsb, int Program)?[] _programs = new (int, int, int)?[16];
    private PluginType? _resetType;
    private DateTime _readyAt = DateTime.MinValue;
    private Task _pendingSysEx = Task.CompletedTask;

    internal MidiOutConnection(string deviceName, IMidiOutPort port, Func<DateTime> now)
    {
        DeviceName = deviceName;
        _port = port;
        _now = now;
    }

    public string DeviceName { get; }

    internal int ReferenceCount { get; set; }

    // 直近のResetの種別。不明な場合はnull
    public PluginType? ResetType
    {
        get
        {
            lock (_gate)
            {
                return _resetType;
            }
        }
    }

    public void Invalidate()
    {
        lock (_gate)
        {
            _resetType = null;
            Array.Clear(_programs);
        }
    }

    public bool SendShort(uint message)
    {
        bool sent = _port.SendShort(message);
        if (!sent)
        {
            Invalidate();
        }

        return sent;
    }

    // GM System Offのあと種別ごとのResetを送る。送信の完了は待たない
    public void SendReset(PluginType type)
    {
        lock (_gate)
        {
            _resetType = type;
            Array.Clear(_programs);
            _readyAt = _now() + ResetSettleTime;
        }

        var tasks = new List<Task> { SendSysExAsync(SysExType.GMSystemOff) };

        switch (type)
        {
            case PluginType.GM:
                tasks.Add(SendSysExAsync(SysExType.GMSystemOn));
                break;
            case PluginType.GM2:
                tasks.Add(SendSysExAsync(SysExType.GM2SytemOn));
                break;
            case PluginType.GS:
                tasks.Add(SendSysExAsync(SysExType.GSReset));
                break;
            case PluginType.XG:
                tasks.Add(SendSysExAsync(SysExType.XGSystemOn));
                break;
        }

        var all = Task.WhenAll(tasks);
        lock (_gate)
        {
            _pendingSysEx = all;
        }
    }

    // SysExの送信完了と、Reset後の待ち時間が過ぎるまで待つ
    public async Task WaitUntilReadyAsync(Func<TimeSpan, Task> delay)
    {
        Task pending;
        TimeSpan remaining;
        lock (_gate)
        {
            pending = _pendingSysEx;
            remaining = _readyAt - _now();
        }

        await pending;

        if (remaining > TimeSpan.Zero)
        {
            await delay(remaining);
        }
    }

    public bool HasProgram(int channel, int msb, int lsb, int program)
    {
        lock (_gate)
        {
            return _programs[ChannelIndex(channel)] == (msb, lsb, program);
        }
    }

    // channelは1～16
    public bool SendProgram(int channel, int msb, int lsb, int program)
    {
        int index = ChannelIndex(channel);
        lock (_gate)
        {
            _programs[index] = (msb, lsb, program);
        }

        bool sent = SendShort((uint)((0xB0 | index) | (((int)CtrlType.BankMSB & 0x7F) << 8) | ((msb & 0x7F) << 16)));
        sent &= SendShort((uint)((0xB0 | index) | (((int)CtrlType.BankLSB & 0x7F) << 8) | ((lsb & 0x7F) << 16)));
        sent &= SendShort((uint)((0xC0 | index) | ((program & 0x7F) << 8)));

        if (!sent)
        {
            Invalidate();
        }

        return sent;
    }

    public bool SendNoteOn(int channel, int pitch, int velocity)
        => SendShort(NoteMessage(0x90, channel, pitch, velocity));

    public bool SendNoteOff(int channel, int pitch, int velocity)
        => SendShort(NoteMessage(0x80, channel, pitch, velocity));

    internal void Close() => _port.Dispose();

    private async Task SendSysExAsync(SysExType type)
    {
        if (!await _port.SendSysExAsync(SysExHelper.GetExclusiveData(type)).ConfigureAwait(false))
        {
            Invalidate();
        }
    }

    private static int ChannelIndex(int channel) => Math.Clamp(channel - 1, 0, 15);

    private static uint NoteMessage(int status, int channel, int pitch, int velocity)
        => (uint)((status | ChannelIndex(channel)) | ((pitch & 0x7F) << 8) | ((velocity & 0x7F) << 16));
}
