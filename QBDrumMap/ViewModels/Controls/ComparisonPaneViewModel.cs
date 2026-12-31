using System.Collections.ObjectModel;
using System.Collections.Specialized;
using System.ComponentModel;
using System.Diagnostics;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using libQBAvalonia.DialogServices;
using libQBAvalonia.Localization;
using QBDrumMap.Class.MapModels;
using QBDrumMap.Contracts.Services;

namespace QBDrumMap.ViewModels.Controls;

// ComboBoxの選択が作り直しで外れないように、同じKitには同じインスタンスを使い続ける
public sealed partial class KitOption : ObservableObject
{
    [ObservableProperty]
    private string _displayName;

    public KitOption(KitChoice choice)
    {
        Choice = choice;
        _displayName = choice.DisplayName;
    }

    public KitChoice Choice { get; }
}

// 比較対象Kitの候補1行
public sealed partial class CandidateRow : ObservableObject
{
    [ObservableProperty]
    private string _name;

    [ObservableProperty]
    private string _articulationName;

    [ObservableProperty]
    private string _actionText;

    [ObservableProperty]
    private bool _canToggle;

    public CandidateRow(KitPitch pitch) => KitPitch = pitch;

    public KitPitch KitPitch { get; }

    public int Pitch => KitPitch.Pitch;

    public string Note => KitPitch.Note;
}

// 最後に試聴を要求した時の表示内容。変わった場合は音と準備中の要求を止める
internal sealed record AuditionSource(
    bool IsReference,
    KitChoice Kit,
    AuditionTarget Target,
    int Pitch,
    Articulation Articulation,
    int? Pinned);

// 比較ペインの画面状態。Partを切り替えても保つため、PartsViewModelが1つだけ持つ
public sealed partial class ComparisonPaneViewModel : ObservableObject, IDisposable
{
    private readonly MapData _mapData;
    private readonly IDialogService _dialog;
    private readonly ISettingService _settingService;
    private readonly IMidiService _midiService;
    private readonly IMidiAuditionService _audition;
    private readonly List<Action> _unsubscribe = new();

    // 後から届いた古い試聴結果で表示を上書きしないための番号
    private int _playSequence;
    private bool _isUpdating;
    private bool _isConfirming;
    private bool _disposed;
    private bool _isAway;
    private AuditionSource _source;
    private string _statusKey;
    private string _statusFallback;

    public ComparisonPaneViewModel(
        MapData mapData,
        ArticulationComparisonViewModel comparison,
        IDialogService dialog,
        ISettingService settingService,
        IMidiService midiService,
        IMidiAuditionService audition)
    {
        _mapData = mapData;
        Comparison = comparison;
        _dialog = dialog;
        _settingService = settingService;
        _midiService = midiService;
        _audition = audition;

        Comparison.PropertyChanged += OnComparisonPropertyChanged;
        _mapData.Loaded += OnMapDataLoaded;
        _mapData.EditStateChanged += OnMapDataEditStateChanged;
        _midiService.PropertyChanged += OnMidiServicePropertyChanged;
        LocalizationManager.Instance.PropertyChanged += OnLanguageChanged;

        ObserveStructure();
        Update();
    }

    public ArticulationComparisonViewModel Comparison { get; }

    public ObservableCollection<KitOption> KitOptions { get; } = new();

    public ObservableCollection<KitPitch> ReferencePitchOptions { get; } = new();

    public ObservableCollection<CandidateRow> Candidates { get; } = new();

    public bool IsOpen
    {
        get => _settingService.IsPartComparisonPaneOpen;
        set
        {
            if (IsOpen == value)
            {
                return;
            }

            _settingService.IsPartComparisonPaneOpen = value;
            if (value)
            {
                Refresh();
            }
            else
            {
                Stop();
            }

            OnPropertyChanged();
        }
    }

    public double PaneWidth
    {
        get => _settingService.PartComparisonPaneWidth;
        set
        {
            if (value > 0 && PaneWidth != value)
            {
                _settingService.PartComparisonPaneWidth = value;
                OnPropertyChanged();
            }
        }
    }

