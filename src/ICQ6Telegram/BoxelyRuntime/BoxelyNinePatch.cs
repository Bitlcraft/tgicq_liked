using System.Collections.Concurrent;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Data;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using WpfButton = System.Windows.Controls.Button;
using WpfImage = System.Windows.Controls.Image;
using MediaColor = System.Windows.Media.Color;
using MediaBrush = System.Windows.Media.Brush;
using MediaPen = System.Windows.Media.Pen;

namespace ICQ6Telegram.BoxelyRuntime;

public enum IcqChromeKind
{
    MainSignIn,
    StandardWindow,
    Toaster
}

/// <summary>
/// Pixel-exact Boxely 9-slice renderer with safe slice clamping and CroppedBitmap caching.
/// Eliminates CSS border-image scaling bugs (such as main-button.png middle washout and window-topimg notch distortion).
/// </summary>
public static class BoxelyNinePatchRenderer
{
    private readonly record struct SliceCacheKey(BitmapSource Source, int L, int T, int R, int B);
    private static readonly ConcurrentDictionary<SliceCacheKey, BitmapSource?[]> SliceCache = new();

    public static BoxelySlice NormalizeSlice(BitmapSource src, BoxelySlice raw)
    {
        int w = src.PixelWidth;
        int h = src.PixelHeight;
        if (w <= 0 || h <= 0) return new(0, 0, 0, 0);

        int top = raw.Top;
        int right = raw.Right;
        int bottom = raw.Bottom;
        int left = raw.Left;

        // If author wrote L T R B where T+B fits W and R+L fits H (like main-button 13 10 13 10 on 74x23)
        if (top + bottom >= h && left + right < h && top + bottom < w)
            (left, top, right, bottom) = (raw.Top, raw.Right, raw.Bottom, raw.Left);

        if (left + right >= w)
        {
            double s = (w - 1.0) / Math.Max(1, left + right);
            left = Math.Max(0, (int)Math.Floor(left * s));
            right = Math.Max(0, (int)Math.Floor(right * s));
        }

        if (top + bottom >= h)
        {
            // Keep top intact if window header notch lives in top; keep at least 1px center band
            if (top >= h - 1)
            {
                top = Math.Max(0, h - 3);
                bottom = h - top - 1;
            }
            else
            {
                bottom = Math.Max(0, h - top - 1);
            }
        }

        return new BoxelySlice(top, right, bottom, left);
    }

    public static void DrawNinePatch(DrawingContext dc, BitmapSource src, Rect bounds, BoxelySlice rawSlice)
    {
        if (bounds.Width <= 0 || bounds.Height <= 0 || src.PixelWidth <= 0 || src.PixelHeight <= 0)
            return;

        var s = NormalizeSlice(src, rawSlice);
        int sw = src.PixelWidth;
        int sh = src.PixelHeight;

        int x0 = 0, x1 = s.Left, x2 = sw - s.Right, x3 = sw;
        int y0 = 0, y1 = s.Top, y2 = sh - s.Bottom, y3 = sh;

        var key = new SliceCacheKey(src, x1, y1, x3 - x2, y3 - y2);
        var patches = SliceCache.GetOrAdd(key, _ => BuildPatches(src, x0, x1, x2, x3, y0, y1, y2, y3));

        double dl = Math.Min(s.Left, bounds.Width * 0.49);
        double dr = Math.Min(s.Right, bounds.Width * 0.49);
        double dt = Math.Min(s.Top, bounds.Height * 0.49);
        double db = Math.Min(s.Bottom, bounds.Height * 0.49);

        // Preserve native top+bottom height when drawn near natural height (crisp window bar / buttons)
        if (s.Top + s.Bottom < bounds.Height)
        {
            dt = s.Top;
            db = s.Bottom;
        }
        if (s.Left + s.Right < bounds.Width)
        {
            dl = s.Left;
            dr = s.Right;
        }

        double dmW = Math.Max(0, bounds.Width - dl - dr);
        double dmH = Math.Max(0, bounds.Height - dt - db);

        double[] dx = [bounds.X, bounds.X + dl, bounds.X + dl + dmW, bounds.X + bounds.Width];
        double[] dy = [bounds.Y, bounds.Y + dt, bounds.Y + dt + dmH, bounds.Y + bounds.Height];

        int idx = 0;
        for (int row = 0; row < 3; row++)
        {
            double rh = dy[row + 1] - dy[row];
            for (int col = 0; col < 3; col++)
            {
                double cw = dx[col + 1] - dx[col];
                var patch = patches[idx++];
                if (patch is not null && cw > 0.01 && rh > 0.01)
                    dc.DrawImage(patch, new Rect(dx[col], dy[row], cw, rh));
            }
        }
    }

