using System.Collections.ObjectModel;
using System.Runtime.InteropServices;
using CommunityToolkit.Mvvm.ComponentModel;
using libMidi.Messages.enums;
using libQBAvalonia.Attributes;
using QBDrumMap.Class.Enums;
using QBDrumMap.Class.MapModels;
using QBDrumMap.Contracts.Services;
using QBDrumMap.Extensions;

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
    private static extern int midiOutClose(IntPtr hmo);

    private readonly MidiInProc _midiInCallback;
    private IntPtr _midiInHandle;
    private IntPtr _midiOutHandle;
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

    public MidiService()
    {
        _midiInCallback = OnMidiInMessage;
        RescanDevices();
        MidiInDevState = ConnectState(_midiInHandle);
        MidiOutDevState = ConnectState(_midiOutHandle);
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

        MidiInDevState = ConnectState(_midiInHandle);
    }

    partial void OnMidiOutDeviceChanged(string value)
    {
        FlushMidiOut();

        if (!string.IsNullOrWhiteSpace(value) && OperatingSystem.IsWindows())
        {
            int count = midiOutGetNumDevs();
            for (int i = 0; i < count; i++)
            {
                if (midiOutGetDevCapsW((IntPtr)i, out var caps, (uint)Marshal.SizeOf<MidiOutCaps>()) == 0
                    && caps.szPname == value)
                {
                    try
                    {
                        if (midiOutOpen(out _midiOutHandle, i, IntPtr.Zero, IntPtr.Zero, 0) != 0)
                        {
                            _midiOutHandle = IntPtr.Zero;
                        }
                    }
                    catch
                    {
                        _midiOutHandle = IntPtr.Zero;
                    }
                    break;
                }
            }
        }

        MidiOutDevState = ConnectState(_midiOutHandle);
    }

    private void OnMidiInMessage(IntPtr hMidiIn, int wMsg, IntPtr dwInstance, IntPtr dwParam1, IntPtr dwParam2)
    {
        if (wMsg != MimData || !MidiThruEnabled || _midiOutHandle == IntPtr.Zero)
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
        if (OperatingSystem.IsWindows())
        {
            int count = midiOutGetNumDevs();
            for (int i = 0; i < count; i++)
            {
                if (midiOutGetDevCapsW((IntPtr)i, out var caps, (uint)Marshal.SizeOf<MidiOutCaps>()) == 0)
                {
                    list.Add(caps.szPname);
                }
            }
        }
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

    private static string ConnectState(IntPtr handle) => handle == IntPtr.Zero ? "Not Connected" : "Connected";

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
        if (_midiOutHandle != IntPtr.Zero)
        {
            try
            {
                midiOutClose(_midiOutHandle);
            }
            catch
            {
            }
            _midiOutHandle = IntPtr.Zero;
        }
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
        if (!MidiThruEnabled || _midiOutHandle == IntPtr.Zero || pitch is < 0 or > 127)
        {
            return;
        }

        if (!isFromMidiDevice)
        {
            _soundCheckPitch = pitch;
        }

        int velocity = isFromMidiDevice ? _keyVelocity : SoundCheckVelocity;
        int channel = Math.Clamp(MidiOutChannel - 1, 0, 15);
        uint msg = (uint)((0x90 | channel) | ((pitch & 0x7F) << 8) | ((velocity & 0x7F) << 16));
        midiOutShortMsg(_midiOutHandle, msg);
    }

    public void SendNoteOff(int pitch, bool isFromMidiDevice = false)
    {
        if (!MidiThruEnabled || _midiOutHandle == IntPtr.Zero || pitch is < 0 or > 127)
        {
            return;
        }

        int velocity = isFromMidiDevice ? _keyVelocity : SoundCheckVelocity;
        int channel = Math.Clamp(MidiOutChannel - 1, 0, 15);
        uint msg = (uint)((0x80 | channel) | ((pitch & 0x7F) << 8) | ((velocity & 0x7F) << 16));
        midiOutShortMsg(_midiOutHandle, msg);
    }

    public void SendProgramChange(Plugin plugin, Kit kit)
    {
        if (plugin == null)
        {
            return;
        }

        MidiOutDevice = plugin.MidiOutDevice;
        MidiOutChannel = (int)plugin.SoundCheckChannel;

        if (_midiOutHandle == IntPtr.Zero || kit == null)
        {
            return;
        }

        SendSysExBuffer(SysExHelper.GetExclusiveData(SysExType.GMSystemOff));

        switch (plugin.PluginType)
        {
            case PluginType.GM:
                SendSysExBuffer(SysExHelper.GetExclusiveData(SysExType.GMSystemOn));
                break;
            case PluginType.GM2:
                SendSysExBuffer(SysExHelper.GetExclusiveData(SysExType.GM2SytemOn));
                break;
            case PluginType.GS:
                SendSysExBuffer(SysExHelper.GetExclusiveData(SysExType.GSReset));
                break;
            case PluginType.XG:
                SendSysExBuffer(SysExHelper.GetExclusiveData(SysExType.XGSystemOn));
                break;
        }

        int channel = Math.Clamp((int)plugin.SoundCheckChannel - 1, 0, 15);
        uint msbMsg = (uint)((0xB0 | channel) | (((int)CtrlType.BankMSB & 0x7F) << 8) | ((kit.BankSelectMSB & 0x7F) << 16));
        uint lsbMsg = (uint)((0xB0 | channel) | (((int)CtrlType.BankLSB & 0x7F) << 8) | ((kit.BankSelectLSB & 0x7F) << 16));
        uint pgMsg = (uint)((0xC0 | channel) | ((kit.ProgramNumber & 0x7F) << 8));

        midiOutShortMsg(_midiOutHandle, msbMsg);
        midiOutShortMsg(_midiOutHandle, lsbMsg);
        midiOutShortMsg(_midiOutHandle, pgMsg);
    }

    private void SendSysExBuffer(byte[] buffer)
    {
        if (_midiOutHandle == IntPtr.Zero || buffer == null || buffer.Length == 0)
        {
            return;
        }

        IntPtr dataPtr = Marshal.AllocHGlobal(buffer.Length);
        IntPtr hdrPtr = Marshal.AllocHGlobal(Marshal.SizeOf<MidiHdr>());
        try
        {
            Marshal.Copy(buffer, 0, dataPtr, buffer.Length);
            var hdr = new MidiHdr
            {
                lpData = dataPtr,
                dwBufferLength = (uint)buffer.Length,
                dwBytesRecorded = (uint)buffer.Length,
                dwReserved = new IntPtr[8]
            };
            Marshal.StructureToPtr(hdr, hdrPtr, false);

            int size = Marshal.SizeOf<MidiHdr>();
            if (midiOutPrepareHeader(_midiOutHandle, hdrPtr, size) == 0)
            {
                midiOutLongMsg(_midiOutHandle, hdrPtr, size);
                midiOutUnprepareHeader(_midiOutHandle, hdrPtr, size);
            }
        }
        finally
        {
            Marshal.FreeHGlobal(hdrPtr);
            Marshal.FreeHGlobal(dataPtr);
        }
    }

    public void Dispose()
    {
        FlushMidiIn();
        FlushMidiOut();
    }
}
