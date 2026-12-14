using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Threading;
using ICQ6Telegram.BoxelyRuntime;
using ICQ6Telegram.Telegram;
using MediaColor = System.Windows.Media.Color;
using WpfImage = System.Windows.Controls.Image;

namespace ICQ6Telegram.Desktop;

/// <summary>
/// Authentic 228x114 layered ICQ 6 Toaster popup rendered directly from summary-top.png + summary-middle.png.
/// Suppressed automatically for muted chats/groups/channels.
/// </summary>
public sealed class ToasterWindow : Window
{
    private readonly BoxelyEngine _theme;
    private readonly ITelegramService _tg;
    private readonly IcqWindowFrameDecorator _frame;
    private readonly WpfImage _titleIcon;
    private readonly TextBlock _titleLabel;
    private readonly WpfImage _avatarImg;
    private readonly TextBlock _bodyLabel;
    private readonly DispatcherTimer _autoCloseTimer;

    private string _chatId = "";

    public event Action<string>? OpenChatRequested;

    public ToasterWindow(BoxelyEngine theme, ITelegramService tg)
    {
        _theme = theme;
        _tg = tg;

        var spec = theme.WindowSpecs.GetValueOrDefault("ToasterDlg")
            ?? new BoxelyWindowSpec("ToasterDlg", 228, 114, 228, 114, 31, 18, 8, 38, 8);

        Width = 228;
        Height = 114;
        WindowStyle = WindowStyle.None;
        AllowsTransparency = true;
        Background = System.Windows.Media.Brushes.Transparent;
        ResizeMode = ResizeMode.NoResize;
        Topmost = true;
        ShowInTaskbar = false;
        ShowActivated = false;

        var root = new Grid();
        root.RowDefinitions.Add(new RowDefinition { Height = new GridLength(31) });
        root.RowDefinitions.Add(new RowDefinition { Height = new GridLength(1, GridUnitType.Star) });

        // Header bar inside summary-top.png (between x=12 and x=215)
        var headerGrid = new Grid { Height = 31 };
        headerGrid.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
        headerGrid.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
        headerGrid.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });

        _titleIcon = new WpfImage
        {
            Source = theme.GetBitmap("Common/IcqIcons/IncomingIcons/im-ic.png")
                     ?? theme.GetBitmap("Common/IcqIcons/WindowsIcons/win-icon-message.png"),
            Width = 16,
            Height = 16,
            Stretch = Stretch.Uniform,
            Margin = new Thickness(5, 6, 5, 0),
            VerticalAlignment = VerticalAlignment.Center
        };
        Grid.SetColumn(_titleIcon, 0);

        _titleLabel = new TextBlock
        {
            FontFamily = new System.Windows.Media.FontFamily("Tahoma"),
            FontSize = 11,
            FontWeight = FontWeights.Bold,
            Foreground = System.Windows.Media.Brushes.White,
            TextTrimming = TextTrimming.CharacterEllipsis,
            VerticalAlignment = VerticalAlignment.Center,
            Margin = new Thickness(0, 6, 4, 0)
        };
        Grid.SetColumn(_titleLabel, 1);

        var closeBtn = IcqCaptionButtonFactory.Create(theme, "close", "Закрыть", (_, _) => HideToast());
        closeBtn.Margin = new Thickness(0, 6, 4, 0);
        closeBtn.VerticalAlignment = VerticalAlignment.Center;
        Grid.SetColumn(closeBtn, 2);

        headerGrid.Children.Add(_titleIcon);
        headerGrid.Children.Add(_titleLabel);
        headerGrid.Children.Add(closeBtn);
        Grid.SetRow(headerGrid, 0);
        root.Children.Add(headerGrid);

        // Message body inside summary-middle.png
        var bodyGrid = new Grid
        {
            Margin = new Thickness(7, 8, 7, 6),
            Cursor = System.Windows.Input.Cursors.Hand
        };
        bodyGrid.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(42) });
        bodyGrid.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });

        var avatarFrame = new Border
        {
            Width = 36,
            Height = 36,
            BorderBrush = IcqPalette.FreezeBrush(MediaColor.FromRgb(0x41, 0xA3, 0xB4)),
            BorderThickness = new Thickness(1),
            Background = System.Windows.Media.Brushes.White,
            VerticalAlignment = VerticalAlignment.Top,
            CornerRadius = new CornerRadius(2)
        };
        _avatarImg = new WpfImage
        {
            Stretch = Stretch.UniformToFill,
            Source = theme.GetBitmap("ContactList/Avatars/no_avatar.png")
        };
        avatarFrame.Child = _avatarImg;
        Grid.SetColumn(avatarFrame, 0);

        var txtStack = new StackPanel { Margin = new Thickness(7, 0, 0, 0), VerticalAlignment = VerticalAlignment.Top };
        _bodyLabel = new TextBlock
        {
            FontFamily = new System.Windows.Media.FontFamily("Tahoma"),
            FontSize = 11,
            Foreground = IcqPalette.DarkTextBrush,
            TextWrapping = TextWrapping.Wrap,
            TextTrimming = TextTrimming.CharacterEllipsis,
            MaxHeight = 46,
            LineHeight = 14
        };
        var openHint = new TextBlock
        {
            Text = "Открыть чат",
            FontFamily = new System.Windows.Media.FontFamily("Tahoma"),
            FontSize = 10,
            Foreground = IcqPalette.TealTextBrush,
            TextDecorations = TextDecorations.Underline,
            Margin = new Thickness(0, 3, 0, 0)
        };
        txtStack.Children.Add(_bodyLabel);
        txtStack.Children.Add(openHint);
        Grid.SetColumn(txtStack, 1);

        bodyGrid.Children.Add(avatarFrame);
        bodyGrid.Children.Add(txtStack);
        bodyGrid.MouseLeftButtonUp += (_, _) =>
        {
            var id = _chatId;
            HideToast();
            if (!string.IsNullOrEmpty(id))
                OpenChatRequested?.Invoke(id);
        };
        Grid.SetRow(bodyGrid, 1);
        root.Children.Add(bodyGrid);

        _frame = new IcqWindowFrameDecorator
        {
            Theme = theme,
            ChromeKind = IcqChromeKind.Toaster,
            IsWindowActive = true,
            Child = root
        };
        Content = _frame;

        _autoCloseTimer = new DispatcherTimer { Interval = TimeSpan.FromSeconds(5.5) };
        _autoCloseTimer.Tick += (_, _) =>
        {
            if (!IsMouseOver) HideToast();
        };
    }

    public void ShowMessageToast(string chatId, string title, string body, string? avatarKey = null)
    {
        _chatId = chatId;
        _titleLabel.Text = string.IsNullOrWhiteSpace(title) ? "ICQ" : title;
        _bodyLabel.Text = string.IsNullOrWhiteSpace(body) ? "[Новое сообщение]" : body;
        var avKey = string.IsNullOrWhiteSpace(avatarKey) ? chatId : avatarKey;
        WpfMediaCache.AttachAvatarAsync(_avatarImg, avKey, () => _tg.ResolveAvatarAsync(avKey), 64, _theme.GetBitmap("ContactList/Avatars/no_avatar.png"), () => _chatId == chatId);

        var wa = SystemParameters.WorkArea;
        Left = wa.Right - Width - 8;
        Top = wa.Bottom - Height - 6;

        _autoCloseTimer.Stop();
        _autoCloseTimer.Start();
        if (!IsVisible) Show();
    }

    private void HideToast()
    {
        _autoCloseTimer.Stop();
        Hide();
    }
}