    private static BitmapSource?[] BuildPatches(BitmapSource src, int x0, int x1, int x2, int x3, int y0, int y1, int y2, int y3)
    {
        int[] xs = [x0, x1, x2, x3];
        int[] ys = [y0, y1, y2, y3];
        var arr = new BitmapSource?[9];
        int idx = 0;
        for (int r = 0; r < 3; r++)
        {
            int ph = ys[r + 1] - ys[r];
            for (int c = 0; c < 3; c++)
            {
                int pw = xs[c + 1] - xs[c];
                if (pw > 0 && ph > 0)
                {
                    var cb = new CroppedBitmap(src, new Int32Rect(xs[c], ys[r], pw, ph));
                    cb.Freeze();
                    arr[idx] = cb;
                }
                idx++;
            }
        }
        return arr;
    }
}

/// <summary>
/// Renders a true layered ICQ 6 window chrome with zero seam drift between header and body.
/// Safe interior content sits neatly inside the 1px #1579AA border so child controls never clip it.
/// </summary>
public sealed class IcqWindowFrameDecorator : Decorator
{
    private static readonly BoxelySlice TopSignInSlice = new(20, 20, 35, 110);
    private static readonly BoxelySlice TopStdSlice = new(47, 20, 2, 110);
    private static readonly BoxelySlice MainBodySlice = new(20, 20, 20, 20);

    public IcqChromeKind ChromeKind { get; set; } = IcqChromeKind.StandardWindow;
    public BoxelyEngine? Theme { get; set; }
    public bool IsWindowActive { get; set; } = true;
    public bool RenderMatteTransparent { get; set; } = true;

    public Thickness InteriorPadding => ChromeKind == IcqChromeKind.Toaster
        ? new Thickness(13, 0, 13, 8)
        : new Thickness(8, 0, 8, 8);

    public IcqWindowFrameDecorator()
    {
        SnapsToDevicePixels = true;
        UseLayoutRounding = true;
        RenderOptions.SetBitmapScalingMode(this, BitmapScalingMode.NearestNeighbor);
    }

    protected override System.Windows.Size MeasureOverride(System.Windows.Size constraint)
    {
        var pad = InteriorPadding;
        var inner = new System.Windows.Size(
            Math.Max(0, constraint.Width - pad.Left - pad.Right),
            Math.Max(0, constraint.Height - pad.Top - pad.Bottom));
        Child?.Measure(inner);
        return Child is null
            ? new System.Windows.Size(pad.Left + pad.Right, pad.Top + pad.Bottom)
            : new System.Windows.Size(Child.DesiredSize.Width + pad.Left + pad.Right, Child.DesiredSize.Height + pad.Top + pad.Bottom);
    }

    protected override System.Windows.Size ArrangeOverride(System.Windows.Size arrangeSize)
    {
        var pad = InteriorPadding;
        Child?.Arrange(new Rect(
            pad.Left,
            pad.Top,
            Math.Max(0, arrangeSize.Width - pad.Left - pad.Right),
            Math.Max(0, arrangeSize.Height - pad.Top - pad.Bottom)));
        return arrangeSize;
    }

