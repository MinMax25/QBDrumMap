using System.Diagnostics;
using System.IO.Pipes;
using QBDrumMap.Utilities.Platform;

namespace QBDrumMap.Utilities;

// 前面化補助の呼び出し口。Windowsでのみ補助処理を行い、それ以外のOSでは何もしない。
// 補助の失敗は二重起動処理へ影響させない（Avaloniaの復元とActivate()は常に別途実行される）。
internal static class ForegroundActivation
{
    public static void AllowServerToActivate(NamedPipeClientStream connectedClient)
    {
        if (!OperatingSystem.IsWindows())
        {
            return;
        }

        try
        {
            if (!WindowsForegroundActivation.TryAllowServerToSetForeground(connectedClient.SafePipeHandle, out var failure))
            {
                Trace.TraceWarning($"SingleInstance: 前面化の権限委譲に失敗しました。{failure}");
            }
        }
        catch (Exception ex)
        {
            Trace.TraceWarning($"SingleInstance: 前面化の権限委譲で例外が発生しました。{ex.Message}");
        }
    }
}
