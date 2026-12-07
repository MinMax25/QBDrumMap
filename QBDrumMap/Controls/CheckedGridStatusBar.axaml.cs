using System.Collections;
using System.Collections.Specialized;
using System.ComponentModel;
using System.Globalization;
using Avalonia;
using Avalonia.Collections;
using Avalonia.Controls;
using Avalonia.VisualTree;

namespace QBDrumMap.Controls;

public sealed partial class CheckedGridStatusBar : UserControl
{
    private IDataGridCollectionView _countView;
    private INotifyCollectionChanged _observedSource;
    private DataGrid _observedGrid;

    public static readonly StyledProperty<DataGrid> GridProperty =
        AvaloniaProperty.Register<CheckedGridStatusBar, DataGrid>(nameof(Grid));

    public static readonly StyledProperty<int> CheckedCountProperty =
        AvaloniaProperty.Register<CheckedGridStatusBar, int>(nameof(CheckedCount));

    public static readonly StyledProperty<string> RowsLabelProperty =
        AvaloniaProperty.Register<CheckedGridStatusBar, string>(nameof(RowsLabel), "Rows");

    public static readonly StyledProperty<string> CheckedLabelProperty =
        AvaloniaProperty.Register<CheckedGridStatusBar, string>(nameof(CheckedLabel), "Checked");

    public DataGrid Grid
    {
        get => GetValue(GridProperty);
        set => SetValue(GridProperty, value);
    }

    public int CheckedCount
    {
        get => GetValue(CheckedCountProperty);
        set => SetValue(CheckedCountProperty, value);
    }

    public string RowsLabel
    {
        get => GetValue(RowsLabelProperty);
        set => SetValue(RowsLabelProperty, value);
    }

    public string CheckedLabel
    {
        get => GetValue(CheckedLabelProperty);
        set => SetValue(CheckedLabelProperty, value);
    }

    public CheckedGridStatusBar()
    {
        InitializeComponent();
        UpdateText();
    }

    protected override void OnAttachedToVisualTree(VisualTreeAttachmentEventArgs e)
    {
        base.OnAttachedToVisualTree(e);
        AttachGrid(Grid);
        UpdateText();
    }

    protected override void OnDetachedFromVisualTree(VisualTreeAttachmentEventArgs e)
    {
        DetachGrid();
        base.OnDetachedFromVisualTree(e);
    }

    protected override void OnPropertyChanged(AvaloniaPropertyChangedEventArgs change)
    {
        base.OnPropertyChanged(change);
        if (change.Property == GridProperty)
        {
            if (this.IsAttachedToVisualTree())
            {
                AttachGrid(change.GetNewValue<DataGrid>());
            }
            UpdateText();
        }
        else if (change.Property == CheckedCountProperty
            || change.Property == RowsLabelProperty
            || change.Property == CheckedLabelProperty)
        {
            UpdateText();
        }
    }

    private void AttachGrid(DataGrid grid)
    {
        if (ReferenceEquals(_observedGrid, grid))
        {
            return;
        }

        DetachGrid();
        _observedGrid = grid;
        if (_observedGrid != null)
        {
            _observedGrid.PropertyChanged += OnGridPropertyChanged;
            ObserveCountView(_observedGrid.CollectionView);
        }
        else
        {
            ObserveCountView(null);
        }
    }

    private void DetachGrid()
    {
        if (_observedGrid != null)
        {
            _observedGrid.PropertyChanged -= OnGridPropertyChanged;
            _observedGrid = null;
        }

        ObserveCountView(null);
    }

    private void OnGridPropertyChanged(object sender, AvaloniaPropertyChangedEventArgs e)
    {
        if (e.Property == DataGrid.CollectionViewProperty && sender is DataGrid grid)
        {
            ObserveCountView(grid.CollectionView);
            UpdateText();
        }
    }

    private void ObserveCountView(IDataGridCollectionView view)
    {
        if (!ReferenceEquals(_countView, view))
        {
            if (_countView is INotifyCollectionChanged oldView)
            {
                oldView.CollectionChanged -= OnCountCollectionChanged;
            }

            if (_countView is INotifyPropertyChanged oldProperties)
            {
                oldProperties.PropertyChanged -= OnCountViewPropertyChanged;
            }

            if (_observedSource != null)
            {
                _observedSource.CollectionChanged -= OnCountCollectionChanged;
            }

            _countView = view;
            _observedSource = view?.SourceCollection as INotifyCollectionChanged;
            if (ReferenceEquals(view, _observedSource))
            {
                _observedSource = null;
            }

            if (view is INotifyCollectionChanged newView)
            {
                newView.CollectionChanged += OnCountCollectionChanged;
            }

            if (view is INotifyPropertyChanged newProperties)
            {
                newProperties.PropertyChanged += OnCountViewPropertyChanged;
            }

            if (_observedSource != null)
            {
                _observedSource.CollectionChanged += OnCountCollectionChanged;
            }
        }
    }

    private void OnCountCollectionChanged(object sender, NotifyCollectionChangedEventArgs e) => UpdateText();

    private void OnCountViewPropertyChanged(object sender, PropertyChangedEventArgs e)
    {
        if (e.PropertyName is null or "" or nameof(IDataGridCollectionView.Filter) or nameof(DataGridCollectionView.Count))
        {
            UpdateText();
        }
    }

    private void UpdateText()
    {
        var culture = CultureInfo.CurrentCulture;
        int total = 0;
        int visible = 0;
        bool isFiltered = false;

        if (_countView != null)
        {
            visible = _countView is DataGridCollectionView dataView
                ? dataView.TotalItemCount
                : CountItems(_countView);
            total = _countView.SourceCollection is { } source ? CountItems(source) : visible;
            isFiltered = _countView.CanFilter && _countView.Filter != null;
        }

        RowsText.Text = isFiltered && total > 0
            ? string.Format(culture, "{0}: {1} / {2}", RowsLabel, visible, total)
            : string.Format(culture, "{0}: {1}", RowsLabel, visible);
        CheckedText.Text = string.Format(culture, "{0}: {1}", CheckedLabel, CheckedCount);
    }

    private static int CountItems(IEnumerable items) =>
        items is ICollection collection ? collection.Count : items.Cast<object>().Count();
}
