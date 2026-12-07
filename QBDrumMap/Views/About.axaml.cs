using System.Diagnostics;
using Avalonia.Controls;
using Avalonia.Interactivity;

namespace QBDrumMap.Views;

public partial class About
    : Window
{
    public About()
    {
        InitializeComponent();
    }

    private void OnLinkClicked(object sender, RoutedEventArgs e)
    {
        if (sender is Control { Tag: string url })
        {
            Process.Start(new ProcessStartInfo(url) { UseShellExecute = true });
            e.Handled = true;
        }
    }
}
