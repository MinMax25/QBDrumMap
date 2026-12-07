using System.ComponentModel;
using System.Runtime.InteropServices;
using System.Runtime.Versioning;
using Microsoft.Win32.SafeHandles;

namespace QBDrumMap.Utilities.Platform;

// Windows専用。P/Invokeはこのクラスに集約する。呼び出しは ForegroundActivation 経由で行うこと。
[SupportedOSPlatform("windows")]
internal static class WindowsForegroundActivation
{
    [DllImport("kernel32.dll", SetLastError = true)]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static extern bool GetNamedPipeServerProcessId(SafePipeHandle pipe, out uint serverProcessId);

    [DllImport("user32.dll", SetLastError = true)]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static extern bool AllowSetForegroundWindow(uint processId);

    // 接続済みパイプの相手（先行プロセス）へ、前面化の権限を委譲する。
    // 委譲の成否のみを返す。実際にウィンドウが前面になるかは、先行プロセス側のActivate()とOSの判断による。
    public static bool TryAllowServerToSetForeground(SafePipeHandle connectedClientPipe, out string failure)
    {
        if (!GetNamedPipeServerProcessId(connectedClientPipe, out var serverProcessId) || serverProcessId == 0)
        {
            failure = $"先行プロセスのPIDを取得できませんでした。{new Win32Exception(Marshal.GetLastPInvokeError()).Message}";
            return false;
        }

        if (!AllowSetForegroundWindow(serverProcessId))
        {
            failure = $"AllowSetForegroundWindow(PID={serverProcessId})が失敗しました。{new Win32Exception(Marshal.GetLastPInvokeError()).Message}";
            return false;
        }

        failure = null;
        return true;
    }
}
