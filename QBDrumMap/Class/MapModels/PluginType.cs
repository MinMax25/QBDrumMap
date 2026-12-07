using System.ComponentModel;
using System.Text.Json.Serialization;


namespace QBDrumMap.Class.MapModels;

[JsonConverter(typeof(JsonStringEnumConverter<PluginType>))]

public enum PluginType
{
    None,
    GM,
    GM2,
    GS,
    XG
}
