using System.ComponentModel;
using System.Text.Json.Serialization;


namespace QBDrumMap.Class.Cubase;

[JsonConverter(typeof(JsonStringEnumConverter<CubaseVoiceType>))]

public enum CubaseVoiceType
{
    Up1 = 0,
    Down1,
    Up2,
    Down2,
}
