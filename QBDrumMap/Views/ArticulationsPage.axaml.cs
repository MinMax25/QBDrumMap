using Avalonia.Controls;
using QBDrumMap.ViewModels;

namespace QBDrumMap.Views;

public partial class ArticulationsPage : UserControl
{
    public ArticulationsPage()
    {
        InitializeComponent();
    }

    public ArticulationsPage(ArticulationsViewModel viewModel) : this()
    {
        DataContext = viewModel;
    }
}