    public KitOption SelectedReference
    {
        get => FindOption(Comparison.ReferenceKit);
        set
        {
            // 画面の作り直しで届くnullは無視する(利用者はnullを選べない)
            if (value == null || _isUpdating || value.Choice == Comparison.ReferenceKit)
            {
                return;
            }

            Comparison.ReferenceKit = value.Choice;
        }
    }

    public KitOption SelectedTarget
    {
        get => FindOption(Comparison.TargetKit);
        set
        {
            if (value == null || _isUpdating || value.Choice == Comparison.TargetKit)
            {
                return;
            }

            Comparison.TargetKit = value.Choice;
        }
    }

    // 追従中はArticulationに合わせて変わる。利用者が別の音を選んだら固定する
    public KitPitch SelectedReferencePitch
    {
        get
        {
            int pitch = Comparison.ReferencePitch.Pitch;
            return ReferencePitchOptions.FirstOrDefault(x => x.Pitch == pitch);
        }
        set
        {
            if (value == null || _isUpdating || value == SelectedReferencePitch)
            {
                return;
            }

            Comparison.PinnedReferencePitch = value.Pitch;
        }
    }

    public bool IsPinned
    {
        get => Comparison.PinnedReferencePitch.HasValue;
        set
        {
            if (_isUpdating || value == IsPinned)
            {
                return;
            }

            int current = Comparison.ReferencePitch.Pitch;
            Comparison.PinnedReferencePitch = value && current >= 0 ? current : null;
            OnPropertyChanged();
        }
    }

    public bool CanPin => IsPinned || Comparison.ReferencePitch.Pitch >= 0;

    public string FilterName
    {
        get => Comparison.FilterName;
        set => Comparison.FilterName = value ?? string.Empty;
    }

    public bool IsUnassignedOnly
    {
        get => Comparison.IsUnassignedOnly;
        set => Comparison.IsUnassignedOnly = value;
    }

    public int Velocity
    {
        get => _midiService.SoundCheckVelocity;
        set
        {
            if (value is >= 1 and <= 127 && _midiService.SoundCheckVelocity != value)
            {
                _midiService.SoundCheckVelocity = value;
                OnPropertyChanged();
            }
        }
    }

    public string ReferenceSourceText => SourceText(Comparison.ReferencePitch);

    // 比較対象Kitで、選択中のArticulationがいま使う音
    public string TargetSourceText
    {
        get
        {
            var articulation = Comparison.SelectedArticulation;
            if (articulation == null || Comparison.TargetKit == null)
            {
                return string.Empty;
            }

            var resolved = Comparison.Resolve(Comparison.TargetKit);
            string source = resolved.Pitch < 0 ? SourceText(resolved) : $"{resolved.Pitch} {SourceText(resolved)}";
            return $"{articulation.Name}: {source}";
        }
    }

    // 同じ出力先で音源種別が異なる組み合わせは、試聴できない
    public bool IsRestricted
    {
        get
        {
            var reference = Target(Comparison.ReferenceKit);
            var target = Target(Comparison.TargetKit);
            return !_audition.CanCompare(reference, target);
        }
    }

    public bool CanPlayReference => !IsRestricted && Comparison.ReferencePitch.Pitch >= 0;

    public bool CanPlayCandidate => !IsRestricted;

    public string StatusText => _statusKey == null ? string.Empty : Text(_statusKey, _statusFallback);

    public bool HasStatus => _statusKey != null;

    // 表示中の知らせの種類(テスト用)
    internal string StatusKey => _statusKey;

    // 選択中のArticulationを割当先にする
    public void SelectArticulation(Articulation articulation) => Comparison.SelectedArticulation = articulation;

    // 画面の再表示時に、監視していなかった間の変更を反映する
    public void Refresh()
    {
        ObserveStructure();
        Comparison.Refresh();
        Update();
    }

    // 画面へ戻る時
    public void Enter()
    {
        _isAway = false;
        Refresh();
    }

    // 画面を離れる時
    public void Leave()
    {
        _isAway = true;
        Stop();
    }

    // 準備中の発音を取り消して音を止める。接続は保つ
    public void CancelAudition()
    {
        _playSequence++;
        _source = null;
        if (!_audition.Cancel())
        {
            SetStopFailed();
        }
    }

    // ペインが閉じているか、別の画面を表示している
    private bool IsHidden => !IsOpen || _isAway;

