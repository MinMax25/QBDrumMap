using System.Collections.ObjectModel;
using System.Runtime.InteropServices;
using CommunityToolkit.Mvvm.ComponentModel;
using libQBAvalonia.Attributes;
using QBDrumMap.Class.Enums;
using QBDrumMap.Class.MapModels;
using QBDrumMap.Contracts.Services;

namespace QBDrumMap.Services;

[DISingleton<IMidiService>]
public partial class MidiService : ObservableObject, IMidiService
{
    private const int CallbackFunction = 0x00030000;
    private const int MimData = 0x3C3;

    [UnmanagedFunctionPointer(CallingConvention.StdCall)]
    private delegate void MidiInProc(IntPtr hMidiIn, int wMsg, IntPtr dwInstance, IntPtr dwParam1, IntPtr dwParam2);

    [StructLayout(LayoutKind.Sequential, CharSet = CharSet.Unicode)]
    private struct MidiInCaps
    {
        public ushort wMid;
        public ushort wPid;
        public uint vDriverVersion;
        [MarshalAs(UnmanagedType.ByValTStr, SizeConst = 32)]
        public string szPname;
        public uint dwSupport;
    }

    [DllImport("winmm.dll")]
    private static extern int midiInGetNumDevs();

    [DllImport("winmm.dll", CharSet = CharSet.Unicode)]
    private static extern int midiInGetDevCapsW(IntPtr uDeviceID, out MidiInCaps pmic, uint cbmic);

    [DllImport("winmm.dll")]
    private static extern int midiInOpen(out IntPtr lphMidiIn, int uDeviceID, MidiInProc dwCallback, IntPtr dwInstance, int dwFlags);

    [DllImport("winmm.dll")]
    private static extern int midiInStart(IntPtr hMidiIn);

    [DllImport("winmm.dll")]
    private static extern int midiInStop(IntPtr hMidiIn);

    [DllImport("winmm.dll")]
    private static extern int midiInReset(IntPtr hMidiIn);

    [DllImport("winmm.dll")]
    private static extern int midiInClose(IntPtr hMidiIn);

    private readonly MidiInProc _midiInCallback;
    private IntPtr _midiInHandle;
    private readonly MidiOutHub _hub;
    private MidiOutLease _outLease;
    private int _soundCheckPitch = -1;
    private int _keyVelocity;
    private bool _midiThruEnabled;

    [ObservableProperty]
    private ObservableCollection<string> _midiInDevices = new();

