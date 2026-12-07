using Avalonia.Controls;
using QBDrumMap.ViewModels;

namespace QBDrumMap.Views;

public partial class PluginPage : UserControl
{
    public PluginPage()
    {
        InitializeComponent();
    }

    public PluginPage(PluginViewModel viewModel) : this()
    {
        DataContext = viewModel;
    }
}
