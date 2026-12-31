using System.Diagnostics;
using System.Runtime.InteropServices;
using libQBAvalonia.Attributes;
using QBDrumMap.Contracts.Services;

namespace QBDrumMap.Services;

[DISingleton<IMidiOutDriver>]
public class WinMmMidiOutDriver : IMidiOutDriver
{
    private readonly IWinMmOutApi _api;

    public WinMmMidiOutDriver()
        : this(new WinMmOutApi())
    {
    }

    internal WinMmMidiOutDriver(IWinMmOutApi api)
    {
        _api = api;
    }

    public IMidiOutPort Open(string deviceName)
    {
        if (string.IsNullOrWhiteSpace(deviceName))
        {
            return null;
        }

        try
        {
            return _api.TryOpen(deviceName, out var handle) ? new WinMmMidiOutPort(_api, handle) : null;
        }
        catch (Exception ex) when (ex is DllNotFoundException or EntryPointNotFoundException)
        {
            Trace.TraceError($"[WinMmMidiOutDriver] Failed to open '{deviceName}': {ex}");
            return null;
        }
    }
}

internal sealed class WinMmMidiOutPort : IMidiOutPort
{
    private const int PollIntervalMilliseconds = 10;
    private const int PollLimit = 200;

    private readonly IWinMmOutApi _api;
    private readonly IntPtr _handle;
    private readonly object _gate = new();

    // ドライバーが使用中の可能性があるバッファ。unprepareに成功するまで解放しない
    private readonly List<IntPtr> _pending = new();
    private bool _closed;

    public WinMmMidiOutPort(IWinMmOutApi api, IntPtr handle)
    {
        _api = api;
        _handle = handle;
    }

    public bool SendShort(uint message)
    {
        lock (_gate)
        {
            return !_closed && _api.ShortMsg(_handle, message) == 0;
        }
    }

    public void Reset()
    {
        lock (_gate)
        {
            if (!_closed)
            {
                _api.Reset(_handle);
            }
        }
    }

    public async Task<bool> SendSysExAsync(byte[] data)
    {
        if (data == null || data.Length == 0)
        {
            return false;
        }

        IntPtr header;
        lock (_gate)
        {
            if (_closed)
            {
                return false;
            }

            ReleaseCompleted();

            header = _api.Allocate(data);
            if (_api.Prepare(_handle, header) != 0)
            {
                _api.Free(header);
                return false;
            }

            _pending.Add(header);
            if (_api.LongMsg(_handle, header) != 0)
            {
                TryRelease(header);
                return false;
            }

            if (TryRelease(header))
            {
                return true;
            }
        }

        for (int i = 0; i < PollLimit; i++)
        {
            await Task.Delay(PollIntervalMilliseconds).ConfigureAwait(false);

            lock (_gate)
            {
                if (_closed)
                {
                    return false;
                }

                // 別の送信が先に解放した場合も完了とみなす
                if (!_pending.Contains(header) || TryRelease(header))
                {
                    return true;
                }
            }
        }

        Trace.TraceWarning("[WinMmMidiOutPort] SysEx send did not complete in time.");
        return false;
    }

    public void Dispose()
    {
        lock (_gate)
        {
            if (_closed)
            {
                return;
            }

            _closed = true;

            // 未完了の送信がある場合だけresetする(resetは発音中の音にも影響する)
            if (_pending.Count > 0)
            {
                _api.Reset(_handle);
                ReleaseCompleted();
            }

            if (_pending.Count > 0)
            {
                // 解放できないバッファは、使用中メモリの解放を避けるため残す
                Trace.TraceWarning($"[WinMmMidiOutPort] {_pending.Count} SysEx buffer(s) could not be released.");
            }

            int result = _api.Close(_handle);
            if (result != 0)
            {
                Trace.TraceWarning($"[WinMmMidiOutPort] midiOutClose failed: {result}");
            }
        }
    }

    private void ReleaseCompleted()
    {
        foreach (var header in _pending.ToArray())
        {
            TryRelease(header);
        }
    }

    private bool TryRelease(IntPtr header)
    {
        if (_api.Unprepare(_handle, header) != 0)
        {
            return false;
        }

        _pending.Remove(header);
        _api.Free(header);
        return true;
    }
}

// winmm呼び出し。戻り値はMMRESULT(0が成功)
internal interface IWinMmOutApi
{
    bool TryOpen(string deviceName, out IntPtr handle);

    int ShortMsg(IntPtr handle, uint message);

    IntPtr Allocate(byte[] data);

    void Free(IntPtr header);

    int Prepare(IntPtr handle, IntPtr header);

    int LongMsg(IntPtr handle, IntPtr header);

    int Unprepare(IntPtr handle, IntPtr header);

