using System.Windows.Input;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Input;
using Avalonia.Interactivity;

namespace QBDrumMap.Views.Controls;

public partial class ButtonSound : UserControl
{
    private bool _isPressed;

    public static readonly StyledProperty<object> CommandParameterProperty =
        AvaloniaProperty.Register<ButtonSound, object>(nameof(CommandParameter));

    public object CommandParameter
    {
        get => GetValue(CommandParameterProperty);
        set => SetValue(CommandParameterProperty, value);
    }

    public static readonly StyledProperty<ICommand> NoteOnCommandProperty =
        AvaloniaProperty.Register<ButtonSound, ICommand>(nameof(NoteOnCommand));

    public ICommand NoteOnCommand
    {
        get => GetValue(NoteOnCommandProperty);
        set => SetValue(NoteOnCommandProperty, value);
    }

    public static readonly StyledProperty<ICommand> NoteOffCommandProperty =
        AvaloniaProperty.Register<ButtonSound, ICommand>(nameof(NoteOffCommand));

    public ICommand NoteOffCommand
    {
        get => GetValue(NoteOffCommandProperty);
        set => SetValue(NoteOffCommandProperty, value);
    }

    public ButtonSound()
    {
        InitializeComponent();

        PlayButton.AddHandler(PointerPressedEvent, OnPointerPressed, RoutingStrategies.Tunnel);
        PlayButton.AddHandler(PointerReleasedEvent, OnPointerReleased, RoutingStrategies.Tunnel);
        PlayButton.AddHandler(PointerCaptureLostEvent, OnPointerCaptureLost, RoutingStrategies.Direct);
    }

    private void OnPointerPressed(object sender, PointerPressedEventArgs e)
    {
        if (_isPressed || !e.GetCurrentPoint(PlayButton).Properties.IsLeftButtonPressed)
        {
            return;
        }

        _isPressed = true;
        e.Pointer.Capture(PlayButton);

        if (NoteOnCommand?.CanExecute(CommandParameter) == true)
        {
            NoteOnCommand.Execute(CommandParameter);
        }
    }

    private void OnPointerReleased(object sender, PointerReleasedEventArgs e)
    {
        ReleaseNote(e.Pointer);
    }

    private void OnPointerCaptureLost(object sender, PointerCaptureLostEventArgs e)
    {
        ReleaseNote(null);
    }

    private void ReleaseNote(IPointer pointer)
    {
        if (!_isPressed)
        {
            return;
        }

        _isPressed = false;
        pointer?.Capture(null);

        if (NoteOffCommand?.CanExecute(CommandParameter) == true)
        {
            NoteOffCommand.Execute(CommandParameter);
        }
    }
}