    [ObservableProperty]
    private ObservableCollection<string> _midiOutDevices = new();

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(MidiInDevState))]
    private string _midiInDevice = string.Empty;

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(MidiOutDevState))]
    private string _midiOutDevice = string.Empty;

    [ObservableProperty]
    private int _midiOutChannel = 10;

    [ObservableProperty]
    private int _soundCheckVelocity = 100;

    [ObservableProperty]
    private bool _fixedPitchEnabled;

    [ObservableProperty]
    private int _midiInFixedPitch = -1;

    public string MidiInDevState { get; private set; } = "Not Connected";

    public string MidiOutDevState { get; private set; } = "Not Connected";

    public bool MidiThruEnabled
    {
        get => _midiThruEnabled;
        set
        {
            SetProperty(ref _midiThruEnabled, value);
            _keyVelocity = 0;
            _soundCheckPitch = -1;
        }
    }

    public MidiService(MidiOutHub hub)
    {
        _hub = hub;
        _midiInCallback = OnMidiInMessage;
        RescanDevices();
        MidiInDevState = ConnectState(_midiInHandle != IntPtr.Zero);
        MidiOutDevState = ConnectState(_outLease != null);
    }

    partial void OnMidiInDeviceChanged(string value)
    {
        FlushMidiIn();

        if (!string.IsNullOrWhiteSpace(value) && OperatingSystem.IsWindows())
        {
            int count = midiInGetNumDevs();
            for (int i = 0; i < count; i++)
            {
                if (midiInGetDevCapsW((IntPtr)i, out var caps, (uint)Marshal.SizeOf<MidiInCaps>()) == 0
                    && caps.szPname == value)
                {
                    try
                    {
                        if (midiInOpen(out _midiInHandle, i, _midiInCallback, IntPtr.Zero, CallbackFunction) == 0)
                        {
                            midiInStart(_midiInHandle);
                        }
                    }
                    catch
                    {
                        _midiInHandle = IntPtr.Zero;
                    }
                    break;
                }
            }
        }

        MidiInDevState = ConnectState(_midiInHandle != IntPtr.Zero);
    }

    partial void OnMidiOutDeviceChanged(string value)
    {
        FlushMidiOut();
        _outLease = _hub.Acquire(value);
        MidiOutDevState = ConnectState(_outLease != null);
    }

    private void OnMidiInMessage(IntPtr hMidiIn, int wMsg, IntPtr dwInstance, IntPtr dwParam1, IntPtr dwParam2)
    {
        if (wMsg != MimData || !MidiThruEnabled || _outLease == null)
        {
            return;
        }

        int raw = dwParam1.ToInt32();
        int status = raw & 0xF0;
        int noteNumber = (raw >> 8) & 0x7F;
        int velocity = (raw >> 16) & 0x7F;

        _keyVelocity = velocity;

        if (status == 0x90 && velocity > 0)
        {
            SendNoteEvent(noteNumber, (p, _) => SendNoteOn(p, true));
        }
        else if (status == 0x80 || (status == 0x90 && velocity == 0))
        {
            SendNoteEvent(noteNumber, (p, _) => SendNoteOff(p, true));
        }
    }

    private static IReadOnlyList<string> GetMidiInDevices()
    {
        var list = new List<string> { string.Empty };
        if (OperatingSystem.IsWindows())
        {
            int count = midiInGetNumDevs();
            for (int i = 0; i < count; i++)
            {
                if (midiInGetDevCapsW((IntPtr)i, out var caps, (uint)Marshal.SizeOf<MidiInCaps>()) == 0)
                {
                    list.Add(caps.szPname);
                }
            }
        }
        return list;
    }

    private static IReadOnlyList<string> GetMidiOutDevices()
    {
        var list = new List<string> { string.Empty };
        list.AddRange(WinMmOutApi.GetDeviceNames().Select(x => x.Name));
        return list;
    }

    private void RescanDevices()
    {
        MidiInDevices.Clear();
        foreach (var dev in GetMidiInDevices())
        {
            MidiInDevices.Add(dev);
        }

        MidiOutDevices.Clear();
        foreach (var dev in GetMidiOutDevices())
        {
            MidiOutDevices.Add(dev);
        }
    }

    private static string ConnectState(bool isConnected) => isConnected ? "Connected" : "Not Connected";

    private void FlushMidiIn()
    {
        if (_midiInHandle != IntPtr.Zero)
        {
            try
            {
                midiInStop(_midiInHandle);
                midiInReset(_midiInHandle);
                midiInClose(_midiInHandle);
            }
            catch
            {
            }
            _midiInHandle = IntPtr.Zero;
        }
    }

    private void FlushMidiOut()
    {
        // 他で使用中の接続は閉じずに残る
        var lease = _outLease;
        _outLease = null;
        lease?.Dispose();
    }

    private void SendNoteEvent(int pitch, Action<int, bool> action)
    {
        if (!FixedPitchEnabled)
        {
            action.Invoke(pitch, true);
            return;
        }

        if (MidiInFixedPitch != pitch || _soundCheckPitch < 0)
        {
            return;
        }

        action.Invoke(_soundCheckPitch, true);
    }

    public void SetSoundCheckPitch(int pitch)
    {
        _soundCheckPitch = pitch;
    }

    public void SendNoteOn(int pitch, bool isFromMidiDevice = false)
    {
        // MIDI入力のコールバックと出力切替が並行するため、ローカルに受けてから使う
        var connection = _outLease?.Connection;
        if (!MidiThruEnabled || connection == null || pitch is < 0 or > 127)
        {
            return;
        }

        if (!isFromMidiDevice)
        {
            _soundCheckPitch = pitch;
        }

        int velocity = isFromMidiDevice ? _keyVelocity : SoundCheckVelocity;
        connection.SendNoteOn(MidiOutChannel, pitch, velocity);
    }

    public void SendNoteOff(int pitch, bool isFromMidiDevice = false)
    {
        var connection = _outLease?.Connection;
        if (!MidiThruEnabled || connection == null || pitch is < 0 or > 127)
        {
            return;
        }

        int velocity = isFromMidiDevice ? _keyVelocity : SoundCheckVelocity;
        connection.SendNoteOff(MidiOutChannel, pitch, velocity);
    }

    public void SendProgramChange(Plugin plugin, Kit kit)
    {
        if (plugin == null)
        {
            return;
        }

        MidiOutDevice = plugin.MidiOutDevice;
        MidiOutChannel = (int)plugin.SoundCheckChannel;

        var connection = _outLease?.Connection;
        if (connection == null || kit == null)
        {
            return;
        }

        connection.SendProgramChange(
            plugin.PluginType,
            (int)plugin.SoundCheckChannel,
            kit.BankSelectMSB,
            kit.BankSelectLSB,
            kit.ProgramNumber);
    }

    public void RestoreProgram(Plugin plugin, Kit kit)
    {
        if (plugin == null || kit == null)
        {
            return;
        }

        MidiOutDevice = plugin.MidiOutDevice;
        var connection = _outLease?.Connection;
        if (connection == null || connection.Matches(
            plugin.PluginType,
            (int)plugin.SoundCheckChannel,
            kit.BankSelectMSB,
            kit.BankSelectLSB,
            kit.ProgramNumber))
        {
            return;
        }

        SendProgramChange(plugin, kit);
    }

    public void Dispose()
    {
        FlushMidiIn();
        FlushMidiOut();
    }
}
