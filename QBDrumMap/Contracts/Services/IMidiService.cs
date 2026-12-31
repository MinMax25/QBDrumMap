using System.Collections.ObjectModel;
using System.ComponentModel;
using QBDrumMap.Class.MapModels;

namespace QBDrumMap.Contracts.Services;

public interface IMidiService : INotifyPropertyChanged, IDisposable
{
    ObservableCollection<string> MidiInDevices { get; }

    ObservableCollection<string> MidiOutDevices { get; }

    string MidiInDevice { get; set; }

    string MidiOutDevice { get; set; }

    string MidiInDevState { get; }

    string MidiOutDevState { get; }

    bool MidiThruEnabled { get; set; }

    bool FixedPitchEnabled { get; set; }

    int MidiInFixedPitch { get; set; }

    int MidiOutChannel { get; set; }

    int SoundCheckVelocity { get; set; }

    void SetSoundCheckPitch(int pitch);

    void SendNoteOn(int pitch, bool isFromMidiDevice = false);

    void SendNoteOff(int pitch, bool isFromMidiDevice = false);

    void SendProgramChange(Plugin plugin, Kit kit);

    // 比較試聴などで音源の状態がこのKitと変わった場合だけ、送り直す
    void RestoreProgram(Plugin plugin, Kit kit) => SendProgramChange(plugin, kit);
}
