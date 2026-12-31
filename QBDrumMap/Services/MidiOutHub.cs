using System.Diagnostics;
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

    // 手放した接続にも鳴り止まない音が残り得るため、開いている全接続を対象にする
    public bool RetryStuckNotes()
    {
        lock (_gate)
        {
            bool stopped = true;
            foreach (var connection in _connections.Values)
            {
                stopped &= connection.RetryStuckNotes();
            }

            return stopped;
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

    private const int AllNotesOffController = 123;

    private readonly IMidiOutPort _port;
    private readonly Func<DateTime> _now;
    // 状態の更新と実送信を同じロック内で行い、記録の順序と音源へ届く順序を一致させる
    private readonly object _gate = new();

    // 鳴り止まなかった音(channel, pitch)
    private readonly HashSet<(int Channel, int Pitch)> _stuckNotes = new();

    // Resetは出力先全体、Bank/PGはチャンネル単位
    private readonly (int Msb, int Lsb, int Program)?[] _programs = new (int, int, int)?[16];
    private PluginType? _resetType;
    private DateTime _readyAt = DateTime.MinValue;
    private Task _pendingSysEx = Task.CompletedTask;

    // Resetや状態の無効化のたびに進める。待機の前後で変わっていれば、待った条件は無効
    private int _generation;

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
            _generation++;
            _resetType = null;
            Array.Clear(_programs);
        }
    }

    public bool SendShort(uint message)
    {
        lock (_gate)
        {
            bool sent = _port.SendShort(message);
            if (!sent)
            {
                Invalidate();
            }

            return sent;
        }
    }

    // GM System Offのあと種別ごとのResetを送る。送信の完了は待たない
    public void SendReset(PluginType type)
    {
        lock (_gate)
        {
            int generation = ++_generation;
            _resetType = type;
            Array.Clear(_programs);
            _readyAt = _now() + ResetSettleTime;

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

            _pendingSysEx = StartSettleTimeAsync(Task.WhenAll(tasks), generation);
        }
    }

    // ResetとProgram Changeを、他の送信を挟まずに続けて送る
    public void SendProgramChange(PluginType type, int channel, int msb, int lsb, int program)
    {
        lock (_gate)
        {
            SendReset(type);
            SendProgram(channel, msb, lsb, program);
        }
    }

    // 必要な種別でなければResetを送る。種別を持たない音源には送らない
    public void EnsureReset(PluginType type)
    {
        lock (_gate)
        {
            if (type != PluginType.None && _resetType != type)
            {
                SendReset(type);
            }
        }
    }

    // SysExの送信完了と、そこからのReset後の待ち時間が過ぎるまで待つ。戻り値は待機を始めた時点の世代
    public async Task<int> WaitUntilReadyAsync(Func<TimeSpan, Task> delay)
    {
        Task pending;
        int generation;
        lock (_gate)
        {
            pending = _pendingSysEx;
            generation = _generation;
        }

        await pending;

        TimeSpan remaining;
        lock (_gate)
        {
            remaining = _readyAt - _now();
        }

        if (remaining > TimeSpan.Zero)
        {
            await delay(remaining);
        }

        return generation;
    }

    // このアプリが最後に送った内容が、指定のKitと一致するか。channelは1～16
    public bool Matches(PluginType type, int channel, int msb, int lsb, int program)
    {
        lock (_gate)
        {
            return (type == PluginType.None || _resetType == type) && _programs[ChannelIndex(channel)] == (msb, lsb, program);
        }
    }

    // channelは1～16
    public bool SendProgram(int channel, int msb, int lsb, int program)
    {
        int index = ChannelIndex(channel);
        lock (_gate)
        {
            _programs[index] = (msb, lsb, program);

            return SendShort((uint)((0xB0 | index) | (((int)CtrlType.BankMSB & 0x7F) << 8) | ((msb & 0x7F) << 16)))
                && SendShort((uint)((0xB0 | index) | (((int)CtrlType.BankLSB & 0x7F) << 8) | ((lsb & 0x7F) << 16)))
                && SendShort((uint)((0xC0 | index) | ((program & 0x7F) << 8)));
        }
    }

    // 待機した世代のままなら、必要なProgram ChangeとNote Onを続けて送る。
    // 状態が変わっていた場合はnullを返し、呼び出し元は準備からやり直す。
    // 鳴り止まない音が残る場合と送信に失敗した場合はfalseを返す
    public bool? TryPlay(int generation, PluginType type, int channel, int msb, int lsb, int program, int pitch, int velocity)
    {
        lock (_gate)
        {
            if (!RetryStuckNotes())
            {
                return false;
            }

            // 再試行中の送信失敗でも状態は無効になるため、確認は再試行の後に行う
            if (generation != _generation || (type != PluginType.None && _resetType != type))
            {
                return null;
            }

            if (_programs[ChannelIndex(channel)] != (msb, lsb, program) && !SendProgram(channel, msb, lsb, program))
            {
                return false;
            }

            return SendNoteOn(channel, pitch, velocity);
        }
    }

    public bool SendNoteOn(int channel, int pitch, int velocity)
        => SendShort(NoteMessage(0x90, channel, pitch, velocity));

    public bool SendNoteOff(int channel, int pitch, int velocity)
        => SendShort(NoteMessage(0x80, channel, pitch, velocity));

    // 失敗時に回復を試みるNote Off。falseは鳴り続けている可能性があることを示す
    public bool ReleaseNote(int channel, int pitch, int velocity)
    {
        lock (_gate)
        {
            // 1回の再送でも失敗する場合は、そのチャンネルに限ってAll Notes Offを送る
            bool released = SendNoteOff(channel, pitch, velocity)
                || SendNoteOff(channel, pitch, velocity)
                || SendShort((uint)((0xB0 | ChannelIndex(channel)) | (AllNotesOffController << 8)));

            if (released)
            {
                _stuckNotes.Remove((channel, pitch));
            }
            else
            {
                _stuckNotes.Add((channel, pitch));
                Trace.TraceWarning($"[MidiOutConnection] Note Off failed: {DeviceName} ch{channel} pitch {pitch}");
            }

            return released;
        }
    }

    public bool HasStuckNotes
    {
        get
        {
            lock (_gate)
            {
                return _stuckNotes.Count > 0;
            }
        }
    }

    public bool RetryStuckNotes()
    {
        lock (_gate)
        {
            foreach (var (channel, pitch) in _stuckNotes.ToArray())
            {
                ReleaseNote(channel, pitch, 0);
            }

            return _stuckNotes.Count == 0;
        }
    }

    // 利用者がいなくなった時だけ呼ばれるため、resetしても他の利用者に影響しない
    internal void Close()
    {
        if (HasStuckNotes && !RetryStuckNotes())
        {
            _port.Reset();
        }

        _port.Dispose();
    }

    private async Task StartSettleTimeAsync(Task sending, int generation)
    {
        await sending.ConfigureAwait(false);

        // 非同期のドライバーでは送信完了が遅れるため、待ち時間は完了時点から数える
        lock (_gate)
        {
            if (generation == _generation)
            {
                _readyAt = _now() + ResetSettleTime;
            }
        }
    }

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
