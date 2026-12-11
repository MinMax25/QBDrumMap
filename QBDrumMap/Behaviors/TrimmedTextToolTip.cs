using Avalonia;
using Avalonia.Controls;
using Avalonia.Input;

namespace QBDrumMap.Behaviors;

// TextTrimming で省略（HasCollapsed）が発生している TextBlock だけに全文の ToolTip を表示する添付プロパティ
public static class TrimmedTextToolTip
{
    public static readonly AttachedProperty<bool> IsEnabledProperty =
        AvaloniaProperty.RegisterAttached<TextBlock, bool>(
            "IsEnabled",
            typeof(TrimmedTextToolTip),
            defaultValue: false);

    static TrimmedTextToolTip()
    {
        IsEnabledProperty.Changed.AddClassHandler<TextBlock>(OnIsEnabledChanged);
    }

    public static bool GetIsEnabled(TextBlock element)
    {
        return element.GetValue(IsEnabledProperty);
    }

    public static void SetIsEnabled(TextBlock element, bool value)
    {
        element.SetValue(IsEnabledProperty, value);
    }

    private static void OnIsEnabledChanged(TextBlock textBlock, AvaloniaPropertyChangedEventArgs e)
    {
        if (e.NewValue is true)
        {
            textBlock.PointerEntered += OnPointerEntered;
            textBlock.DetachedFromVisualTree += OnDetachedFromVisualTree;
        }
        else
        {
            textBlock.PointerEntered -= OnPointerEntered;
            textBlock.DetachedFromVisualTree -= OnDetachedFromVisualTree;
            ToolTip.SetTip(textBlock, null);
        }
    }

    private static void OnPointerEntered(object sender, PointerEventArgs e)
    {
        if (sender is not TextBlock textBlock)
        {
            return;
        }

        UpdateToolTip(textBlock);
    }

    private static void OnDetachedFromVisualTree(object sender, VisualTreeAttachmentEventArgs e)
    {
        if (sender is not TextBlock textBlock)
        {
            return;
        }

        ToolTip.SetTip(textBlock, null);
    }

    internal static void UpdateToolTip(TextBlock textBlock)
    {
        if (IsTextTrimmed(textBlock))
        {
            ToolTip.SetTip(textBlock, textBlock.Text);
        }
        else
        {
            ToolTip.SetTip(textBlock, null);
        }
    }

    internal static bool IsTextTrimmed(TextBlock textBlock)
    {
        if (string.IsNullOrEmpty(textBlock.Text))
        {
            return false;
        }

        var textLayout = textBlock.TextLayout;
        if (textLayout is null)
        {
            return false;
        }

        foreach (var line in textLayout.TextLines)
        {
            if (line.HasCollapsed)
            {
                return true;
            }
        }

        return false;
    }
}
