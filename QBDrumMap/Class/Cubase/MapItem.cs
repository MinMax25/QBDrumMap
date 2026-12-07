namespace QBDrumMap.Class.Cubase;

public class MapItem : ListElementItem
{
    public int INote { get; set; }

    public int ONote { get; set; }

    public int Channel { get; set; } = -1;

    public float Length { get; set; } = 200;

    public int Mute { get; set; }

    public int DisplayNote { get; set; }

    public int HeadSymbol { get; set; }

    public int Voice { get; set; }

    public int PortIndex { get; set; }

    public string Name { get; set; } = string.Empty;

    public int QuantizeIndex { get; set; }

    public int NoteheadSet { get; set; }

    public string InstrumentEntityID { get; set; } = string.Empty;

    public string TechniqueEntityID { get; set; } = string.Empty;

    public MapItem()
    {
    }

    public MapItem(string name, int inote)
    {
        Name = name;
        INote = inote;
        ONote = inote;
        DisplayNote = inote;
    }

    public override string ToString()
    {
        var fields = GetType().GetProperties().Select(x =>
        {
            return new { name = x.Name, value = x.GetValue(this) };
        });

        return string.Join(", ", fields.Select(x =>
        {
            return $"{x.name} = {x.value}";
        }).ToArray());
    }
}
