using System.Xml.Linq;

namespace QBDrumMap.Class.Cubase;

public abstract class ListElement<T> where T : ListElementItem
{
    public List<T> Items { get; set; } = new();

    protected ListElement(IEnumerable<T> items)
    {
        Items = items.ToList();
    }

    internal void GetElement(IEnumerable<XElement> elements)
    {
        foreach (var element in elements)
        {
            if (Activator.CreateInstance(typeof(T)) is not T instance)
            {
                throw new ArgumentException();
            }

            instance.GetElement(element);
            Items.Add(instance);
        }
    }

    internal XElement ToElement()
    {
        XElement element = new XElement(
            "list",
            new XAttribute(CubaseAttr.name, GetType().Name.Replace("Element", string.Empty)),
            new XAttribute(CubaseAttr.type, "list")
        );

        foreach (var item in Items)
        {
            element.Add(item.ToElement());
        }

        return element;
    }
}
