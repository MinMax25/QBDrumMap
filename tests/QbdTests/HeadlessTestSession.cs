using Avalonia;
using Avalonia.Headless;

namespace UnitTest;

internal static class HeadlessTestSession
{
    // 描画基盤の異なるセッションを1プロセスで併用するとフォントの型変換で失敗するため、
    // 文字の収まりを確認できるSkia描画の1セッションを全テストで共有する
    public static readonly Lazy<HeadlessUnitTestSession> Instance =
        new(() => HeadlessUnitTestSession.StartNew(typeof(HeadlessTestSession)));

    public static AppBuilder BuildAvaloniaApp()
        => AppBuilder.Configure<QBDrumMap.App>()
            .UseSkia()
            .UseHeadless(new AvaloniaHeadlessPlatformOptions { UseHeadlessDrawing = false, ShouldRenderOnUIThread = true });
}
