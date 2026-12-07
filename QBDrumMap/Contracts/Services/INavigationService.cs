using Avalonia.Controls;

namespace QBDrumMap.Contracts.Services;

public interface INavigationService
{
    event EventHandler<string> Navigated;

    void Initialize(Panel enabledHost, ContentControl disabledHost);

    bool NavigateTo(string pageKey, object parameter = null);

    void UnsubscribeNavigation();
}
