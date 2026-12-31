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

                // 種別を持たない音源はResetを送らない
                if (target.PluginType != PluginType.None && connection.ResetType != target.PluginType)
                {
                    connection.SendReset(target.PluginType);
                }
            }

            await connection.WaitUntilReadyAsync(_delay);

            lock (_gate)
            {
                if (request.Cancelled)
                {
                    return AuditionResult.Cancelled;
                }

                if (target.PluginType != PluginType.None && connection.ResetType != target.PluginType)
                {
                    continue;
                }

                return Play(connection, target, request, pitch, velocity);
            }
        }

        lock (_gate)
        {
            Discard(connection);
        }

        return AuditionResult.Failed;
    }

    public void NoteOff()
    {
        lock (_gate)
        {
            if (_request != null)
            {
                _request.Released = true;
            }

            SendOff();
        }
    }

    public void StopAll()
    {
        lock (_gate)
        {
            CancelCurrent();

            foreach (var lease in _leases.Values)
            {
                lease.Dispose();
            }

            _leases.Clear();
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

    private AuditionResult Play(MidiOutConnection connection, AuditionTarget target, Request request, int pitch, int velocity)
    {
        bool sent = connection.HasProgram(target.Channel, target.BankSelectMsb, target.BankSelectLsb, target.ProgramNumber)
            || connection.SendProgram(target.Channel, target.BankSelectMsb, target.BankSelectLsb, target.ProgramNumber);

        sent = sent && connection.SendNoteOn(target.Channel, pitch, velocity);
        if (!sent)
        {
            Discard(connection);
            return AuditionResult.Failed;
        }

        _sounding = new SoundingNote(connection, target.Channel, pitch, velocity);

        if (request.Released)
        {
            SendOff();
        }

        return AuditionResult.Played;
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
        if (_leases.Remove(connection.DeviceName, out var lease))
        {
            lease.Dispose();
        }
    }

    private void CancelCurrent()
    {
        if (_request != null)
        {
            _request.Cancelled = true;
            _request = null;
        }

        SendOff();
    }

    private void SendOff()
    {
        var note = _sounding;
        if (note == null)
        {
            return;
        }

        _sounding = null;
        note.Connection.SendNoteOff(note.Channel, note.Pitch, note.Velocity);
    }
}
