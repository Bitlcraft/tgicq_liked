using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using System.Windows.Threading;
using ICQ6Telegram.BoxelyRuntime;
using ICQ6Telegram.Telegram;
using MediaColor = System.Windows.Media.Color;
using WpfImage = System.Windows.Controls.Image;

namespace ICQ6Telegram.Desktop;

/// <summary>
/// Authentic ICQ 6 1:1 Audio & Video Call window built natively from AvSessionDlg.box & AvSessionPanel.style.box.
/// </summary>
public sealed class AvSessionWindow : Window
{
    private readonly BoxelyEngine _theme;
    private readonly ITelegramService _tg;
    private readonly IcqWindowFrameDecorator _frame;
    private readonly TextBlock _headerTitle;
    private readonly TextBlock _peerName;
    private readonly TextBlock _stateLabel;
    private readonly TextBlock _emojiKeyLabel;
    private readonly WpfImage _avatarImg;
    private readonly WpfImage _eqImg;
    private readonly System.Windows.Controls.Button _acceptBtn;
    private readonly System.Windows.Controls.Button _videoToggleBtn;
    private readonly System.Windows.Controls.Button _hangupBtn;
    private readonly DispatcherTimer _callTimer;

    private CallDto? _call;
    private int _eqIdx = 1;

    public AvSessionWindow(BoxelyEngine theme, ITelegramService tg)
    {
        _theme = theme;
        _tg = tg;

        var spec = theme.WindowSpecs.GetValueOrDefault("AvSessionDlg")
            ?? new BoxelyWindowSpec("AvSessionDlg", 360, 390, 320, 320, 50, 15, 10, 55, 18);

        Width = spec.Width;
        Height = spec.Height;
        MinWidth = spec.MinWidth;
        MinHeight = spec.MinHeight;
        WindowStyle = WindowStyle.None;
        AllowsTransparency = true;
        Background = System.Windows.Media.Brushes.Transparent;
        WindowStartupLocation = WindowStartupLocation.CenterScreen;

        var root = new Grid();
        root.RowDefinitions.Add(new RowDefinition { Height = new GridLength(spec.TopBarHeight) });
        root.RowDefinitions.Add(new RowDefinition { Height = new GridLength(1, GridUnitType.Star) });

        // Top Bar
        var topBar = new Grid { Background = System.Windows.Media.Brushes.Transparent };
        topBar.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
        topBar.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
        topBar.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
        topBar.MouseLeftButtonDown += (_, e) => { if (e.ChangedButton == System.Windows.Input.MouseButton.Left) DragMove(); };

        var icon = new WpfImage
        {
            Source = theme.GetBitmap("Common/IcqIcons/WindowsIcons/win-icon-voice-call.png")
                     ?? theme.GetBitmap("Common/IcqIcons/WindowsIcons/win-icon-default.png"),
            Width = 18,
            Height = 18,
            Margin = new Thickness(12, 10, 8, 0),
            VerticalAlignment = VerticalAlignment.Top
        };
        Grid.SetColumn(icon, 0);

        _headerTitle = new TextBlock
        {
            Text = theme.T("AvSessionDlg.title", "Звонок"),
            FontFamily = new System.Windows.Media.FontFamily("Tahoma"),
            FontSize = 13,
            FontWeight = FontWeights.Bold,
            Foreground = System.Windows.Media.Brushes.White,
            Margin = new Thickness(0, 11, 8, 0),
            VerticalAlignment = VerticalAlignment.Top
        };
        Grid.SetColumn(_headerTitle, 1);

        var capControls = new StackPanel
        {
            Orientation = System.Windows.Controls.Orientation.Horizontal,
            Margin = new Thickness(0, 10, 8, 0),
            VerticalAlignment = VerticalAlignment.Top
        };
        capControls.Children.Add(IcqCaptionButtonFactory.Create(theme, "min", "Свернуть", (_, _) => WindowState = WindowState.Minimized));
        capControls.Children.Add(IcqCaptionButtonFactory.Create(theme, "close", "Завершить", async (_, _) => await HangupAsync()));
        Grid.SetColumn(capControls, 2);

        topBar.Children.Add(icon);
        topBar.Children.Add(_headerTitle);
        topBar.Children.Add(capControls);
        Grid.SetRow(topBar, 0);
        root.Children.Add(topBar);

        // Video / Audio Stage
        var body = new Grid { Margin = new Thickness(12, 4, 12, 12) };
        body.RowDefinitions.Add(new RowDefinition { Height = new GridLength(1, GridUnitType.Star) });
        body.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto });
        body.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto });

        var stage = new BoxelyBorderDecorator
        {
            Image = theme.GetBitmap("AvSession/video-bg.png"),
            Slice = new BoxelySlice(12, 12, 12, 12),
            InnerPadding = new Thickness(12)
        };
        var stageStack = new StackPanel
        {
            VerticalAlignment = VerticalAlignment.Center,
            HorizontalAlignment = System.Windows.HorizontalAlignment.Center
        };
        var avatarBox = new Border
        {
            Width = 96,
            Height = 96,
            BorderBrush = IcqPalette.FreezeBrush(MediaColor.FromRgb(0x41, 0xA3, 0xB4)),
            BorderThickness = new Thickness(2),
            CornerRadius = new CornerRadius(4),
            Background = System.Windows.Media.Brushes.White,
            HorizontalAlignment = System.Windows.HorizontalAlignment.Center
        };
        _avatarImg = new WpfImage
        {
            Source = theme.GetBitmap("ContactList/Avatars/no_avatar.png"),
            Stretch = Stretch.UniformToFill
        };
        avatarBox.Child = _avatarImg;
        stageStack.Children.Add(avatarBox);

        _peerName = new TextBlock
        {
            FontFamily = new System.Windows.Media.FontFamily("Tahoma"),
            FontSize = 13,
            FontWeight = FontWeights.Bold,
            Foreground = IcqPalette.TealTextBrush,
            HorizontalAlignment = System.Windows.HorizontalAlignment.Center,
            Margin = new Thickness(0, 8, 0, 2)
        };
        stageStack.Children.Add(_peerName);

        _stateLabel = new TextBlock
        {
            FontFamily = new System.Windows.Media.FontFamily("Tahoma"),
            FontSize = 11,
            Foreground = IcqPalette.DarkTextBrush,
            HorizontalAlignment = System.Windows.HorizontalAlignment.Center
        };
        stageStack.Children.Add(_stateLabel);

        _emojiKeyLabel = new TextBlock
        {
            FontFamily = IcqPalette.IcqFont,
            FontSize = 16,
            HorizontalAlignment = System.Windows.HorizontalAlignment.Center,
            Margin = new Thickness(0, 6, 0, 0),
            ToolTip = "Ключ шифрования звонка"
        };
        stageStack.Children.Add(_emojiKeyLabel);

        stage.Child = stageStack;
        Grid.SetRow(stage, 0);
        body.Children.Add(stage);

        _eqImg = new WpfImage
        {
            Source = theme.GetBitmap("AvSession/equalizer-dis.png"),
            Height = 20,
            Stretch = Stretch.None,
            HorizontalAlignment = System.Windows.HorizontalAlignment.Center,
            Margin = new Thickness(0, 8, 0, 6)
        };
        Grid.SetRow(_eqImg, 1);
        body.Children.Add(_eqImg);

        // Call Action Buttons
        var btnBar = new StackPanel
        {
            Orientation = System.Windows.Controls.Orientation.Horizontal,
            HorizontalAlignment = System.Windows.HorizontalAlignment.Center,
            Margin = new Thickness(0, 4, 0, 0)
        };

        _acceptBtn = CreateBitmapButton("AvSession/call-button", "Ответить", async (_, _) =>
        {
            if (_call is not null)
                await _tg.AcceptCallAsync(_call.CallId, _call.Video);
        });
        _acceptBtn.Margin = new Thickness(0, 0, 10, 0);
        btnBar.Children.Add(_acceptBtn);

        _videoToggleBtn = new IcqButton(theme) { Content = "Видео", Margin = new Thickness(0, 0, 10, 0), VerticalAlignment = VerticalAlignment.Center };
        _videoToggleBtn.Click += async (_, _) =>
        {
            if (_call is not null)
                await _tg.ToggleVideoAsync(_call.CallId, !_call.Video);
        };
        btnBar.Children.Add(_videoToggleBtn);

        _hangupBtn = CreateBitmapButton("AvSession/hangup-button", "Сбросить", async (_, _) => await HangupAsync());
        btnBar.Children.Add(_hangupBtn);

        Grid.SetRow(btnBar, 2);
        body.Children.Add(btnBar);

        Grid.SetRow(body, 1);
        root.Children.Add(body);

        _frame = new IcqWindowFrameDecorator
        {
            Theme = theme,
            ChromeKind = IcqChromeKind.StandardWindow,
            Child = root
        };
        Content = _frame;
        Activated += (_, _) => { _frame.IsWindowActive = true; _frame.InvalidateVisual(); };
        Deactivated += (_, _) => { _frame.IsWindowActive = false; _frame.InvalidateVisual(); };

        _callTimer = new DispatcherTimer { Interval = TimeSpan.FromMilliseconds(220) };
        _callTimer.Tick += (_, _) => UpdateLiveCallTimer();
    }

    private System.Windows.Controls.Button CreateBitmapButton(string relBase, string tip, RoutedEventHandler onClick)
    {
        var norm = _theme.GetBitmap($"{relBase}.png");
        var over = _theme.GetBitmap($"{relBase}-over.png") ?? norm;
        var img = new WpfImage { Source = norm, Width = 46, Height = 37, Stretch = Stretch.None };
        var b = new System.Windows.Controls.Button
        {
            Width = 46,
            Height = 37,
            Background = System.Windows.Media.Brushes.Transparent,
            BorderThickness = new Thickness(0),
            Content = img,
            ToolTip = tip,
            Cursor = System.Windows.Input.Cursors.Hand
        };
        var tpl = new ControlTemplate(typeof(System.Windows.Controls.Button));
        var cp = new FrameworkElementFactory(typeof(ContentPresenter));
        tpl.VisualTree = cp;
        b.Template = tpl;
        b.MouseEnter += (_, _) => img.Source = over;
        b.MouseLeave += (_, _) => img.Source = norm;
        b.Click += onClick;
        return b;
    }

    public void ShowOrUpdateCall(CallDto call)
    {
        _call = call;
        _headerTitle.Text = call.Video ? "Видеозвонок" : "Аудиозвонок";
        _peerName.Text = call.PeerName;
        _emojiKeyLabel.Text = call.EmojiFingerprint.Count > 0 ? string.Join("  ", call.EmojiFingerprint) : "";
        _acceptBtn.Visibility = !call.Outgoing && call.State == "ringing" ? Visibility.Visible : Visibility.Collapsed;
        _videoToggleBtn.Content = call.Video ? "Видео: Вкл" : "Видео: Выкл";
        _avatarImg.Source = _theme.GetBitmap("ContactList/Avatars/no_avatar.png");
        WpfMediaCache.AttachAsync(_avatarImg, () => _tg.ResolveAvatarAsync(call.PeerId), 96);

        UpdateStateText(call);

        if (call.State == "ended")
        {
            _callTimer.Stop();
            _ = Task.Delay(1200).ContinueWith(_ => Dispatcher.InvokeAsync(Hide));
        }
        else
        {
            if (!_callTimer.IsEnabled) _callTimer.Start();
            if (!IsVisible) Show();
            Activate();
        }
    }

    private void UpdateStateText(CallDto call)
    {
        _stateLabel.Text = call.State switch
        {
            "requesting" => "Инициализация вызова...",
            "ringing" => call.Outgoing ? "Ожидание ответа..." : "Входящий звонок...",
            "connecting" => "Устанавливается соединение...",
            "active" => FormatDuration(call.StartedAt),
            "ended" => $"Завершён ({call.Reason ?? "disconnect"})",
            _ => call.State
        };
    }

    private void UpdateLiveCallTimer()
    {
        if (_call is null) return;
        if (_call.State == "active")
        {
            UpdateStateText(_call);
            _eqIdx = (_eqIdx % 5) + 1;
            _eqImg.Source = _theme.GetBitmap($"AvSession/eq{_eqIdx}.png") ?? _eqImg.Source;
        }
        else
        {
            _eqImg.Source = _theme.GetBitmap("AvSession/equalizer-dis.png");
        }
    }

    private static string FormatDuration(double? startedAt)
    {
        if (startedAt is not > 0) return "На линии";
        var nowSec = DateTimeOffset.UtcNow.ToUnixTimeMilliseconds() / 1000.0;
        var span = TimeSpan.FromSeconds(Math.Max(0, nowSec - startedAt.Value));
        return $"На линии {span:mm\\:ss}";
    }

    private async Task HangupAsync()
    {
        if (_call is not null && _call.State != "ended")
        {
            try { await _tg.DiscardCallAsync(_call.CallId, "hangup"); } catch { }
        }
        _callTimer.Stop();
        Hide();
    }
}
