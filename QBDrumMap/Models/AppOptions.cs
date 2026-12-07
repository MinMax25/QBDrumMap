namespace QBDrumMap.Models;

// テンプレート利用者がソースコード上で切り替えるアプリのオプション。
public static class AppOptions
{
    // false（既定）：単一起動。二重起動すると、起動済みのウィンドウを呼び出して終了する。
    // true：多重起動。単一起動の制御（Mutex、パイプ）を使わず、常に新しいプロセスを通常起動する。
    // constにすると分岐側が到達不能コードの警告になるため、static readonlyにしている。
    public static readonly bool AllowMultipleInstances = false;
}
