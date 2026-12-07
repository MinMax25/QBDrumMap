using System.Text.Json.Serialization;
using CommunityToolkit.Mvvm.ComponentModel;
using libQBAvalonia.UndoRedo;
using QBDrumMap.Class.MapModels;

namespace QBDrumMap.Class;

public abstract partial class ModelBase : ObservableValidator, IHasDisplayOrder, ICloneable
{
    [JsonIgnore]
    internal MapData Owner { get; set; }

    private int _displayOrder;

    protected IUndoManager UndoManager;

    [JsonIgnore]
    public int DisplayOrder
    {
        get
        {
            return _displayOrder;
        }
        set
        {
            SetProperty(ref _displayOrder, value);
        }
    }

    public void RegisterUndoManager(IUndoManager undoManager)
    {
        UndoManager = undoManager;
    }

    public void UnregisterUndoManager()
    {
        UndoManager = null;
    }

    public void ResetValidation()
    {
        ClearErrors();
    }

    public abstract object Clone();
}