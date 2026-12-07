using Avalonia.Controls;
using QBDrumMap.ViewModels;

namespace QBDrumMap.Views;

public partial class SettingPage
    : UserControl
{
    public SettingPage()
    {
        InitializeComponent();
    }

    public SettingPage(SettingViewModel viewModel)
        : this()
    {
        DataContext = viewModel;
    }
}
