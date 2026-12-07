using System.Reflection;
using Avalonia;
using Avalonia.Threading;
using QBDrumMap.Models;
using QBDrumMap.Utilities;

namespace QBDrumMap;

internal static class Program
{
    [STAThread]
    public static void Main(string[] args)
    {
        if (AppOptions.AllowMultipleInstances)
        {
            BuildAvaloniaApp().StartWithClassicDesktopLifetime(args);
            return;
        }

        var appName = Assembly.GetExecutingAssembly().GetName().Name + ".Avalonia";

        // Avalonia初期化の前に判定し、二重起動側はUIを作らずに終了する
        using var guard = SingleInstanceGuard.TryAcquire(appName);
        if (guard == null)
        {
            SingleInstanceGuard.RequestActivation(appName);
            return;
        }

        BuildAvaloniaApp()
            .AfterSetup(_ => guard.StartServer(() => Dispatcher.UIThread.Post(App.ActivateMainWindow)))
            .StartWithClassicDesktopLifetime(args);
    }

    public static AppBuilder BuildAvaloniaApp()
    {
        return AppBuilder.Configure<App>()
            .UsePlatformDetect()
            .LogToTrace();
    }
}
