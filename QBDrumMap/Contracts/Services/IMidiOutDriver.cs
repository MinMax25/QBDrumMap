namespace QBDrumMap.Contracts.Services;

// MIDI出力のOS依存部分。共有管理を実機なしで検証できるように分離する
public interface IMidiOutDriver
{
    // 開けない場合はnullを返す
    IMidiOutPort Open(string deviceName);
}

public interface IMidiOutPort : IDisposable
{
    bool SendShort(uint message);

    // 送信バッファを解放できた時点でtrueになる。呼び出し元は完了を待たずに次の処理へ進んでよい
    Task<bool> SendSysExAsync(byte[] data);
}
