using QBDrumMap.Class.MapModels;

namespace QBDrumMap.Contracts.Services;

// 比較試聴の送り先。channelは1～16
public record AuditionTarget(
    string DeviceName,
    int Channel,
    PluginType PluginType,
    int BankSelectMsb,
    int BankSelectLsb,
    int ProgramNumber)
{
    public static AuditionTarget From(Plugin plugin, Kit kit)
        => new(
            plugin.MidiOutDevice,
            (int)plugin.SoundCheckChannel,
            plugin.PluginType,
            kit.BankSelectMSB,
            kit.BankSelectLSB,
            kit.ProgramNumber);
}

public enum AuditionResult
{
    Played,
    Cancelled,
    Unavailable,
    Restricted,
    Failed,

    // 音を止められず、鳴り続けている可能性がある
    StopFailed,
}

// MidiThruEnabledに依存しない比較試聴。同時に鳴らすのは1音だけ
public interface IMidiAuditionService : IDisposable
{
    // 同じ出力先で音源種別が異なる組み合わせは、互いのResetで状態が壊れるため比較できない
    bool CanCompare(AuditionTarget first, AuditionTarget second);

    // counterpartは比較相手(ない場合はnull)
    Task<AuditionResult> NoteOnAsync(AuditionTarget target, AuditionTarget counterpart, int pitch, int velocity);

    // ボタンを離した時。発音の準備中なら、発音してすぐ止める
    // falseはNote Offを送れず、鳴り続けている可能性があることを示す
    bool NoteOff();

    // 表示している対象が変わった時。準備中の発音は取り消し、接続は保つ。falseの意味はNoteOffと同じ
    bool Cancel();

    // 切替や画面を離れる時。準備中の発音は取り消し、接続を手放す。falseの意味はNoteOffと同じ
    bool StopAll();
}