    [RelayCommand]
    private void Toggle() => IsOpen = !IsOpen;

    [RelayCommand]
    private void NoteOnReference()
    {
        if (CanPlayReference)
        {
            _ = PlayAsync(Comparison.ReferenceKit, Comparison.TargetKit, Comparison.ReferencePitch.Pitch);
        }
    }

    [RelayCommand]
    private void NoteOnCandidate(object value)
    {
        if (CanPlayCandidate && value is CandidateRow row)
        {
            _ = PlayAsync(Comparison.TargetKit, Comparison.ReferenceKit, row.Pitch);
        }
    }

    [RelayCommand]
    private void NoteOff() => ReleaseNote();

    [RelayCommand]
    private async Task ToggleAssignmentAsync(object value)
    {
        if (value is not CandidateRow row || _isConfirming)
        {
            return;
        }

        var pitch = row.KitPitch;
        var articulation = Comparison.SelectedArticulation;
        if (articulation != null && pitch.ArticulationID == articulation.ID)
        {
            Comparison.Release(pitch);
            return;
        }

        if (Comparison.Assign(pitch) != AssignmentResult.NeedsConfirmation)
        {
            return;
        }

        var targetKit = Comparison.TargetKit;
        int assignedID = pitch.ArticulationID;
        string message = string.Format(
            Text("Comparison_Overwrite", "{0} {1} is assigned to {2}. Replace it with {3}?"),
            pitch.Pitch,
            pitch.Name,
            ArticulationName(assignedID),
            articulation.Name);

        bool confirmed;
        _isConfirming = true;
        try
        {
            confirmed = await _dialog.ShowConfirmAsync(message, Text("Comparison_Assign", "Assign")) == true;
        }
        finally
        {
            _isConfirming = false;
        }

        if (!confirmed)
        {
            return;
        }

        // 確認中に対象が変わった場合は、表示した内容と違う割当になるため中止する
        if (_disposed
            || Comparison.SelectedArticulation != articulation
            || Comparison.TargetKit != targetKit
            || pitch.ArticulationID != assignedID)
        {
            SetStatus("Comparison_SelectionChanged", "The selection changed, so nothing was assigned.");
            return;
        }

        Comparison.Assign(pitch, overwrite: true);
    }

    private void ReleaseNote()
    {
        if (!_audition.NoteOff())
        {
            SetStopFailed();
        }
    }

    // 準備中の発音を取り消し、接続を手放す
    private void Stop(bool alert = false)
    {
        _playSequence++;
        _source = null;
        if (!_audition.StopAll())
        {
            SetStopFailed(alert);
        }
    }

    private async Task PlayAsync(KitChoice choice, KitChoice other, int pitch)
    {
        var target = Target(choice);
        if (target == null || pitch < 0)
        {
            return;
        }

        int sequence = ++_playSequence;
        bool isReference = choice == Comparison.ReferenceKit && pitch == Comparison.ReferencePitch.Pitch;
        _source = new AuditionSource(isReference, choice, target, pitch, Comparison.SelectedArticulation, Comparison.PinnedReferencePitch);
        AuditionResult result;
        try
        {
            result = await _audition.NoteOnAsync(target, Target(other), pitch, Velocity);
        }
        catch (Exception ex)
        {
            Trace.TraceError($"[ComparisonPaneViewModel] NoteOn failed: {ex}");
            result = AuditionResult.Failed;
        }

        // 停止失敗は、後続の操作があっても知らせる
        if (sequence != _playSequence && result != AuditionResult.StopFailed)
        {
            return;
        }

        switch (result)
        {
            case AuditionResult.Played:
                SetStatus(null, null);
                break;
            case AuditionResult.Unavailable:
                SetStatus("Comparison_Unavailable", "The MIDI output device is not available.");
                break;
            case AuditionResult.Restricted:
                SetStatus("Comparison_Restricted", "Different plugin types on the same output device cannot be compared.");
                break;
            case AuditionResult.Failed:
                SetStatus("Comparison_Failed", "Failed to send the MIDI message.");
                break;
            case AuditionResult.StopFailed:
                SetStopFailed();
                break;
        }
    }

