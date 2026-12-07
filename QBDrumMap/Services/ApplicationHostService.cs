using Avalonia;
using Avalonia.Controls;
using Avalonia.Controls.ApplicationLifetimes;
using Microsoft.Extensions.Hosting;
using QBDrumMap.Contracts.Activation;
using QBDrumMap.Contracts.Services;
using QBDrumMap.Contracts.Views;
using QBDrumMap.Models;
using QBDrumMap.ViewModels;

namespace QBDrumMap.Services;

public class ApplicationHostService : IHostedService
{
    private readonly IServiceProvider _serviceProvider;
    private readonly INavigationService _navigationService;
    private readonly IEnumerable<IActivationHandler> _activationHandlers;
    private IShellWindow _shellWindow;

    private readonly ISettingService _settingService;

    public ApplicationHostService(
        IServiceProvider serviceProvider,
        IEnumerable<IActivationHandler> activationHandlers,
        INavigationService navigationService,
        ISettingService settingService)
    {
        _serviceProvider = serviceProvider;
        _activationHandlers = activationHandlers;
        _navigationService = navigationService;
        _settingService = settingService;
    }

    public async Task StartAsync(CancellationToken cancellationToken)
    {
        await HandleActivationAsync();
    }

    public Task StopAsync(CancellationToken cancellationToken)
    {
        return Task.CompletedTask;
    }

    private async Task HandleActivationAsync()
    {
        var activationHandler = _activationHandlers.FirstOrDefault(h => h.CanHandle());

        if (activationHandler != null)
        {
            await activationHandler.HandleAsync();
        }

        if (_shellWindow != null)
        {
            return;
        }

        _shellWindow = _serviceProvider.GetService(typeof(IShellWindow)) as IShellWindow;

        if (Application.Current?.ApplicationLifetime is IClassicDesktopStyleApplicationLifetime desktop)
        {
            desktop.MainWindow = (Window)_shellWindow;
        }

        _navigationService.Initialize(_shellWindow.GetEnabledPageHost(), _shellWindow.GetDisabledPageHost());
        _shellWindow.ShowWindow();
        _navigationService.NavigateTo(GetViewModelName(_settingService.StartUpPage));
    }

    private string GetViewModelName(Pages page)
    {
        return
            page switch
            {
                Pages.Page1 or Pages.PluginPage => typeof(PluginViewModel).FullName,
                Pages.Page2 or Pages.PartsPage => typeof(PartsViewModel).FullName,
                Pages.Page3 or Pages.ArticulationsPage => typeof(ArticulationsViewModel).FullName,
                Pages.Page4 or Pages.ExportPage => typeof(ExportViewModel).FullName,
                Pages.Page5 or Pages.ConvertMidiPage => typeof(ConvertMidiViewModel).FullName,
                _ => typeof(PluginViewModel).FullName,
            };
    }
}
