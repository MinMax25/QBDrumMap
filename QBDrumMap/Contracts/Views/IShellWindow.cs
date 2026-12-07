using Avalonia.Controls;

namespace QBDrumMap.Contracts.Views;

public interface IShellWindow
{
    Panel GetEnabledPageHost();

    ContentControl GetDisabledPageHost();

    void ShowWindow();

    void ActivateWindow();

    void CloseWindow();
}
