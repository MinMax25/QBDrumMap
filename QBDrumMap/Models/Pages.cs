using System.Text.Json.Serialization;

namespace QBDrumMap.Models;

[JsonConverter(typeof(JsonStringEnumConverter<Pages>))]
public enum Pages
{
    Page1,
    Page2,
    Page3,
    Page4,
    Page5,
    PluginPage,
    PartsPage,
    ArticulationsPage,
    ExportPage,
    ConvertMidiPage
}
