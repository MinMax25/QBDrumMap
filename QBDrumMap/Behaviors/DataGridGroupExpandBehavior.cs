using Avalonia;
using Avalonia.Collections;
using Avalonia.Controls;
using Avalonia.Xaml.Interactivity;

namespace QBDrumMap.Behaviors;

public class DataGridGroupExpandBehavior : Behavior<DataGrid>
{
    #region Properties

    #region StyledProperty

    public static readonly StyledProperty<GroupExpandRequest> RequestProperty =
        AvaloniaProperty.Register<DataGridGroupExpandBehavior, GroupExpandRequest>(nameof(Request));

    #endregion

    public GroupExpandRequest Request
    {
        get => GetValue(RequestProperty);
        set => SetValue(RequestProperty, value);
    }

    #endregion

    #region Methods

    #region Property Change Handler

    protected override void OnPropertyChanged(AvaloniaPropertyChangedEventArgs change)
    {
        base.OnPropertyChanged(change);

        if (change.Property == RequestProperty && change.GetNewValue<GroupExpandRequest>() is GroupExpandRequest request)
        {
            UpdateExpanders(request.IsExpanded);
        }
    }

    #endregion

    #region General

    private void UpdateExpanders(bool isExpanded)
    {
        var groups = AssociatedObject?.CollectionView?.Groups;
        if (groups == null)
        {
            return;
        }

        foreach (var group in groups.OfType<DataGridCollectionViewGroup>())
        {
            if (isExpanded)
            {
                AssociatedObject.ExpandRowGroup(group, true);
            }
            else
            {
                AssociatedObject.CollapseRowGroup(group, true);
            }
        }
    }

    #endregion

    #endregion
}