    protected override void OnRender(DrawingContext dc)
    {
        base.OnRender(dc);
        if (Theme is null || ActualWidth <= 2 || ActualHeight <= 2)
            return;

        double w = Math.Round(ActualWidth);
        double h = Math.Round(ActualHeight);

        if (ChromeKind == IcqChromeKind.Toaster)
        {
            var topImg = Theme.GetBitmap("Common/IcqGeneralWindows/summary-top.png");
            var botImg = Theme.GetBitmap("Common/IcqGeneralWindows/summary-middle.png");
            double topH = topImg?.PixelHeight ?? 31;
            if (topImg is not null)
                dc.DrawImage(topImg, new Rect(0, 0, w, topH));
            if (botImg is not null)
                dc.DrawImage(botImg, new Rect(0, topH, w, Math.Max(0, h - topH)));
            return;
        }

        if (ChromeKind == IcqChromeKind.MainSignIn)
        {
            var topRel = IsWindowActive
                ? "Common/IcqGeneralWindows/sign-in-cl-topimg.png"
                : "Common/IcqGeneralWindows/sign-in-cl-topimg-dis.png";
            var botRel = "Common/IcqGeneralWindows/sign-in-cl-window-mainimg.png";
            var topBmp = Theme.GetChromeBitmap(topRel, isTopChunk: true, isBottomChunk: false)
                         ?? Theme.GetChromeBitmap("Common/IcqGeneralWindows/sign-in-cl-topimg.png", true, false);
            var botBmp = Theme.GetChromeBitmap(botRel, isTopChunk: false, isBottomChunk: true);

            double topH = 55;
            if (topBmp is not null)
                BoxelyNinePatchRenderer.DrawNinePatch(dc, topBmp, new Rect(0, 0, w, topH), TopSignInSlice);
            if (botBmp is not null && h > topH)
                BoxelyNinePatchRenderer.DrawNinePatch(dc, botBmp, new Rect(0, topH, w, h - topH), MainBodySlice);
            return;
        }

        // StandardWindow (MsgSessionDlg / AvSessionDlg): exact 50px top bar + seamless mainimg directly at y=50
        {
            var topRel = IsWindowActive
                ? "Common/IcqGeneralWindows/window-topimg.png"
                : "Common/IcqGeneralWindows/window-topimg-dis.png";
            var botRel = "Common/IcqGeneralWindows/window-mainimg.png";
            var topBmp = Theme.GetChromeBitmap(topRel, isTopChunk: true, isBottomChunk: false)
                         ?? Theme.GetChromeBitmap("Common/IcqGeneralWindows/window-topimg.png", true, false);
            var botBmp = Theme.GetChromeBitmap(botRel, isTopChunk: false, isBottomChunk: true);

            double topH = 50;
            if (topBmp is not null)
                BoxelyNinePatchRenderer.DrawNinePatch(dc, topBmp, new Rect(0, 0, w, topH), TopStdSlice);
            if (botBmp is not null && h > topH)
                BoxelyNinePatchRenderer.DrawNinePatch(dc, botBmp, new Rect(0, topH, w, h - topH), MainBodySlice);
        }
    }
}

/// <summary>
/// Crisp Boxely 9-slice visual background decorator (for search bars, cl-border-frame, preview-flip, bottom bars, etc.).
/// </summary>
public sealed class BoxelyBorderDecorator : Decorator
{
    public BitmapSource? Image { get; set; }
    public BoxelySlice Slice { get; set; } = new(5, 5, 5, 5);
    public Thickness InnerPadding { get; set; } = new(0);

    public BoxelyBorderDecorator()
    {
        SnapsToDevicePixels = true;
        UseLayoutRounding = true;
    }

    protected override System.Windows.Size MeasureOverride(System.Windows.Size constraint)
    {
        var inner = new System.Windows.Size(
            Math.Max(0, constraint.Width - InnerPadding.Left - InnerPadding.Right),
            Math.Max(0, constraint.Height - InnerPadding.Top - InnerPadding.Bottom));
        Child?.Measure(inner);
        return Child is null
            ? new System.Windows.Size(InnerPadding.Left + InnerPadding.Right, InnerPadding.Top + InnerPadding.Bottom)
            : new System.Windows.Size(Child.DesiredSize.Width + InnerPadding.Left + InnerPadding.Right, Child.DesiredSize.Height + InnerPadding.Top + InnerPadding.Bottom);
    }

    protected override System.Windows.Size ArrangeOverride(System.Windows.Size arrangeSize)
    {
        Child?.Arrange(new Rect(
            InnerPadding.Left,
            InnerPadding.Top,
            Math.Max(0, arrangeSize.Width - InnerPadding.Left - InnerPadding.Right),
            Math.Max(0, arrangeSize.Height - InnerPadding.Top - InnerPadding.Bottom)));
        return arrangeSize;
    }

    protected override void OnRender(DrawingContext dc)
    {
        base.OnRender(dc);
        if (Image is not null && ActualWidth > 0 && ActualHeight > 0)
            BoxelyNinePatchRenderer.DrawNinePatch(dc, Image, new Rect(0, 0, Math.Round(ActualWidth), Math.Round(ActualHeight)), Slice);
    }
}

/// <summary>
/// Authentic ICQ 6 glossy push button driven natively by main-button*.png (74x23, slice L13 T10 R13 B10).
/// </summary>
public sealed class IcqButton : WpfButton
{
    private readonly BoxelyEngine? _theme;
    private static readonly BoxelySlice MainButtonSlice = new(10, 13, 10, 13);

    public string ButtonKind { get; set; } = "main"; // main | toolbar | small

    public IcqButton() : this(null, "main") { }

