using System.Text.Json.Serialization;

namespace QBDrumMap.Class.Enums;

[JsonConverter(typeof(JsonStringEnumConverter<MIDIFormat>))]
public enum MIDIFormat
{
    Format0 = 0,
    Format1,
}
