using Avalonia.Controls;
using QBDrumMap.ViewModels.Controls;

namespace QBDrumMap.Views.Controls;

public partial class PartPanel : UserControl
{
    private PartPanelViewModel _colorEditViewModel;

    public PartPanel()
    {
        InitializeComponent();
    }

    private void OnColorFlyoutOpened(object sender, EventArgs e)
    {
        _colorEditViewModel = DataContext as PartPanelViewModel;
        _colorEditViewModel?.BeginColorEdit();
    }

    private void OnColorFlyoutClosed(object sender, EventArgs e)
    {
        var viewModel = _colorEditViewModel;
        _colorEditViewModel = null;
        viewModel?.EndColorEdit();
    }
}
