using Avalonia;
using Avalonia.Controls;
using QBDrumMap.Class.StudioOne;

namespace QBDrumMap.Views.Controls;

public partial class ScorePitchSelector : UserControl
{
    private const int NOTE_LEFT_OFFSET_PX = 100;
    private const int NOTE_TOP_OFFSET_PX = 40;
    private const int NOTE_TOP_FREEZE_INDEX = 15;
    private const int NOTE_INTERVAL_PX = 5;

    private readonly Visual[] _noteElements;
    private readonly Visual[] _staffElements;
    private readonly Visual[] _noteHeadElements;
    private readonly Visual[] _techniqueElements;

    public static readonly StyledProperty<int> ScorePitchProperty =
        AvaloniaProperty.Register<ScorePitchSelector, int>(nameof(ScorePitch));

    public static readonly StyledProperty<StudioOneNoteHead> NoteHeadProperty =
        AvaloniaProperty.Register<ScorePitchSelector, StudioOneNoteHead>(nameof(NoteHead), StudioOneNoteHead.None);

    public static readonly StyledProperty<StudioOneTechnique> TechniqueProperty =
        AvaloniaProperty.Register<ScorePitchSelector, StudioOneTechnique>(nameof(Technique), StudioOneTechnique.None);

    public int ScorePitch
    {
        get => GetValue(ScorePitchProperty);
        set => SetValue(ScorePitchProperty, value);
    }

    public StudioOneNoteHead NoteHead
    {
        get => GetValue(NoteHeadProperty);
        set => SetValue(NoteHeadProperty, value);
    }

    public StudioOneTechnique Technique
    {
        get => GetValue(TechniqueProperty);
        set => SetValue(TechniqueProperty, value);
    }

    public ScorePitchSelector()
    {
        InitializeComponent();

        _noteElements = [Note0, Note1];
        _staffElements = [StaffTop1, StaffTop2, StaffTop3, StaffTop4, StaffTop5, StaffTop6];
        _noteHeadElements = [nhNo, nhdX, nhSl, nhCX, nhTr, nhDi];
        _techniqueElements = [circ, ccir, plus, trm1, trm2, trm3, stac];

        HideAllNotesAndStaffs();

        Canvas.SetLeft(Note0, NOTE_LEFT_OFFSET_PX);
        Canvas.SetLeft(Note1, NOTE_LEFT_OFFSET_PX);
    }

    protected override void OnPropertyChanged(AvaloniaPropertyChangedEventArgs change)
    {
        base.OnPropertyChanged(change);

        if (change.Property == ScorePitchProperty
            || change.Property == NoteHeadProperty
            || change.Property == TechniqueProperty)
        {
            UpdateView();
        }
    }

    private void UpdateView()
    {
        var noteInfo = StudioOneScore.ScoreNotePitches.FirstOrDefault(x => x.Pitch == ScorePitch);

        if (noteInfo == null)
        {
            HideAllNotesAndStaffs();
            return;
        }

        int idx = StudioOneScore.ScoreNotePitches.FindIndex(x => x.Pitch == ScorePitch);
        int top = Math.Min(idx, NOTE_TOP_FREEZE_INDEX);

        Canvas.SetTop(Note0, NOTE_TOP_OFFSET_PX + idx * NOTE_INTERVAL_PX);
        Canvas.SetTop(Note1, NOTE_TOP_OFFSET_PX + top * NOTE_INTERVAL_PX);

        UpdateStaffLines(noteInfo);
        UpdateNotesVisibility(idx != 0);
        UpdateNoteHead();
        UpdateTechnique();
    }

    private void HideAllNotesAndStaffs()
    {
        foreach (var element in _noteElements.Concat(_staffElements))
        {
            element.SetVisibility(false);
        }
    }

    private void UpdateStaffLines(ScoreNotePitch pitch)
    {
        _staffElements.SetVisibility(pitch);
    }

    private void UpdateNotesVisibility(bool isVisible)
    {
        foreach (var note in _noteElements)
        {
            note.SetVisibility(isVisible);
        }
    }

    private void UpdateNoteHead()
    {
        var head = StudioOneScore.NoteHeadVisibilities.FirstOrDefault(x => x.NoteHead == NoteHead);
        _noteHeadElements.SetVisibility(head);
    }

    private void UpdateTechnique()
    {
        var technique = StudioOneScore.TechniqueVisibilities.FirstOrDefault(x => x.Technique == Technique);
        _techniqueElements.SetVisibility(technique);
    }
}
