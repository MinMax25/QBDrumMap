using System.Windows.Input;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Input;
using Avalonia.Interactivity;
using QBDrumMap.ViewModels.Controls;

namespace QBDrumMap.Views.Controls;

// 押した位置の横座標でVelocityを指定する試聴ボタン。Ctrlを押しながらなら基準の音を鳴らす
public partial class VelocityButton : UserControl
{
    // 両端の値を指定しやすいように、端の内側で1と127にする
    private const double EdgeInset = 4;

    private bool _isPressed;

    public static readonly StyledProperty<object> CommandParameterProperty =
        AvaloniaProperty.Register<VelocityButton, object>(nameof(CommandParameter));

    public object CommandParameter
    {
        get => GetValue(CommandParameterProperty);
        set => SetValue(CommandParameterProperty, value);
    }

    public static readonly StyledProperty<ICommand> NoteOnCommandProperty =
        AvaloniaProperty.Register<VelocityButton, ICommand>(nameof(NoteOnCommand));

    public ICommand NoteOnCommand
    {
        get => GetValue(NoteOnCommandProperty);
        set => SetValue(NoteOnCommandProperty, value);
    }

    public static readonly StyledProperty<ICommand> NoteOffCommandProperty =
        AvaloniaProperty.Register<VelocityButton, ICommand>(nameof(NoteOffCommand));

    public ICommand NoteOffCommand
    {
        get => GetValue(NoteOffCommandProperty);
        set => SetValue(NoteOffCommandProperty, value);
    }

    public VelocityButton()
    {
        InitializeComponent();

        PlayButton.AddHandler(PointerPressedEvent, OnPressed, RoutingStrategies.Tunnel);
        PlayButton.AddHandler(PointerReleasedEvent, OnReleased, RoutingStrategies.Tunnel);
        PlayButton.AddHandler(PointerCaptureLostEvent, OnCaptureLost, RoutingStrategies.Direct);
        PlayButton.PointerMoved += OnMoved;
        PlayButton.PointerExited += OnExited;
    }

    public static int ToVelocity(double x, double width)
    {
        double range = width - (EdgeInset * 2);
        double ratio = range > 0 ? Math.Clamp((x - EdgeInset) / range, 0, 1) : 0;
        return 1 + (int)Math.Round(ratio * 126);
    }

    protected override void OnDetachedFromVisualTree(VisualTreeAttachmentEventArgs e)
    {
        // 押している間に行が消えると解放が届かないため、ここで止める
        Release(null);
        base.OnDetachedFromVisualTree(e);
    }

    private void OnPressed(object sender, PointerPressedEventArgs e)
    {
        var point = e.GetCurrentPoint(PlayButton);
        if (_isPressed || !point.Properties.IsLeftButtonPressed || CommandParameter is not CandidateRow row)
        {
            return;
        }

        _isPressed = true;
        e.Pointer.Capture(PlayButton);

        // 鳴らす音とVelocityは押した時点で決め、押している間は変えない
        int velocity = ToVelocity(point.Position.X, PlayButton.Bounds.Width);
        Show(point.Position.X);

        var audition = new CandidateAudition(row, velocity, e.KeyModifiers.HasFlag(KeyModifiers.Control));
        if (NoteOnCommand?.CanExecute(audition) == true)
        {
            NoteOnCommand.Execute(audition);
        }
    }

    private void OnReleased(object sender, PointerReleasedEventArgs e) => Release(e.Pointer);

    private void OnCaptureLost(object sender, PointerCaptureLostEventArgs e) => Release(null);

    private void OnMoved(object sender, PointerEventArgs e)
    {
        if (!_isPressed)
        {
            Show(e.GetPosition(PlayButton).X);
        }
    }

    private void OnExited(object sender, PointerEventArgs e)
    {
        if (!_isPressed)
        {
            Hide();
        }
    }

    private void Release(IPointer pointer)
    {
        if (!_isPressed)
        {
            return;
        }

        _isPressed = false;
        pointer?.Capture(null);
        Hide();

        if (NoteOffCommand?.CanExecute(null) == true)
        {
            NoteOffCommand.Execute(null);
        }
    }

    private void Show(double x)
    {
        Canvas.SetLeft(Marker, Math.Clamp(x - 1, 0, Math.Max(0, PlayButton.Bounds.Width - 2)));
        Marker.IsVisible = true;
        VelocityText.Text = ToVelocity(x, PlayButton.Bounds.Width).ToString();
    }

    private void Hide()
    {
        Marker.IsVisible = false;
        VelocityText.Text = string.Empty;
    }
}
