using Avalonia.Controls;
using QBDrumMap.ViewModels;

namespace QBDrumMap.Views;

public partial class PartsPage : UserControl
{
    public PartsPage()
    {
        InitializeComponent();
    }

    public PartsPage(PartsViewModel viewModel) : this()
    {
        DataContext = viewModel;
    }
}
