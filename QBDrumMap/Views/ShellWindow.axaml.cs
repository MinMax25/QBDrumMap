using Avalonia;
using Avalonia.Controls;
using Avalonia.VisualTree;
using QBDrumMap.Contracts.Views;
using QBDrumMap.ViewModels;

namespace QBDrumMap.Views;

public partial class ShellWindow
    : Window
    , IShellWindow
{
    // 最小化から復元するときに最大化を維持するため、最小化前の状態を覚えておく
    private WindowState _restoreState = WindowState.Normal;
    private ShellViewModel _attachedViewModel;

    public ShellWindow()
    {
        InitializeComponent();
    }

    public ShellWindow(ShellViewModel viewModel)
        : this()
    {
        DataContext = viewModel;
    }

    protected override void OnDataContextChanged(EventArgs e)
    {
        base.OnDataContextChanged(e);

        if (_attachedViewModel != null)
        {
            if (_attachedViewModel.CommitActiveEditsHandler == CommitActiveEdits)
            {
                _attachedViewModel.CommitActiveEditsHandler = null;
            }
            _attachedViewModel = null;
        }

        if (DataContext is ShellViewModel viewModel)
        {
            _attachedViewModel = viewModel;
            _attachedViewModel.CommitActiveEditsHandler = CommitActiveEdits;
        }
    }

    public bool CommitActiveEdits()
    {
        var focusManager = TopLevel.GetTopLevel(this)?.FocusManager;
        if (focusManager?.GetFocusedElement() is Visual focused)
        {
            var dataGrid = focused.FindAncestorOfType<DataGrid>(includeSelf: true);
            if (dataGrid != null)
            {
                if (!dataGrid.CommitEdit(DataGridEditingUnit.Cell, exitEditingMode: true))
                {
                    return false;
                }

                if (!dataGrid.CommitEdit(DataGridEditingUnit.Row, exitEditingMode: true))
                {
                    return false;
                }
            }
        }

        focusManager?.Focus(null);
        return true;
    }

    protected override void OnPropertyChanged(AvaloniaPropertyChangedEventArgs change)
    {
        base.OnPropertyChanged(change);

        if (change.Property == WindowStateProperty && change.NewValue is WindowState state && state != WindowState.Minimized)
        {
            _restoreState = state;
        }
    }

    public Panel GetEnabledPageHost() => EnabledPageHost;

    public ContentControl GetDisabledPageHost() => DisabledPageHost;

    public void ShowWindow() => Show();

    public void ActivateWindow()
    {
        if (!IsVisible)
        {
            Show();
        }

        if (WindowState == WindowState.Minimized)
        {
            WindowState = _restoreState;
        }

        Activate();
    }

    public void CloseWindow() => Close();
}
