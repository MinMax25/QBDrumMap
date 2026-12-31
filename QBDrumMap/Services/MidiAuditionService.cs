using libQBAvalonia.Attributes;
using QBDrumMap.Class.MapModels;
using QBDrumMap.Contracts.Services;

namespace QBDrumMap.Services;

[DISingleton<IMidiAuditionService>]
public sealed class MidiAuditionService : IMidiAuditionService
{
    // 準備中に他の送信で状態が変わった場合に、やり直す上限
    private const int PrepareLimit = 3;

    private sealed class Request
    {
        public bool Released;
        public bool Cancelled;
    }

    private sealed record SoundingNote(MidiOutConnection Connection, int Channel, int Pitch, int Velocity);

    private readonly MidiOutHub _hub;
    private readonly Func<TimeSpan, Task> _delay;
    private readonly object _gate = new();
    private readonly Dictionary<string, MidiOutLease> _leases = new(StringComparer.Ordinal);
    private Request _request;
    private SoundingNote _sounding;
    private bool _disposed;

    public MidiAuditionService(MidiOutHub hub)
        : this(hub, Task.Delay)
    {
    }

    internal MidiAuditionService(MidiOutHub hub, Func<TimeSpan, Task> delay)
    {
        _hub = hub;
        _delay = delay;
    }

    public bool CanCompare(AuditionTarget first, AuditionTarget second)
        => first == null
            || second == null
            || first.DeviceName != second.DeviceName
            || first.PluginType == second.PluginType;

    public async Task<AuditionResult> NoteOnAsync(AuditionTarget target, AuditionTarget counterpart, int pitch, int velocity)
    {
        var request = new Request();
        MidiOutConnection connection;

        lock (_gate)
        {
            if (_disposed)
            {
                return AuditionResult.Unavailable;
            }

            CancelCurrent();

            // 止められない音がある間は、別の出力先でも新しい音を重ねない
            if (!_hub.RetryStuckNotes())
            {
                // 試聴だけが使う接続は閉じる時にresetされ、次回は開き直せる
                foreach (var stuck in _leases.Values.Select(x => x.Connection).Where(x => x.HasStuckNotes).ToArray())
                {
                    Discard(stuck);
                }

                return AuditionResult.StopFailed;
            }

            if (target == null || pitch is < 0 or > 127 || velocity is < 1 or > 127)
            {
                return AuditionResult.Unavailable;
            }

            if (!CanCompare(target, counterpart))
            {
                return AuditionResult.Restricted;
            }

            connection = GetConnection(target.DeviceName);
            if (connection == null)
            {
                return AuditionResult.Unavailable;
            }

            _request = request;
        }

        for (int i = 0; i < PrepareLimit; i++)
        {
            lock (_gate)
            {
                if (request.Cancelled)
                {
                    return AuditionResult.Cancelled;
                }

                connection.EnsureReset(target.PluginType);
            }

            int generation = await connection.WaitUntilReadyAsync(_delay);

            lock (_gate)
            {
                if (request.Cancelled)
                {
                    return AuditionResult.Cancelled;
                }

                bool? played = connection.TryPlay(
                    generation,
                    target.PluginType,
                    target.Channel,
                    target.BankSelectMsb,
                    target.BankSelectLsb,
                    target.ProgramNumber,
                    pitch,
                    velocity);

                if (played == null)
                {
                    continue;
                }

                if (played == false)
                {
                    Discard(connection);
                    return AuditionResult.Failed;
                }

                _sounding = new SoundingNote(connection, target.Channel, pitch, velocity);

                if (request.Released && !SendOff())
                {
                    return AuditionResult.StopFailed;
                }

                return AuditionResult.Played;
            }
        }

        lock (_gate)
        {
            // 取り消された要求は、後続の要求が使う接続に手を付けない
            if (request.Cancelled)
            {
                return AuditionResult.Cancelled;
            }

            Discard(connection);
        }

        return AuditionResult.Failed;
    }

    public bool NoteOff()
    {
        lock (_gate)
        {
            if (_request != null)
            {
                _request.Released = true;
            }

            return SendOff();
        }
    }

    public bool Cancel()
    {
        lock (_gate)
        {
            return CancelCurrent();
        }
    }

    public bool StopAll()
    {
        lock (_gate)
        {
            bool stopped = CancelCurrent();

            foreach (var lease in _leases.Values)
            {
                stopped &= lease.Connection.RetryStuckNotes();
                lease.Dispose();
            }

            _leases.Clear();
            return stopped;
        }
    }

    public void Dispose()
    {
        lock (_gate)
        {
            _disposed = true;
            StopAll();
        }
    }

    private MidiOutConnection GetConnection(string deviceName)
    {
        if (string.IsNullOrWhiteSpace(deviceName))
        {
            return null;
        }

        if (!_leases.TryGetValue(deviceName, out var lease))
        {
            lease = _hub.Acquire(deviceName);
            if (lease == null)
            {
                return null;
            }

            _leases.Add(deviceName, lease);
        }

        return lease.Connection;
    }

    // 送信に失敗した接続は手放し、次回に開き直せるようにする
    private void Discard(MidiOutConnection connection)
    {
        connection.Invalidate();

        // 開き直された別の接続は手放さない
        if (_leases.TryGetValue(connection.DeviceName, out var lease) && lease.Connection == connection)
        {
            _leases.Remove(connection.DeviceName);
            lease.Dispose();
        }
    }

    private bool CancelCurrent()
    {
        if (_request != null)
        {
            _request.Cancelled = true;
            _request = null;
        }

        return SendOff();
    }

    private bool SendOff()
    {
        var note = _sounding;
        if (note == null)
        {
            return true;
        }

        // 失敗した音は接続側に記録され、次の発音や終了時に再試行する
        _sounding = null;
        return note.Connection.ReleaseNote(note.Channel, note.Pitch, note.Velocity);
    }
}
