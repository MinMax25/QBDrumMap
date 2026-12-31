using System.ComponentModel;
using CommunityToolkit.Mvvm.ComponentModel;
using libQBAvalonia.UndoRedo;
using QBDrumMap.Class.MapModels;
using QBDrumMap.Extensions;

namespace QBDrumMap.ViewModels.Controls;

// Kit名は重複し得るため、名前ではなくPluginとKitの実体で識別する
public sealed record KitChoice(Plugin Plugin, Kit Kit)
{
    public string DisplayName => $"{Plugin.Name} / {Kit.Name}";
}

public enum PitchSource
{
    None,

    // Kitに直接割り当てられている
    Direct,

    // 同じPartの近いArticulationから補われる
    Neighbor,

    // Part全体に割当がなく、Complementから補われる
    Complement,
}

public sealed record ResolvedPitch(int Pitch, PitchSource Source)
{
    public static readonly ResolvedPitch None = new(-1, PitchSource.None);
}

public enum AssignmentResult
{
    Changed,
    Unchanged,

    // 別のArticulationが割当済みで、上書きの指定がない
    NeedsConfirmation,

    Rejected,
}

// 基準Kitと比較対象Kitを比べ、Articulationを割り当てる処理。
// Partを選び直しても基準Kitを保てるように、Part単位のViewModelとは分けている
public sealed partial class ArticulationComparisonViewModel : ObservableObject, IDisposable
{
    private readonly MapData _mapData;
    private readonly IUndoManager _undoManager;
    private readonly List<KitPitch> _observed = new();

    [ObservableProperty]
    private KitChoice _referenceKit;

    [ObservableProperty]
    private KitChoice _targetKit;

    [ObservableProperty]
    private Articulation _selectedArticulation;

    // nullは固定なし(選択中のArticulationに追従する)
    [ObservableProperty]
    private int? _pinnedReferencePitch;

    [ObservableProperty]
    private string _filterName = string.Empty;

    [ObservableProperty]
    private bool _isUnassignedOnly;

    public ArticulationComparisonViewModel(MapData mapData, IUndoManager undoManager)
    {
        _mapData = mapData;
        _undoManager = undoManager;
        _mapData.Loaded += OnMapDataLoaded;
    }

    public IReadOnlyList<KitChoice> KitChoices =>
        _mapData.Plugins
            .OrderBy(x => x.DisplayOrder)
            .SelectMany(plugin => plugin.Kits.OrderBy(x => x.DisplayOrder).Select(kit => new KitChoice(plugin, kit)))
            .ToArray();

    // 基準Kitで選択中のArticulationが使うPitch。固定中はその番号を返す
    public ResolvedPitch ReferencePitch
    {
        get
        {
            if (!Exists(ReferenceKit))
            {
                return ResolvedPitch.None;
            }

            if (PinnedReferencePitch is int pinned)
            {
                var kitPitch = ReferenceKit.Kit.Pitches.FirstOrDefault(x => x.Pitch == pinned);
                return kitPitch == null
                    ? ResolvedPitch.None
                    : new ResolvedPitch(pinned, IsSelected(kitPitch) ? PitchSource.Direct : PitchSource.None);
            }

            return Resolve(ReferenceKit);
        }
    }

    // 名前のあるPitchだけを、Plugin画面と同じ並びで候補にする
    public IReadOnlyList<KitPitch> Candidates =>
        !Exists(TargetKit)
            ? Array.Empty<KitPitch>()
            : TargetKit.Kit.Pitches
                .Where(x => !x.IsEmpty
                    && (!IsUnassignedOnly || !_mapData.IsValidArticulationID(x.ArticulationID))
                    && TextFilter.Matches(x.Name, FilterName))
                .OrderBy(x => x.DisplayOrder)
                .ToArray();

    // ExportやMIDI変換と同じ解決規則で、そのKitで使われるPitchと由来を返す
    public ResolvedPitch Resolve(KitChoice choice)
    {
        if (!Exists(choice) || SelectedArticulation == null)
        {
            return ResolvedPitch.None;
        }

        var items = ArticulationMap.GetArticulationMap(_mapData, choice.Kit).Items;
        var item = items.FirstOrDefault(x => x.ID == SelectedArticulation.ID);
        if (item == null || item.Pitch < 0)
        {
            return ResolvedPitch.None;
        }

        if (!item.IsSub)
        {
            return new ResolvedPitch(item.Pitch, PitchSource.Direct);
        }

        bool hasDirectInPart = items.Any(x => x.PartID == item.PartID && !x.IsSub);
        return new ResolvedPitch(item.Pitch, hasDirectInPart ? PitchSource.Neighbor : PitchSource.Complement);
    }