    int Reset(IntPtr handle);

    int Close(IntPtr handle);
}

internal sealed class WinMmOutApi : IWinMmOutApi
{
    [StructLayout(LayoutKind.Sequential, CharSet = CharSet.Unicode)]
    private struct MidiOutCaps
    {
        public ushort wMid;
        public ushort wPid;
        public uint vDriverVersion;
        [MarshalAs(UnmanagedType.ByValTStr, SizeConst = 32)]
        public string szPname;
        public ushort wTechnology;
        public ushort wVoices;
        public ushort wNotes;
        public ushort wChannelMask;
        public uint dwSupport;
    }

    [StructLayout(LayoutKind.Sequential)]
    private struct MidiHdr
    {
        public IntPtr lpData;
        public uint dwBufferLength;
        public uint dwBytesRecorded;
        public IntPtr dwUser;
        public uint dwFlags;
        public IntPtr lpNext;
        public IntPtr reserved;
        public uint dwOffset;
        [MarshalAs(UnmanagedType.ByValArray, SizeConst = 8)]
        public IntPtr[] dwReserved;
    }

    [DllImport("winmm.dll")]
    private static extern int midiOutGetNumDevs();

    [DllImport("winmm.dll", CharSet = CharSet.Unicode)]
    private static extern int midiOutGetDevCapsW(IntPtr uDeviceID, out MidiOutCaps pmoc, uint cbmoc);

    [DllImport("winmm.dll")]
    private static extern int midiOutOpen(out IntPtr lphmo, int uDeviceID, IntPtr dwCallback, IntPtr dwInstance, int dwFlags);

    [DllImport("winmm.dll")]
    private static extern int midiOutShortMsg(IntPtr hmo, uint dwMsg);

    [DllImport("winmm.dll")]
    private static extern int midiOutPrepareHeader(IntPtr hmo, IntPtr lpMidiOutHdr, int uSize);

    [DllImport("winmm.dll")]
    private static extern int midiOutLongMsg(IntPtr hmo, IntPtr lpMidiOutHdr, int uSize);

    [DllImport("winmm.dll")]
    private static extern int midiOutUnprepareHeader(IntPtr hmo, IntPtr lpMidiOutHdr, int uSize);

    [DllImport("winmm.dll")]
    private static extern int midiOutReset(IntPtr hmo);

    [DllImport("winmm.dll")]
    private static extern int midiOutClose(IntPtr hmo);

    public static IEnumerable<(int Index, string Name)> GetDeviceNames()
    {
        if (!OperatingSystem.IsWindows())
        {
            yield break;
        }

        int count = midiOutGetNumDevs();
        for (int i = 0; i < count; i++)
        {
            if (midiOutGetDevCapsW((IntPtr)i, out var caps, (uint)Marshal.SizeOf<MidiOutCaps>()) == 0)
            {
                yield return (i, caps.szPname);
            }
        }
    }

    public bool TryOpen(string deviceName, out IntPtr handle)
    {
        handle = IntPtr.Zero;
        foreach (var (index, name) in GetDeviceNames())
        {
            if (name == deviceName)
            {
                return midiOutOpen(out handle, index, IntPtr.Zero, IntPtr.Zero, 0) == 0;
            }
        }

        return false;
    }

    public int ShortMsg(IntPtr handle, uint message) => midiOutShortMsg(handle, message);

    // ヘッダーの直後にデータを置き、1回の確保・解放で扱う
    public IntPtr Allocate(byte[] data)
    {
        int headerSize = Marshal.SizeOf<MidiHdr>();
        IntPtr header = Marshal.AllocHGlobal(headerSize + data.Length);
        IntPtr body = header + headerSize;
        Marshal.Copy(data, 0, body, data.Length);
        var value = new MidiHdr
        {
            lpData = body,
            dwBufferLength = (uint)data.Length,
            dwBytesRecorded = (uint)data.Length,
            dwReserved = new IntPtr[8]
        };
        Marshal.StructureToPtr(value, header, false);
        return header;
    }

    public void Free(IntPtr header) => Marshal.FreeHGlobal(header);

    public int Prepare(IntPtr handle, IntPtr header) => midiOutPrepareHeader(handle, header, Marshal.SizeOf<MidiHdr>());

    public int LongMsg(IntPtr handle, IntPtr header) => midiOutLongMsg(handle, header, Marshal.SizeOf<MidiHdr>());

    public int Unprepare(IntPtr handle, IntPtr header) => midiOutUnprepareHeader(handle, header, Marshal.SizeOf<MidiHdr>());

    public int Reset(IntPtr handle) => midiOutReset(handle);

    public int Close(IntPtr handle) => midiOutClose(handle);
}