    // 画面内の表示が見えない場合は、警告ダイアログでも知らせる
    private void SetStopFailed(bool alert = false)
    {
        SetStatus("Comparison_StopFailed", "Failed to stop the note. It may still be sounding.");
        if ((alert || IsHidden) && !_disposed)
        {
            _ = _dialog?.ShowAlertAsync(StatusText);
        }
    }

    private bool IsSourceChanged()
    {
        var source = _source;
        if (source == null)
        {
            return false;
        }

        if (source.Articulation != Comparison.SelectedArticulation || Target(source.Kit) != source.Target)
        {
            return true;
        }

        return source.IsReference
            ? source.Kit != Comparison.ReferenceKit
                || source.Pitch != Comparison.ReferencePitch.Pitch
                || source.Pinned != Comparison.PinnedReferencePitch
            : source.Kit != Comparison.TargetKit || Candidates.All(x => x.Pitch != source.Pitch);
    }

    private void SetStatus(string key, string fallback)
    {
        _statusKey = key;
        _statusFallback = fallback;
        OnPropertyChanged(nameof(StatusText));
        OnPropertyChanged(nameof(HasStatus));
    }

    private AuditionTarget Target(KitChoice choice)
        => choice == null ? null : AuditionTarget.From(choice.Plugin, choice.Kit);

    private KitOption FindOption(KitChoice choice)
        => choice == null ? null : KitOptions.FirstOrDefault(x => x.Choice == choice);

    private string ArticulationName(int id)
        => _mapData.Articulations.FirstOrDefault(x => x.ID == id)?.Name ?? string.Empty;

    private static string SourceText(ResolvedPitch resolved) => resolved.Source switch
    {
        PitchSource.Direct => Text("Comparison_SourceDirect", "Assigned"),
        PitchSource.Neighbor => Text("Comparison_SourceNeighbor", "Borrowed from the part"),
        PitchSource.Complement => Text("Comparison_SourceComplement", "Complement"),
        _ => Text("Comparison_SourceNone", "Not assigned"),
    };

    // 一覧は作り直さずに差分を反映し、選択とスクロール位置を保つ
    private void Update()
    {
        if (_isUpdating || _disposed)
        {
            return;
        }

        _isUpdating = true;
        try
        {
            var choices = Comparison.KitChoices;
            Synchronize(KitOptions, choices.Select(x => KitOptions.FirstOrDefault(o => o.Choice == x) ?? new KitOption(x)).ToArray());
            foreach (var option in KitOptions)
            {
                option.DisplayName = option.Choice.DisplayName;
            }

            var reference = Comparison.ReferenceKit;
            Synchronize(
                ReferencePitchOptions,
                reference == null || FindOption(reference) == null
                    ? Array.Empty<KitPitch>()
                    : reference.Kit.Pitches.Where(x => !x.IsEmpty).OrderBy(x => x.DisplayOrder).ToArray());

            var candidates = Comparison.Candidates;
            Synchronize(Candidates, candidates.Select(x => Candidates.FirstOrDefault(r => r.KitPitch == x) ?? new CandidateRow(x)).ToArray());

            var selected = Comparison.SelectedArticulation;
            foreach (var row in Candidates)
            {
                bool isSelected = selected != null && row.KitPitch.ArticulationID == selected.ID;
                row.Name = row.KitPitch.Name;
                row.ArticulationName = ArticulationName(row.KitPitch.ArticulationID);
                row.ActionText = isSelected ? Text("Comparison_Release", "Release") : Text("Comparison_Assign", "Assign");
                row.CanToggle = selected != null && !_mapData.EditState;
            }
        }
        finally
        {
            _isUpdating = false;
        }

        if (IsSourceChanged())
        {
            CancelAudition();
        }

        // 一覧の更新後に選択を通知し直す
        foreach (var name in new[]
        {
            nameof(SelectedReference), nameof(SelectedTarget), nameof(SelectedReferencePitch),
            nameof(IsPinned), nameof(CanPin), nameof(ReferenceSourceText), nameof(TargetSourceText),
            nameof(IsRestricted), nameof(CanPlayReference), nameof(CanPlayCandidate),
            nameof(FilterName), nameof(IsUnassignedOnly),
        })
        {
            OnPropertyChanged(name);
        }
    }

