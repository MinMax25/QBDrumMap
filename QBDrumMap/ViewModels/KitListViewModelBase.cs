using System.Collections.ObjectModel;
using System.Collections.Specialized;
using System.ComponentModel;
using Avalonia.Collections;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using QBDrumMap.Behaviors;
using QBDrumMap.Class.MapModels;

namespace QBDrumMap.ViewModels;

public abstract partial class KitListViewModelBase : ViewModelBase
{
    private readonly ObservableCollection<KitListItem> _kits = new();
    private bool _isBulkUpdating;

    [ObservableProperty]
    private DataGridCollectionView _kitListView;

    [ObservableProperty]
    private int _checkedKitsCount;

    [ObservableProperty]
    private GroupExpandRequest _groupExpandRequest;

    private bool CanSelectRange => GetLogicalOrderedKits().Count(x => x.IsChecked) >= 2;

    [RelayCommand]
    private void SelectAll()
    {
        var targets = GetLogicalOrderedKits();
        if (targets.Count == 0)
        {
            return;
        }

        ExecuteBulkCheckUpdate(() =>
        {
            foreach (var item in targets)
            {
                item.IsChecked = true;
            }
        });
    }

    [RelayCommand]
    private void ClearAll()
    {
        if (_kits.Count == 0)
        {
            return;
        }

        ExecuteBulkCheckUpdate(() =>
        {
            foreach (var item in _kits)
            {
                item.IsChecked = false;
            }
        });
    }

    [RelayCommand(CanExecute = nameof(CanSelectRange))]
    private void SelectRange()
    {
        var ordered = GetLogicalOrderedKits();
        int firstIndex = -1;
        int lastIndex = -1;

        for (int i = 0; i < ordered.Count; i++)
        {
            if (ordered[i].IsChecked)
            {
                if (firstIndex < 0)
                {
                    firstIndex = i;
                }
                lastIndex = i;
            }
        }

        if (firstIndex < 0 || lastIndex <= firstIndex)
        {
            return;
        }

        ExecuteBulkCheckUpdate(() =>
        {
            for (int i = firstIndex; i <= lastIndex; i++)
            {
                ordered[i].IsChecked = true;
            }
        });
    }

    [RelayCommand]
    private void ExpandAll()
    {
        GroupExpandRequest = new GroupExpandRequest(true);
    }

    [RelayCommand]
    private void ShrinkAll()
    {
        GroupExpandRequest = new GroupExpandRequest(false);
    }

    protected void RebuildKits(MapData mapData)
    {
        UnsubscribeAllKits();
        _kits.Clear();

        foreach (var plugin in mapData.Plugins.OrderBy(x => x.DisplayOrder))
        {
            foreach (var kit in plugin.Kits.OrderBy(x => x.DisplayOrder))
            {
                var item = new KitListItem
                {
                    PluginID = plugin.ID,
                    PluginName = plugin.Name,
                    PluginDisplayOrder = plugin.DisplayOrder,
                    KitID = kit.ID,
                    KitName = kit.Name,
                    KitDisplayOrder = kit.DisplayOrder,
                };
                item.PropertyChanged += OnKitItemPropertyChanged;
                _kits.Add(item);
            }
        }

        var view = new DataGridCollectionView(_kits);
        view.GroupDescriptions.Add(new DataGridPathGroupDescription(nameof(KitListItem.PluginName)));
        KitListView = view;

        UpdateCheckedKitsCount();
    }

    protected IReadOnlyList<KitListItem> GetCheckedKits()
    {
        return _kits
            .Where(x => x.IsChecked)
            .OrderBy(x => x.PluginDisplayOrder)
            .ThenBy(x => x.KitDisplayOrder)
            .ToList();
    }

    protected IReadOnlyList<KitListItem> GetLogicalOrderedKits()
    {
        if (KitListView == null)
        {
            return [];
        }

        if (KitListView.Groups is { Count: > 0 } groups)
        {
            var result = new List<KitListItem>();
            CollectGroupItems(groups, result);
            return result;
        }

        return KitListView.OfType<KitListItem>().ToList();
    }

    protected virtual void OnCheckedKitsChanged()
    {
    }

    partial void OnKitListViewChanged(DataGridCollectionView oldValue, DataGridCollectionView newValue)
    {
        if (oldValue != null)
        {
            ((INotifyCollectionChanged)oldValue).CollectionChanged -= OnKitListViewCollectionChanged;
        }

        if (newValue != null)
        {
            ((INotifyCollectionChanged)newValue).CollectionChanged += OnKitListViewCollectionChanged;
        }
    }

    private void OnKitListViewCollectionChanged(object sender, NotifyCollectionChangedEventArgs e)
    {
        SelectRangeCommand.NotifyCanExecuteChanged();
    }

    private void ExecuteBulkCheckUpdate(Action updateAction)
    {
        _isBulkUpdating = true;
        try
        {
            updateAction();
        }
        finally
        {
            _isBulkUpdating = false;
        }

        UpdateCheckedKitsCount();
    }

    private void OnKitItemPropertyChanged(object sender, PropertyChangedEventArgs e)
    {
        if (_isBulkUpdating)
        {
            return;
        }

        if (e.PropertyName == nameof(KitListItem.IsChecked))
        {
            UpdateCheckedKitsCount();
        }
    }

    private void UpdateCheckedKitsCount()
    {
        CheckedKitsCount = _kits.Count(x => x.IsChecked);
        SelectRangeCommand.NotifyCanExecuteChanged();
        OnCheckedKitsChanged();
    }

    private static void CollectGroupItems(System.Collections.IEnumerable groups, List<KitListItem> destination)
    {
        foreach (var entry in groups)
        {
            if (entry is DataGridCollectionViewGroup group)
            {
                CollectGroupItems(group.Items, destination);
            }
            else if (entry is KitListItem item)
            {
                destination.Add(item);
            }
        }
    }

    private void UnsubscribeAllKits()
    {
        foreach (var item in _kits)
        {
            item.PropertyChanged -= OnKitItemPropertyChanged;
        }
    }

    protected override void Dispose(bool disposing)
    {
        if (disposing)
        {
            if (KitListView != null)
            {
                ((INotifyCollectionChanged)KitListView).CollectionChanged -= OnKitListViewCollectionChanged;
            }
            UnsubscribeAllKits();
        }

        base.Dispose(disposing);
    }
}
