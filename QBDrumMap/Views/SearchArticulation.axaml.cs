using Avalonia.Controls;
using Avalonia.Input;
using Avalonia.Interactivity;
using QBDrumMap.ViewModels;

namespace QBDrumMap.Views;

public partial class SearchArticulation : Window
{
    private SearchArticulationViewModel _viewModel;

    public SearchArticulation()
    {
        InitializeComponent();
        AddHandler(KeyDownEvent, OnEscapeKeyDown, RoutingStrategies.Tunnel);
    }

    protected override void OnDataContextChanged(EventArgs e)
    {
        base.OnDataContextChanged(e);

        DetachViewModel();
        _viewModel = DataContext as SearchArticulationViewModel;
        if (_viewModel != null)
        {
            _viewModel.CloseRequested += OnCloseRequested;
        }
    }

    protected override void OnClosed(EventArgs e)
    {
        DetachViewModel();
        base.OnClosed(e);
    }

    private void DetachViewModel()
    {
        if (_viewModel != null)
        {
            _viewModel.CloseRequested -= OnCloseRequested;
            _viewModel = null;
        }
    }

    private void OnCloseRequested(object sender, EventArgs e)
    {
        Close();
    }

    private void OnEscapeKeyDown(object sender, KeyEventArgs e)
    {
        if (e.Key == Key.Escape)
        {
            e.Handled = true;
            Close();
        }
    }
}
