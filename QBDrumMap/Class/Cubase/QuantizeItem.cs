namespace QBDrumMap.Class.Cubase;

public class QuantizeItem : ListElementItem
{
    public int Grid { get; set; } = 4;

    public int Type { get; set; }

    public float Swing { get; set; }

    public int Legato { get; set; } = 50;
}
