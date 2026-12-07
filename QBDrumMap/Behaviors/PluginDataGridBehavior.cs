using Avalonia;
using Avalonia.Controls;
using libQBAvalonia.Behaviors;

namespace QBDrumMap.Behaviors;

public class PluginDataGridBehavior : DataGridExtendBehavior
{
    protected override void OnPropertyChanged(AvaloniaPropertyChangedEventArgs change)
    {
        base.OnPropertyChanged(change);

        if (change.Property == SelectedRowProperty && change.NewValue != null &&
            AssociatedObject != null && AssociatedObject.SelectedItem != change.NewValue)
        {
            AssociatedObject.SetCurrentValue(DataGrid.SelectedItemProperty, change.NewValue);
        }
    }
}
