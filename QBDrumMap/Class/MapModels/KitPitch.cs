using System.Text.Json.Serialization;
using CommunityToolkit.Mvvm.ComponentModel;
using libQBAvalonia.UndoRedo;
using QBDrumMap.Class.CustomValidations;

namespace QBDrumMap.Class.MapModels;

public partial class KitPitch : ModelBase
{
    [ObservableProperty]
    private int pitch;

    [ObservableProperty]
    [ValidateKitPitch]
    [NotifyDataErrorInfo]
    private string name;

    [ObservableProperty]
    private int articulationID;

    [ObservableProperty]
    private Separator separator;

    [JsonIgnore]
    public string Note
    {
        get
        {
            return libMidi.Messages.Pitch.NoteName(this.Pitch);
        }
    }

    [JsonIgnore]
    public bool IsEmpty
    {
        get
        {
            return string.IsNullOrWhiteSpace(Name);
        }
    }

    // 指定の履歴に1件だけ記録して割当を変える。他画面が登録したUndoManagerがあっても、そちらには記録しない
    public void ChangeArticulation(int newArticulationID, IUndoManager undoManager)
    {
        int oldArticulationID = ArticulationID;
        if (IsEmpty || oldArticulationID == newArticulationID)
        {
            return;
        }

        UnrecordedArticulationID = newArticulationID;
        undoManager.PushAction(new PropertyChangeAction<int>(() => UnrecordedArticulationID, oldArticulationID, newArticulationID));
    }

    // 履歴の適用(Undo/Redo)でも、登録中のUndoManagerへ記録させないための経路
    private int UnrecordedArticulationID
    {
        get => ArticulationID;
        set
        {
            var registered = UndoManager;
            UndoManager = null;
            try
            {
                ArticulationID = value;
            }
            finally
            {
                UndoManager = registered;
            }
        }
    }

    partial void OnPitchChanged(int oldValue, int newValue)
    {
        UndoManager?.RegisterPropertyChange(() => Pitch, oldValue, newValue);
    }

    partial void OnNameChanged(string oldValue, string newValue)
    {
        if (UndoManager is not null && !UndoManager.IsExecutingUndoRedo)
        {
            var compound = new CompoundUndoableAction();
            compound.Add(new PropertyChangeAction<string>(() => Name, oldValue, newValue));

            if (string.IsNullOrWhiteSpace(newValue))
            {
                compound.Add(new PropertyChangeAction<int>(() => ArticulationID, ArticulationID, 0));
                compound.Add(new PropertyChangeAction<Separator>(() => Separator, Separator, Separator.None));

                ArticulationID = 0;
                Separator = Separator.None;
            }

            UndoManager.PushAction(compound);
        }

        OnPropertyChanged(nameof(IsEmpty));
    }

    partial void OnArticulationIDChanging(int oldValue, int newValue)
    {
        if (IsEmpty)
        {
            return;
        }
        UndoManager?.RegisterPropertyChange(() => ArticulationID, oldValue, newValue);
    }

    partial void OnSeparatorChanging(Separator oldValue, Separator newValue)
    {
        if (IsEmpty)
        {
            return;
        }
        UndoManager?.RegisterPropertyChange(() => Separator, oldValue, newValue);
    }

    public override object Clone()
    {
        return new KitPitch
        {
            Pitch = Pitch,
            Name = Name,
            ArticulationID = ArticulationID,
            Separator = Separator,
            DisplayOrder = DisplayOrder
        };
    }
}