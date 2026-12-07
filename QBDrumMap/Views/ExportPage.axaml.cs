using Avalonia.Controls;
using QBDrumMap.ViewModels;

namespace QBDrumMap.Views;

public partial class ExportPage : UserControl
{
    public ExportPage()
    {
        InitializeComponent();
    }

    public ExportPage(ExportViewModel viewModel)
        : this()
    {
        DataContext = viewModel;
    }
}
