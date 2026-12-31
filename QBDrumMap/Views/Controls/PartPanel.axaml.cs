using System.ComponentModel;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Controls.Primitives;
using Avalonia.Input;
using QBDrumMap.ViewModels.Controls;

namespace QBDrumMap.Views.Controls;

public partial class PartPanel : UserControl
{
    // 一覧に最低限残す幅
    private const double ListMinWidth = 220;

    private PartPanelViewModel _colorEditViewModel;
    private ComparisonPaneViewModel _comparison;

    public PartPanel()
    {
        InitializeComponent();
        ArticulationArea.SizeChanged += (_, _) => ApplyComparisonLayout();
        ComparisonSplitter.AddHandler(Thumb.DragCompletedEvent, OnSplitterDragCompleted);
    }

    protected override void OnDataContextChanged(EventArgs e)
    {
        base.OnDataContextChanged(e);
        AttachComparison();
    }

    protected override void OnAttachedToVisualTree(VisualTreeAttachmentEventArgs e)
    {
        base.OnAttachedToVisualTree(e);
        AttachComparison();
    }

    protected override void OnDetachedFromVisualTree(VisualTreeAttachmentEventArgs e)
    {
        // ペインはPartより長く生きるため、購読を残さない
        if (_comparison != null)
        {
            _comparison.PropertyChanged -= OnComparisonPropertyChanged;
            _comparison = null;
        }

        base.OnDetachedFromVisualTree(e);
    }

    private void AttachComparison()
    {
        var next = (DataContext as PartPanelViewModel)?.Comparison;
        if (_comparison != next)
        {
            if (_comparison != null) _comparison.PropertyChanged -= OnComparisonPropertyChanged;
            _comparison = next;
            if (_comparison != null) _comparison.PropertyChanged += OnComparisonPropertyChanged;
        }

        ApplyComparisonLayout();
    }

    private void OnComparisonPropertyChanged(object sender, PropertyChangedEventArgs e)
    {
        if (e.PropertyName == nameof(ComparisonPaneViewModel.IsOpen))
        {
            ApplyComparisonLayout();
        }
    }

    // 保存した幅が収まらない場合は狭く表示するだけで、保存値は変えない
    private void ApplyComparisonLayout()
    {
        bool isOpen = _comparison?.IsOpen == true;
        ComparisonSplitter.IsVisible = isOpen;
        ComparisonView.IsVisible = isOpen;

        var column = ArticulationArea.ColumnDefinitions[2];
        if (!isOpen)
        {
            column.Width = GridLength.Auto;
            return;
        }

        double width = _comparison.PaneWidth;
        double available = ArticulationArea.Bounds.Width - ListMinWidth - ComparisonSplitter.Width;
        if (ArticulationArea.Bounds.Width > 0)
        {
            width = Math.Min(width, Math.Max(0, available));
        }

        column.Width = new GridLength(width);
    }

    private void OnSplitterDragCompleted(object sender, VectorEventArgs e)
    {
        var column = ArticulationArea.ColumnDefinitions[2];
        if (_comparison != null && column.Width.IsAbsolute)
        {
            _comparison.PaneWidth = column.Width.Value;
        }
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
