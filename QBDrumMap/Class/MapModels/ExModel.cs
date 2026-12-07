using System.Collections.ObjectModel;
using System.Linq.Expressions;

namespace QBDrumMap.Class.MapModels;

public static class ExModel
{
    public const int NAME_MAX_LENGTH = 64;

    public static void AddItem<T>(this ObservableCollection<T> source, T value, Expression<Func<T, dynamic>> f, Action refreshView = null)
        where T : IHasDisplayOrder
    {
        f.SetValue(value, int.MaxValue);

        source.Add(value);

        int count = 1;
        foreach (var item in source.OrderBy(f.Compile()).ToArray())
        {
            f.SetValue(item, count++);
        }

        if (refreshView == null)
        {
            source.SortRefresh(f);
        }
        else
        {
            refreshView();
        }
    }

    public static void MoveTop<T>(this ObservableCollection<T> source, ObservableCollection<T> target, Expression<Func<T, dynamic>> f, Action refreshView = null)
        where T : IHasDisplayOrder
    {
        Reorder(source, target, f, (items, selected) =>
            items.Where(selected.Contains).Concat(items.Where(x => !selected.Contains(x))).ToList(), refreshView);
    }

    public static void MoveUp<T>(this ObservableCollection<T> source, ObservableCollection<T> target, Expression<Func<T, dynamic>> f, Action refreshView = null)
        where T : IHasDisplayOrder
    {
        Reorder(source, target, f, (items, selected) =>
        {
            var others = items.Where(x => !selected.Contains(x)).ToList();
            int index = Math.Max(0, items.TakeWhile(x => !selected.Contains(x)).Count() - 1);
            others.InsertRange(index, items.Where(selected.Contains));
            return others;
        }, refreshView);
    }

    public static void MoveDown<T>(this ObservableCollection<T> source, ObservableCollection<T> target, Expression<Func<T, dynamic>> f, Action refreshView = null)
        where T : IHasDisplayOrder
    {
        Reorder(source, target, f, (items, selected) =>
        {
            var others = items.Where(x => !selected.Contains(x)).ToList();
            int lastSelected = items.FindLastIndex(selected.Contains);
            int index = Math.Min(others.Count, items.Take(lastSelected).Count(x => !selected.Contains(x)) + 1);
            others.InsertRange(index, items.Where(selected.Contains));
            return others;
        }, refreshView);
    }

    public static void MoveBottom<T>(this ObservableCollection<T> source, ObservableCollection<T> target, Expression<Func<T, dynamic>> f, Action refreshView = null)
        where T : IHasDisplayOrder
    {
        Reorder(source, target, f, (items, selected) =>
            items.Where(x => !selected.Contains(x)).Concat(items.Where(selected.Contains)).ToList(), refreshView);
    }

    private static void Reorder<T>(
        ObservableCollection<T> source,
        ObservableCollection<T> target,
        Expression<Func<T, dynamic>> f,
        Func<List<T>, HashSet<T>, List<T>> arrange,
        Action refreshView)
        where T : IHasDisplayOrder
    {
        if (source == null || target == null)
        {
            return;
        }

        var selected = target.Where(source.Contains).ToHashSet();
        if (selected.Count == 0)
        {
            return;
        }

        var key = f.Compile();
        var current = source
            .Select((item, index) => new { item, index })
            .OrderBy(x => key(x.item))
            .ThenBy(x => x.index)
            .Select(x => x.item)
            .ToList();

        var arranged = arrange(current.ToList(), selected);

        if (arranged.SequenceEqual(current))
        {
            return;
        }

        int order = 1;
        foreach (var item in arranged)
        {
            if (f.GetValue(item) != order)
            {
                f.SetValue(item, order);
            }

            order++;
        }

        if (refreshView == null)
        {
            source.SortRefresh(f);
        }
        else
        {
            refreshView();
        }
    }

    public static void SortRefresh<T>(this ObservableCollection<T> source, Expression<Func<T, dynamic>> f)
        where T : IHasDisplayOrder
    {
        if (source == null || source.Count <= 1)
        {
            return;
        }

        var key = (f ?? (x => x.DisplayOrder)).Compile();
        var sorted = source
            .Select((item, index) => new { item, index })
            .OrderBy(x => key(x.item))
            .ThenBy(x => x.index)
            .Select(x => x.item)
            .ToList();

        for (int targetIndex = 0; targetIndex < sorted.Count; targetIndex++)
        {
            var item = sorted[targetIndex];
            int currentIndex = source.IndexOf(item);
            if (currentIndex != targetIndex && currentIndex >= 0)
            {
                source.Move(currentIndex, targetIndex);
            }
        }
    }

    private static string GetPropertyName<T>(this Expression<Func<T, dynamic>> f)
    {
        var unary = f.Body as UnaryExpression;
        if (unary?.Operand is not MemberExpression member)
        {
            if (f.Body is not MemberExpression memberBody)
            {
                throw new ArgumentException("Expression must be a member expression");
            }

            member = memberBody;
        }

        return member.Member.Name;
    }

    private static void SetValue<T>(this Expression<Func<T, dynamic>> f, T target, dynamic value)
    {
        string pn = f.GetPropertyName();
        typeof(T).GetProperty(pn)?.SetValue(target, value, null);
    }

    private static dynamic GetValue<T>(this Expression<Func<T, dynamic>> f, T target)
    {
        string pn = f.GetPropertyName();
        return typeof(T).GetProperty(pn)?.GetValue(target);
    }
}
