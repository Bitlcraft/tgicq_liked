using System.Windows;
using System.Windows.Media;
using System.Windows.Threading;

namespace ICQ6Telegram.BoxelyRuntime;

/// <summary>
/// Pure native WPF vector control displaying and animating ICQ 6 LoginDlg/sign-in.swf.
/// Zero SVG/HTML bridge required.
/// </summary>
public sealed class SwfFlowerControl : FrameworkElement
{
    private readonly BoxelyEngine? _theme;
    private readonly DispatcherTimer? _timer;
    private DrawingGroup? _currentDrawing;
    private string _state = "idle";
    private int _tick;

    public SwfFlowerControl() : this(null) { }

    public SwfFlowerControl(BoxelyEngine? theme)
    {
        _theme = theme;
        Width = 116;
        Height = 145;
        SnapsToDevicePixels = false;

        RefreshFrame();

        _timer = new DispatcherTimer(DispatcherPriority.Render)
        {
            Interval = TimeSpan.FromMilliseconds(90)
        };
        _timer.Tick += (_, _) =>
        {
            if (_state == "connecting")
            {
                _tick = (_tick + 2) % 120;
                RefreshFrame();
            }
        };
        Loaded += (_, _) => _timer.Start();
        Unloaded += (_, _) => _timer.Stop();
    }

    public string State
    {
        get => _state;
        set
        {
            if (_state == value) return;
            _state = value;
            _tick = 0;
            RefreshFrame();
        }
    }

    public void RefreshFrame()
    {
        if (_theme is null)
            return;
        _currentDrawing = _theme.RenderSwfFlowerFrame(_state, _tick);
        InvalidateVisual();
    }

    protected override void OnRender(DrawingContext dc)
    {
        base.OnRender(dc);
        if (_currentDrawing is null)
            return;

        double sx = ActualWidth / 120.0;
        double sy = ActualHeight / 160.0;
        double s = Math.Min(sx, sy);
        if (s <= 0) return;

        double ox = (ActualWidth - 120.0 * s) / 2.0;
        double oy = (ActualHeight - 160.0 * s) / 2.0;
        dc.PushTransform(new TranslateTransform(ox, oy));
        dc.PushTransform(new ScaleTransform(s, s));
        dc.DrawDrawing(_currentDrawing);
        dc.Pop();
        dc.Pop();
    }
}