    // pitchは比較対象KitのPitchに限る
    public AssignmentResult Assign(KitPitch pitch, bool overwrite = false)
    {
        if (!CanEdit(pitch))
        {
            return AssignmentResult.Rejected;
        }

        if (IsSelected(pitch))
        {
            return AssignmentResult.Unchanged;
        }

        if (_mapData.IsValidArticulationID(pitch.ArticulationID) && !overwrite)
        {
            return AssignmentResult.NeedsConfirmation;
        }

        pitch.ChangeArticulation(SelectedArticulation.ID, _undoManager);
        return AssignmentResult.Changed;
    }

    // 選択中のArticulationの割当だけを解除する。他のPartの割当には触れない
    public AssignmentResult Release(KitPitch pitch)
    {
        if (!CanEdit(pitch))
        {
            return AssignmentResult.Rejected;
        }

        if (!IsSelected(pitch))
        {
            return AssignmentResult.Unchanged;
        }

        pitch.ChangeArticulation(0, _undoManager);
        return AssignmentResult.Changed;
    }

    // 画面の再表示時など、監視していない変更(Kitの削除やComplementの変更)を反映する
    public void Refresh()
    {
        if (ReferenceKit != null && !Exists(ReferenceKit))
        {
            ReferenceKit = null;
        }

        if (TargetKit != null && !Exists(TargetKit))
        {
            TargetKit = null;
        }

        if (SelectedArticulation != null && !_mapData.Articulations.Contains(SelectedArticulation))
        {
            SelectedArticulation = null;
        }

        Observe();
        OnPropertyChanged(nameof(KitChoices));
        NotifyResults();
    }

    public void Dispose()
    {
        _mapData.Loaded -= OnMapDataLoaded;
        StopObserving();
    }

    partial void OnReferenceKitChanged(KitChoice value)
    {
        // Pitch番号の意味はKitごとに異なるため、固定は引き継がない
        PinnedReferencePitch = null;
        Observe();
        NotifyResults();
    }

    partial void OnTargetKitChanged(KitChoice value)
    {
        Observe();
        NotifyResults();
    }

    partial void OnSelectedArticulationChanged(Articulation value) => NotifyResults();

    partial void OnPinnedReferencePitchChanged(int? value) => OnPropertyChanged(nameof(ReferencePitch));

    partial void OnFilterNameChanged(string value) => OnPropertyChanged(nameof(Candidates));

    partial void OnIsUnassignedOnlyChanged(bool value) => OnPropertyChanged(nameof(Candidates));

    private bool Exists(KitChoice choice)
        => choice != null && _mapData.Plugins.Contains(choice.Plugin) && choice.Plugin.Kits.Contains(choice.Kit);

    private bool IsSelected(KitPitch pitch)
        => SelectedArticulation != null && pitch.ArticulationID == SelectedArticulation.ID;

    private bool CanEdit(KitPitch pitch)
        => !_mapData.EditState
            && pitch != null
            && !pitch.IsEmpty
            && SelectedArticulation != null
            && _mapData.Articulations.Contains(SelectedArticulation)
            && Exists(TargetKit)
            && TargetKit.Kit.Pitches.Contains(pitch);

    private void NotifyResults()
    {
        OnPropertyChanged(nameof(ReferencePitch));
        OnPropertyChanged(nameof(Candidates));
    }

    // Undo/Redoや他画面の編集も反映できるように、表示中のKitのPitchを監視する
    private void Observe()
    {
        StopObserving();
        foreach (var choice in new[] { ReferenceKit, TargetKit })
        {
            if (choice == null)
            {
                continue;
            }

            foreach (var pitch in choice.Kit.Pitches)
            {
                if (!_observed.Contains(pitch))
                {
                    pitch.PropertyChanged += OnPitchPropertyChanged;
                    _observed.Add(pitch);
                }
            }
        }
    }

    private void StopObserving()
    {
        foreach (var pitch in _observed)
        {
            pitch.PropertyChanged -= OnPitchPropertyChanged;
        }

        _observed.Clear();
    }

    private void OnPitchPropertyChanged(object sender, PropertyChangedEventArgs e)
    {
        if (e.PropertyName is nameof(KitPitch.ArticulationID) or nameof(KitPitch.Name) or nameof(KitPitch.Separator) or nameof(KitPitch.DisplayOrder))
        {
            NotifyResults();
        }
    }

    // 読込や新規作成で対象が入れ替わるため、選択を持ち越さない
    private void OnMapDataLoaded(object sender, DrumMapIOEventArgs e)
    {
        ReferenceKit = null;
        TargetKit = null;
        SelectedArticulation = null;
        OnPropertyChanged(nameof(KitChoices));
    }
}