    private static void Synchronize<T>(ObservableCollection<T> target, IReadOnlyList<T> source)
        where T : class
    {
        for (int i = target.Count - 1; i >= 0; i--)
        {
            if (!source.Contains(target[i]))
            {
                target.RemoveAt(i);
            }
        }

        for (int i = 0; i < source.Count; i++)
        {
            int current = target.IndexOf(source[i]);
            if (current < 0)
            {
                target.Insert(i, source[i]);
            }
            else if (current != i)
            {
                target.Move(current, i);
            }
        }
    }

    // Kit一覧と解決結果に影響する追加・削除・改名・並び・Complementの変更を監視する
    private void ObserveStructure()
    {
        StopObservingStructure();

        Watch(_mapData.Plugins);
        foreach (var plugin in _mapData.Plugins)
        {
            WatchItem(plugin, nameof(Plugin.Name), nameof(Plugin.DisplayOrder), nameof(Plugin.MidiOutDevice), nameof(Plugin.PluginType));
            Watch(plugin.Kits);
            foreach (var kit in plugin.Kits)
            {
                WatchItem(kit, nameof(Kit.Name), nameof(Kit.DisplayOrder));
            }
        }

        Watch(_mapData.Parts);
        foreach (var part in _mapData.Parts)
        {
            Watch(part.Articulations);
            foreach (var articulation in part.Articulations)
            {
                WatchItem(articulation, nameof(Articulation.Name), nameof(Articulation.DisplayOrder), nameof(Articulation.Complement));
            }
        }
    }

    private void Watch(INotifyCollectionChanged collection)
    {
        collection.CollectionChanged += OnStructureChanged;
        _unsubscribe.Add(() => collection.CollectionChanged -= OnStructureChanged);
    }

    private void WatchItem(INotifyPropertyChanged item, params string[] properties)
    {
        PropertyChangedEventHandler handler = (_, e) =>
        {
            if (properties.Contains(e.PropertyName))
            {
                Comparison.Refresh();
            }
        };
        item.PropertyChanged += handler;
        _unsubscribe.Add(() => item.PropertyChanged -= handler);
    }

    private void StopObservingStructure()
    {
        foreach (var unsubscribe in _unsubscribe)
        {
            unsubscribe();
        }

        _unsubscribe.Clear();
    }

    private void OnStructureChanged(object sender, NotifyCollectionChangedEventArgs e)
    {
        ObserveStructure();
        Comparison.Refresh();
    }

    private void OnComparisonPropertyChanged(object sender, PropertyChangedEventArgs e)
    {
        if (e.PropertyName is nameof(ArticulationComparisonViewModel.ReferencePitch)
            or nameof(ArticulationComparisonViewModel.Candidates)
            or nameof(ArticulationComparisonViewModel.KitChoices))
        {
            Update();
        }
    }

    private void OnMapDataLoaded(object sender, DrumMapIOEventArgs e)
    {
        // 停止に失敗した場合の表示が残るように、前の知らせは先に消す
        SetStatus(null, null);
        Stop(alert: true);
        ObserveStructure();
        Update();
    }

    private void OnMapDataEditStateChanged(object sender, PropertyChangedEventArgs e) => Update();

    private void OnMidiServicePropertyChanged(object sender, PropertyChangedEventArgs e)
    {
        if (e.PropertyName == nameof(IMidiService.SoundCheckVelocity))
        {
            OnPropertyChanged(nameof(Velocity));
        }
    }

    private void OnLanguageChanged(object sender, PropertyChangedEventArgs e)
    {
        Update();
        OnPropertyChanged(nameof(StatusText));
    }

    private static string Text(string key, string fallback)
        => LocalizationManager.Instance[$"QBDrumMap.Resources.{key}"] ?? fallback;

    public void Dispose()
    {
        if (_disposed)
        {
            return;
        }

        _disposed = true;
        Stop();

        StopObservingStructure();
        Comparison.PropertyChanged -= OnComparisonPropertyChanged;
        _mapData.Loaded -= OnMapDataLoaded;
        _mapData.EditStateChanged -= OnMapDataEditStateChanged;
        _midiService.PropertyChanged -= OnMidiServicePropertyChanged;
        LocalizationManager.Instance.PropertyChanged -= OnLanguageChanged;
        Comparison.Dispose();
    }
}