    public IcqButton(BoxelyEngine? theme, string kind = "main")
    {
        _theme = theme;
        ButtonKind = kind;
        Cursor = System.Windows.Input.Cursors.Hand;
        Focusable = true;
        SnapsToDevicePixels = true;
        UseLayoutRounding = true;
        FontFamily = new System.Windows.Media.FontFamily("Tahoma");
        FontSize = 11;
        FontWeight = FontWeights.Bold;
        Foreground = new SolidColorBrush(MediaColor.FromRgb(0x12, 0x58, 0x6C));
        Background = System.Windows.Media.Brushes.Transparent;
        BorderThickness = new Thickness(0);
        if (kind == "main")
        {
            Height = 23;
            MinWidth = 64;
            Padding = new Thickness(12, 0, 12, 1);
        }
        else if (kind == "small")
        {
            Height = 23;
            MinWidth = 27;
            Padding = new Thickness(6, 0, 6, 0);
        }
        else
        {
            Height = 32;
            MinWidth = 36;
            Padding = new Thickness(8, 0, 8, 0);
        }

        Template = BuildTemplate();
    }

    private ControlTemplate BuildTemplate()
    {
        var template = new ControlTemplate(typeof(WpfButton));
        var surface = new FrameworkElementFactory(typeof(IcqButtonSurface));
        surface.SetValue(IcqButtonSurface.ButtonKindProperty, ButtonKind);
        surface.SetValue(IcqButtonSurface.ThemeEngineProperty, _theme);
        surface.SetBinding(IcqButtonSurface.IsHoveredProperty, new System.Windows.Data.Binding(nameof(IsMouseOver)) { RelativeSource = RelativeSource.TemplatedParent });
        surface.SetBinding(IcqButtonSurface.IsPressedStateProperty, new System.Windows.Data.Binding(nameof(IsPressed)) { RelativeSource = RelativeSource.TemplatedParent });
        surface.SetBinding(IcqButtonSurface.IsDisabledStateProperty, new System.Windows.Data.Binding(nameof(IsEnabled)) { RelativeSource = RelativeSource.TemplatedParent, Converter = InverseBoolConverter.Instance });
        surface.SetBinding(IcqButtonSurface.IsFocusedStateProperty, new System.Windows.Data.Binding(nameof(IsFocused)) { RelativeSource = RelativeSource.TemplatedParent });

        var cp = new FrameworkElementFactory(typeof(ContentPresenter));
        cp.SetValue(HorizontalAlignmentProperty, System.Windows.HorizontalAlignment.Center);
        cp.SetValue(VerticalAlignmentProperty, VerticalAlignment.Center);
        cp.SetBinding(MarginProperty, new System.Windows.Data.Binding(nameof(Padding)) { RelativeSource = RelativeSource.TemplatedParent });

        surface.AppendChild(cp);
        template.VisualTree = surface;
        return template;
    }

    private sealed class InverseBoolConverter : IValueConverter
    {
        public static readonly InverseBoolConverter Instance = new();
        public object Convert(object value, Type targetType, object parameter, System.Globalization.CultureInfo culture) => value is bool b && !b;
        public object ConvertBack(object value, Type targetType, object parameter, System.Globalization.CultureInfo culture) => value is bool b && !b;
    }

    private sealed class IcqButtonSurface : Decorator
    {
        public static readonly DependencyProperty ButtonKindProperty = DependencyProperty.Register(nameof(ButtonKind), typeof(string), typeof(IcqButtonSurface), new FrameworkPropertyMetadata("main", FrameworkPropertyMetadataOptions.AffectsRender));
        public static readonly DependencyProperty ThemeEngineProperty = DependencyProperty.Register(nameof(ThemeEngine), typeof(BoxelyEngine), typeof(IcqButtonSurface), new FrameworkPropertyMetadata(null, FrameworkPropertyMetadataOptions.AffectsRender));
        public static readonly DependencyProperty IsHoveredProperty = DependencyProperty.Register(nameof(IsHovered), typeof(bool), typeof(IcqButtonSurface), new FrameworkPropertyMetadata(false, FrameworkPropertyMetadataOptions.AffectsRender));
        public static readonly DependencyProperty IsPressedStateProperty = DependencyProperty.Register(nameof(IsPressedState), typeof(bool), typeof(IcqButtonSurface), new FrameworkPropertyMetadata(false, FrameworkPropertyMetadataOptions.AffectsRender));
        public static readonly DependencyProperty IsDisabledStateProperty = DependencyProperty.Register(nameof(IsDisabledState), typeof(bool), typeof(IcqButtonSurface), new FrameworkPropertyMetadata(false, FrameworkPropertyMetadataOptions.AffectsRender));
        public static readonly DependencyProperty IsFocusedStateProperty = DependencyProperty.Register(nameof(IsFocusedState), typeof(bool), typeof(IcqButtonSurface), new FrameworkPropertyMetadata(false, FrameworkPropertyMetadataOptions.AffectsRender));

