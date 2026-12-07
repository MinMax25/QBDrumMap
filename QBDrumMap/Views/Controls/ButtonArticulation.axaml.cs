using System.Windows.Input;
using Avalonia;
using Avalonia.Controls;

namespace QBDrumMap.Views.Controls;

public partial class ButtonArticulation : UserControl
{
    public static readonly StyledProperty<string> LabelTextProperty =
        AvaloniaProperty.Register<ButtonArticulation, string>(nameof(LabelText), string.Empty);

    public static readonly StyledProperty<ICommand> ButtonCommandProperty =
        AvaloniaProperty.Register<ButtonArticulation, ICommand>(nameof(ButtonCommand));

    public static readonly StyledProperty<ICommand> ClearCommandProperty =
        AvaloniaProperty.Register<ButtonArticulation, ICommand>(nameof(ClearCommand));

    public static readonly StyledProperty<object> CommandParameterProperty =
        AvaloniaProperty.Register<ButtonArticulation, object>(nameof(CommandParameter));

    public string LabelText
    {
        get => GetValue(LabelTextProperty);
        set => SetValue(LabelTextProperty, value);
    }

    public ICommand ButtonCommand
    {
        get => GetValue(ButtonCommandProperty);
        set => SetValue(ButtonCommandProperty, value);
    }

    public ICommand ClearCommand
    {
        get => GetValue(ClearCommandProperty);
        set => SetValue(ClearCommandProperty, value);
    }

    public object CommandParameter
    {
        get => GetValue(CommandParameterProperty);
        set => SetValue(CommandParameterProperty, value);
    }

    public ButtonArticulation()
    {
        InitializeComponent();
    }
}
