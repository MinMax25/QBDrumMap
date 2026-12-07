using libMidi.Messages;

namespace QBDrumMap.Class.MapModels;

public record ArticulationMapItem
{
    public MapData Owner { get; set; }

    public int ID { get; set; }

    public string Name { get; set; } = string.Empty;

    public bool IsSub { get; set; }

    public int PartID { get; set; }

    public int Order { get; set; }

    public int Complement { get; set; }

    public List<int> Pitches { get; } = [];

    public int Pitch => Pitches.Any() ? Pitches[0] : -1;

    public string Note => Pitch >= 0 ? Pitch.NoteName() : string.Empty;

    public string PitchesText => string.Join(", ", Pitches);
}