        public string ButtonKind { get => (string)GetValue(ButtonKindProperty); set => SetValue(ButtonKindProperty, value); }
        public BoxelyEngine? ThemeEngine { get => (BoxelyEngine?)GetValue(ThemeEngineProperty); set => SetValue(ThemeEngineProperty, value); }
        public bool IsHovered { get => (bool)GetValue(IsHoveredProperty); set => SetValue(IsHoveredProperty, value); }
        public bool IsPressedState { get => (bool)GetValue(IsPressedStateProperty); set => SetValue(IsPressedStateProperty, value); }
        public bool IsDisabledState { get => (bool)GetValue(IsDisabledStateProperty); set => SetValue(IsDisabledStateProperty, value); }
        public bool IsFocusedState { get => (bool)GetValue(IsFocusedStateProperty); set => SetValue(IsFocusedStateProperty, value); }

        protected override System.Windows.Size MeasureOverride(System.Windows.Size constraint)
        {
            Child?.Measure(constraint);
            return Child?.DesiredSize ?? base.MeasureOverride(constraint);
        }

        protected override System.Windows.Size ArrangeOverride(System.Windows.Size arrangeSize)
        {
            Child?.Arrange(new Rect(0, IsPressedState ? 1 : 0, arrangeSize.Width, arrangeSize.Height));
            return arrangeSize;
        }

        protected override void OnRender(DrawingContext dc)
        {
            base.OnRender(dc);
            if (ThemeEngine is null || ActualWidth <= 0 || ActualHeight <= 0)
                return;

            string suffix = IsDisabledState ? "-dis"
                          : IsPressedState ? "-press"
                          : IsHovered ? "-over"
                          : IsFocusedState ? "-focus"
                          : "";

            string rel = ButtonKind switch
            {
                "small" => $"IcqMessageDlg/Toolbar/SmallIcons/comm-but-small{suffix}.png",
                "toolbar" => $"IcqMessageDlg/Toolbar/comm-but{suffix}.png",
                _ => $"Common/IcqOverWriteElem/main-button{suffix}.png"
            };

            var bmp = ThemeEngine.GetBitmap(rel)
                      ?? ThemeEngine.GetBitmap(ButtonKind == "small"
                          ? "IcqMessageDlg/Toolbar/SmallIcons/comm-but-small.png"
                          : ButtonKind == "toolbar"
                              ? "IcqMessageDlg/Toolbar/comm-but.png"
                              : "Common/IcqOverWriteElem/main-button.png");

            if (bmp is not null)
            {
                var slice = ButtonKind == "main" ? MainButtonSlice : new BoxelySlice(6, 7, 6, 7);
                BoxelyNinePatchRenderer.DrawNinePatch(dc, bmp, new Rect(0, 0, Math.Round(ActualWidth), Math.Round(ActualHeight)), slice);
            }
        }
    }
}

/// <summary>
/// Builds authentic 17x17 Boxely caption control buttons (close, min, max, restore).
/// </summary>
public static class IcqCaptionButtonFactory
{
    public static WpfButton Create(BoxelyEngine theme, string kind, string tooltip, RoutedEventHandler onClick)
    {
        var normal = theme.GetBitmap($"Common/IcqGeneralWindows/win-{kind}.png");
        var hover = theme.GetBitmap($"Common/IcqGeneralWindows/win-{kind}-over.png") ?? normal;

        var img = new WpfImage
        {
            Source = normal,
            Width = 17,
            Height = 17,
            Stretch = Stretch.None,
            SnapsToDevicePixels = true
        };

        var tpl = new ControlTemplate(typeof(WpfButton));
        var root = new FrameworkElementFactory(typeof(Grid));
        tpl.VisualTree = root;

        var btn = new WpfButton
        {
            Width = 17,
            Height = 17,
            Padding = new Thickness(0),
            Margin = new Thickness(1, 0, 0, 0),
            BorderThickness = new Thickness(0),
            Background = System.Windows.Media.Brushes.Transparent,
            ToolTip = tooltip,
            Cursor = System.Windows.Input.Cursors.Hand,
            Content = img,
            Focusable = false
        };
        var cpFactory = new FrameworkElementFactory(typeof(ContentPresenter));
        root.AppendChild(cpFactory);
        btn.Template = tpl;
        btn.MouseEnter += (_, _) => img.Source = hover;
        btn.MouseLeave += (_, _) => img.Source = normal;
        btn.Click += onClick;
        return btn;
    }
}
