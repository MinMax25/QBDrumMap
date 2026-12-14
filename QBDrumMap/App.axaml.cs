using System.Diagnostics;
using System.Reflection;
using System.Text;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Controls.ApplicationLifetimes;
using Avalonia.Markup.Xaml;
using Avalonia.Threading;
using libQBAvalonia.Attributes;
using libQBAvalonia.DialogServices;
using libQBAvalonia.Localization;
using libQBAvalonia.ProgressServices;
using libQBAvalonia.Settings;
using libQBAvalonia.WindowServices;
using libQBAvalonia.UndoRedo;
using QBDrumMap.ViewModels;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Hosting;
using QBDrumMap.Contracts.Services;
using QBDrumMap.Contracts.Views;
using QBDrumMap.Models;
using QBDrumMap.Services;
using QBDrumMap.Utilities;

namespace QBDrumMap;

public partial class App
    : Application
{
    private static ShutdownCoordinator _shutdownCoordinator;

    private static readonly string SettingFilePath = Path.Combine(
        Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData),
        Assembly.GetExecutingAssembly().GetName().Name,
        "Setting.toml");

    public override void Initialize()
    {
        AvaloniaXamlLoader.Load(this);
    }

    public override void OnFrameworkInitializationCompleted()
    {
        if (ApplicationLifetime is IClassicDesktopStyleApplicationLifetime desktop)
        {
            desktop.ShutdownMode = ShutdownMode.OnMainWindowClose;
            desktop.ShutdownRequested += OnShutdownRequested;
            desktop.Exit += OnExit;
            OnStartup(desktop);
        }

        base.OnFrameworkInitializationCompleted();
    }

    private void OnStartup(IClassicDesktopStyleApplicationLifetime desktop)
    {
        Encoding.RegisterProvider(CodePagesEncodingProvider.Instance);

        try
        {
            MidiDragDropTempStorage.CleanupExpiredTempFiles();
        }
        catch (Exception ex)
        {
            Trace.TraceWarning($"[App] Failed to clean up temporary MIDI drag-and-drop files: {ex.Message}");
        }

        var appLocation = Path.GetDirectoryName(Assembly.GetEntryAssembly().Location);

        LocalizationManager.Instance.RegisterResourceManager("QBDrumMap.Resources", QBDrumMap.Resources.ResourceManager);
        LocalizationManager.Instance.RegisterResourceManager("QBDrumMap.Name", QBDrumMap.Name.ResourceManager);
        LocalizationManager.Instance.Initialize(Path.Combine(appLocation, "Languages"));

        SettingService.ApplyLanguage(SettingService.DefaultLanguage);

        RegisterDialogTexts();

        string appName = Assembly.GetExecutingAssembly().GetName().Name;

        IHost host;
        try
        {
            host = Host.CreateDefaultBuilder(desktop.Args)
                    .ConfigureAppConfiguration(c =>
                    {
                        c.SetBasePath(appLocation);
                    })
                    .ConfigureServices(ConfigureServices)
                    .Build();
        }
        catch (Exception ex)
        {
            ShowStartupFailure(desktop, appName, StartupNotice.HostFailure(ex));
            return;
        }

        SettingLoadReport settingReport;
        try
        {
            settingReport = host.Services.GetRequiredService<ISettingService>().Load();
        }
        catch (Exception ex)
        {
            AbortStartup(desktop, appName, host, StartupNotice.StartupFailure(ex, SettingFilePath));
            return;
        }

        try
        {
            host.StartAsync().GetAwaiter().GetResult();
        }
        catch (Exception ex)
        {
            AbortStartupAfterHostStart(desktop, appName, host, ex);
            return;
        }

        _shutdownCoordinator = CreateShutdownCoordinator(desktop, appName, host);
        if (desktop.MainWindow is Window mainWindow)
        {
            mainWindow.Closing += OnMainWindowClosing;
        }

        NotifySettingReport(desktop, appName, settingReport);
    }

    // 設定読込失敗。Hostは未起動のため、同期で破棄してから通知する
    private static void AbortStartup(IClassicDesktopStyleApplicationLifetime desktop, string appName, IHost host, string message)
    {
        host.Dispose();
        ShowStartupFailure(desktop, appName, message);
    }

    // Host起動の途中で失敗した場合。既に表示されたShellを閉じ、通知のあとHostを破棄する。
    // 旧ShellはMainWindowを差し替えた後に閉じる（MainWindowの終了でShutdownが起きないようにするため）
    // StartAsyncは待たない。起動途中のHostを停止する手段がなく、ApplicationHostServiceの停止は何もしない
    private static void AbortStartupAfterHostStart(IClassicDesktopStyleApplicationLifetime desktop, string appName, IHost host, Exception exception)
    {
        Trace.TraceError($"Host startup failed: {exception}");

        var previousMainWindow = desktop.MainWindow;
        ShowStartupFailure(desktop, appName, StartupNotice.HostFailure(exception));
        previousMainWindow?.Close();
        host.Dispose();
    }

    private static void ShowStartupFailure(IClassicDesktopStyleApplicationLifetime desktop, string appName, string message)
    {
        var dialog = StartupNotice.CreateDialog(appName, message, DialogType.Error);
        desktop.MainWindow = dialog;
        dialog.Show();
    }

    private static void NotifySettingReport(IClassicDesktopStyleApplicationLifetime desktop, string appName, SettingLoadReport report)
    {
        var message = StartupNotice.FromReport(SettingFilePath, report);
        if (message == null)
        {
            return;
        }

        var dialog = StartupNotice.CreateDialog(appName, message, DialogType.Alert);
        dialog.Show(desktop.MainWindow);
    }

    private static ShutdownCoordinator CreateShutdownCoordinator(IClassicDesktopStyleApplicationLifetime desktop, string appName, IHost host)
    {
        return new ShutdownCoordinator(
            saveSettings: () => host.Services.GetService<ISettingService>()?.Save(),
            stopHostAsync: () => host.StopAsync(),
            disposeHost: () => host.Dispose(),
            reportSaveFailure: exception =>
            {
                if (exception is SettingSaveException saveException)
                {
                    StartupNotice.TryShowAndWait(
                        StartupNotice.CreateDialog(appName, StartupNotice.SaveFailure(saveException), DialogType.Error));
                }
            },
            requestShutdown: () => desktop.TryShutdown());
    }

    // ウィンドウの×・Alt+F4・メニューの閉じるは、非同期の終了処理が完了するまでキャンセルして待つ
    private static async void OnMainWindowClosing(object sender, WindowClosingEventArgs e)
    {
        var coordinator = _shutdownCoordinator;
        if (coordinator == null)
        {
            return;
        }

        if (e.CloseReason == WindowCloseReason.OSShutdown)
        {
            // OSの終了は拒否できず、非同期処理の完了も保証できないため、同期の範囲だけで終了する
            coordinator.RunSynchronousShutdown("OSShutdown");
            return;
        }

        if (coordinator.State == ShutdownCoordinator.ShutdownState.Stopped)
        {
            return;
        }

        e.Cancel = true;
        if (coordinator.State == ShutdownCoordinator.ShutdownState.Stopping)
        {
            return;
        }

        try
        {
            if (sender is Window { DataContext: ShellViewModel viewModel } && !await viewModel.ConfirmCloseAsync())
            {
                return;
            }
            coordinator.TryBeginShutdown();
        }
        catch (Exception exception)
        {
            Trace.TraceError($"Close confirmation failed: {exception}");
        }

    }

    // ShutdownRequested は OS 終了専用ではない（実行時の型に OS 判定の情報がない）。
    // 通常のウィンドウ終了はClosingで取り消すため、ここには届かない。
    // Running で届いた場合は StopAsync を待たず、保存と Dispose だけを行い、終了要求は拒否しない。
    // 停止の完了は保証しない。終了処理の実行中に届いた要求は、その処理を妨げないよう拒否する
    private static void OnShutdownRequested(object sender, ShutdownRequestedEventArgs e)
    {
        var coordinator = _shutdownCoordinator;
        if (coordinator == null)
        {
            return;
        }

        switch (coordinator.State)
        {
            case ShutdownCoordinator.ShutdownState.Running:
                coordinator.RunSynchronousShutdown("ShutdownRequested");
                break;
            case ShutdownCoordinator.ShutdownState.Stopping:
                e.Cancel = true;
                break;
        }
    }

    private static void OnExit(object sender, ControlledApplicationLifetimeExitEventArgs e)
    {
        _shutdownCoordinator?.RunSynchronousShutdown("Exit");
    }

    // 二重起動側からの要求で呼ばれる。メインウィンドウの生成前に届いた要求は、これから表示されるため何もしない
    public static void ActivateMainWindow()
    {
        if (Current?.ApplicationLifetime is not IClassicDesktopStyleApplicationLifetime { MainWindow: Window window })
        {
            return;
        }

        if (window is IShellWindow shellWindow)
        {
            shellWindow.ActivateWindow();
        }
        else
        {
            window.Activate();
        }
    }

    private static void RegisterDialogTexts()
    {
        var localization = LocalizationManager.Instance;

        DialogTextProvider.OkButtonText = () => localization.Require(() => QBDrumMap.Resources.Button_OK);
        DialogTextProvider.CancelButtonText = () => localization.Require(() => QBDrumMap.Resources.Button_Cancel);
        DialogTextProvider.YesButtonText = () => localization.Require(() => QBDrumMap.Resources.Button_Yes);
        DialogTextProvider.NoButtonText = () => localization.Require(() => QBDrumMap.Resources.Button_No);
        DialogTextProvider.InformationTitle = () => localization.Require(() => QBDrumMap.Resources.Title_Dialog_Information);
        DialogTextProvider.WarningTitle = () => localization.Require(() => QBDrumMap.Resources.Title_Dialog_Warning);
        DialogTextProvider.ErrorTitle = () => localization.Require(() => QBDrumMap.Resources.Title_Dialog_Error);
        DialogTextProvider.ConfirmTitle = () => localization.Require(() => QBDrumMap.Resources.Title_Dialog_Confirm);
        DialogTextProvider.ClearButtonTooltip = () => localization.Require(() => QBDrumMap.Resources.Title_Command_Clear);
    }

    private void ConfigureServices(HostBuilderContext context, IServiceCollection services)
    {
        services.AddHostedService<ApplicationHostService>();

        services.AddSingleton<IPageService, PageService>();
        services.AddSingleton<INavigationService, NavigationService>();

        services.AddSingleton<ISettingStore<AppSettings>>(
            new TomlSettingStore<AppSettings>(SettingFilePath));

        services.AddSingleton<IDialogService, DialogService>();
        services.AddSingleton<IUndoManager, UndoManager>();
        services.AddSingleton<IProgressDialogService, ProgressDialogService>();
        services.AddSingleton<IWindowService, WindowService>();

        DIAttributeRegistrar.Register(services, Assembly.GetExecutingAssembly());

        services.Configure<AppConfig>(context.Configuration.GetSection(nameof(AppConfig)));
    }
}
