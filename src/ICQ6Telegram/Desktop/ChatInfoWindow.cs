using System.IO;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;
using ICQ6Telegram.BoxelyRuntime;
using ICQ6Telegram.Telegram;
using MediaColor = System.Windows.Media.Color;
using WpfImage = System.Windows.Controls.Image;
using WpfListBox = System.Windows.Controls.ListBox;
using WpfTextBox = System.Windows.Controls.TextBox;

namespace ICQ6Telegram.Desktop;

/// <summary>
/// Authentic ICQ 6 Group/Channel/User Info window displaying full participant roster,
/// status, bio, and quick DM / Leave / Block controls.
/// </summary>
public sealed class ChatInfoWindow : Window
{
    private readonly BoxelyEngine _theme;
    private readonly ITelegramService _tg;
    private readonly string _chatId;
    private readonly IcqWindowFrameDecorator _frame;

    private readonly WpfImage _avatarImg;
    private readonly TextBlock _titleText;
    private readonly TextBlock _subText;
    private readonly TextBlock _bioText;
    private readonly TextBlock _membersHeader;
    private readonly StackPanel _membersStack;
    private readonly StackPanel _actionsRow;

    public event Action<DialogDto>? OpenDirectChatRequested;

    public ChatInfoWindow(BoxelyEngine theme, ITelegramService tg, string chatId, string initialTitle)
    {
        _theme = theme;
        _tg = tg;
        _chatId = chatId;

        Width = 370;
        Height = 490;
        MinWidth = 310;
        MinHeight = 360;
        WindowStyle = WindowStyle.None;
        AllowsTransparency = true;
        Background = System.Windows.Media.Brushes.Transparent;
        WindowStartupLocation = WindowStartupLocation.CenterScreen;

        var root = new Grid();
        root.RowDefinitions.Add(new RowDefinition { Height = new GridLength(50) });
        root.RowDefinitions.Add(new RowDefinition { Height = new GridLength(1, GridUnitType.Star) });

        var topBar = new Grid { Height = 50, Background = System.Windows.Media.Brushes.Transparent };
        topBar.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
        topBar.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
        topBar.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
        topBar.MouseLeftButtonDown += (_, e) => { if (e.ChangedButton == MouseButton.Left) try { DragMove(); } catch { } };

        var icon = new WpfImage
        {
            Source = theme.GetBitmap("Common/IcqIcons/WindowsIcons/win-icon-profiles.png")
                     ?? theme.GetBitmap("Common/IcqIcons/WindowsIcons/win-icon-default.png"),
            Width = 18,
            Height = 18,
            Margin = new Thickness(12, 10, 8, 0),
            VerticalAlignment = VerticalAlignment.Top
        };
        Grid.SetColumn(icon, 0);

        var capTitle = new TextBlock
        {
            Text = $"Информация — {initialTitle}",
            FontFamily = IcqPalette.IcqFont,
            FontSize = 12.5,
            FontWeight = FontWeights.Bold,
            Foreground = System.Windows.Media.Brushes.White,
            Margin = new Thickness(0, 11, 8, 0),
            VerticalAlignment = VerticalAlignment.Top,
            TextTrimming = TextTrimming.CharacterEllipsis
        };
        Grid.SetColumn(capTitle, 1);

        var capCtrls = new StackPanel
        {
            Orientation = System.Windows.Controls.Orientation.Horizontal,
            Margin = new Thickness(0, 10, 8, 0),
            VerticalAlignment = VerticalAlignment.Top
        };
        capCtrls.Children.Add(IcqCaptionButtonFactory.Create(theme, "close", "Закрыть", (_, _) => Close()));
        Grid.SetColumn(capCtrls, 2);

        topBar.Children.Add(icon);
        topBar.Children.Add(capTitle);
        topBar.Children.Add(capCtrls);
        Grid.SetRow(topBar, 0);
        root.Children.Add(topBar);

        var body = new Grid { Margin = new Thickness(10, 4, 10, 10) };
        body.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto });
        body.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto });
        body.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto });
        body.RowDefinitions.Add(new RowDefinition { Height = new GridLength(1, GridUnitType.Star) });

        // Header summary card
        var card = new Border
        {
            Background = IcqPalette.CardBgBrush,
            BorderBrush = IcqPalette.BorderSoftBrush,
            BorderThickness = new Thickness(1),
            CornerRadius = new CornerRadius(3),
            Padding = new Thickness(8),
            Margin = new Thickness(0, 0, 0, 6)
        };
        var cGrid = new Grid();
        cGrid.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(60) });
        cGrid.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });

        var avFrame = new Border
        {
            Width = 52,
            Height = 52,
            BorderBrush = IcqPalette.FreezeBrush(MediaColor.FromRgb(0x41, 0xA3, 0xB4)),
            BorderThickness = new Thickness(1),
            CornerRadius = new CornerRadius(3),
            Background = System.Windows.Media.Brushes.White
        };
        _avatarImg = new WpfImage { Stretch = Stretch.UniformToFill, Source = theme.GetBitmap("ContactList/Avatars/no_avatar.png") };
        avFrame.Child = _avatarImg;
        Grid.SetColumn(avFrame, 0);

        var cStack = new StackPanel { Margin = new Thickness(8, 0, 0, 0), VerticalAlignment = VerticalAlignment.Center };
        _titleText = new TextBlock { Text = initialTitle, FontFamily = IcqPalette.IcqFont, FontSize = 13, FontWeight = FontWeights.Bold, Foreground = IcqPalette.TealTextBrush, TextWrapping = TextWrapping.Wrap };
        _subText = new TextBlock { Text = "Загрузка данных...", FontFamily = IcqPalette.IcqFont, FontSize = 10.5, Foreground = IcqPalette.MutedTextBrush, Margin = new Thickness(0, 2, 0, 0) };
        cStack.Children.Add(_titleText);
        cStack.Children.Add(_subText);
        Grid.SetColumn(cStack, 1);
        cGrid.Children.Add(avFrame);
        cGrid.Children.Add(cStack);
        card.Child = cGrid;
        Grid.SetRow(card, 0);
        body.Children.Add(card);

        _bioText = new TextBlock
        {
            FontFamily = IcqPalette.IcqFont,
            FontSize = 11,
            Foreground = IcqPalette.DarkTextBrush,
            TextWrapping = TextWrapping.Wrap,
            Margin = new Thickness(2, 0, 2, 6),
            Visibility = Visibility.Collapsed
        };
        Grid.SetRow(_bioText, 1);
        body.Children.Add(_bioText);

        var headerAndActions = new StackPanel();
        _actionsRow = new StackPanel { Orientation = System.Windows.Controls.Orientation.Horizontal, Margin = new Thickness(0, 0, 0, 6) };
        headerAndActions.Children.Add(_actionsRow);
        _membersHeader = new TextBlock
        {
            Text = "Участники:",
            FontFamily = IcqPalette.IcqFont,
            FontSize = 11,
            FontWeight = FontWeights.Bold,
            Foreground = IcqPalette.TealTextBrush,
            Margin = new Thickness(2, 2, 0, 4)
        };
        headerAndActions.Children.Add(_membersHeader);
        Grid.SetRow(headerAndActions, 2);
        body.Children.Add(headerAndActions);

        var membersFrame = new BoxelyBorderDecorator
        {
            Image = theme.GetBitmap("ContactList/cl-border-frame.png"),
            Slice = new BoxelySlice(6, 6, 6, 6),
            InnerPadding = new Thickness(4)
        };
        var scroll = new ScrollViewer { VerticalScrollBarVisibility = ScrollBarVisibility.Auto, Background = System.Windows.Media.Brushes.White };
        _membersStack = new StackPanel { Margin = new Thickness(2) };
        scroll.Content = _membersStack;
        membersFrame.Child = scroll;
        Grid.SetRow(membersFrame, 3);
        body.Children.Add(membersFrame);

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
        Win32WindowHelper.AttachResizeBehavior(this, 8);

        WpfMediaCache.AttachAvatarAsync(_avatarImg, chatId, () => _tg.ResolveAvatarAsync(chatId), 96, theme.GetBitmap("ContactList/Avatars/no_avatar.png"));
        Loaded += async (_, _) => await LoadInfoAsync();
    }

    public async Task LoadInfoAsync()
    {
        try
        {
            var info = await _tg.GetChatInfoAsync(_chatId);
            _titleText.Text = info.Title;
            var metaParts = new List<string>();
            if (!string.IsNullOrWhiteSpace(info.Username)) metaParts.Add($"@{info.Username}");
            if (!string.IsNullOrWhiteSpace(info.Phone)) metaParts.Add($"+{info.Phone.TrimStart('+')}");
            if (info.ParticipantsCount is > 0) metaParts.Add($"Участников: {info.ParticipantsCount}");
            else if (!string.IsNullOrWhiteSpace(info.Status)) metaParts.Add(info.Status);
            _subText.Text = string.Join(" • ", metaParts);

            if (!string.IsNullOrWhiteSpace(info.Bio))
            {
                _bioText.Text = info.Bio;
                _bioText.Visibility = Visibility.Visible;
            }

            _actionsRow.Children.Clear();
            if (info.Kind == "user")
            {
                var blockBtn = new IcqButton(_theme, "small") { Content = info.Blocked ? "Разблокировать" : "Заблокировать", Margin = new Thickness(0, 0, 6, 0) };
                blockBtn.Click += async (_, _) =>
                {
                    await _tg.SetUserBlockedAsync(info.Id, !info.Blocked);
                    await LoadInfoAsync();
                };
                _actionsRow.Children.Add(blockBtn);
            }
            else if (info.Kind is "group" or "supergroup" or "forum" or "channel")
            {
                var leaveBtn = new IcqButton(_theme, "small") { Content = "Покинуть чат", Margin = new Thickness(0, 0, 6, 0) };
                leaveBtn.Click += async (_, _) =>
                {
                    if (System.Windows.MessageBox.Show(this, $"Покинуть «{info.Title}»?", "ICQ 6", MessageBoxButton.YesNo, MessageBoxImage.Question) == MessageBoxResult.Yes)
                    {
                        await _tg.LeaveChatAsync(info.Id);
                        Close();
                    }
                };
                _actionsRow.Children.Add(leaveBtn);
            }

            _membersStack.Children.Clear();
            if (info.Members.Count == 0)
            {
                _membersHeader.Text = info.Kind == "channel" ? "Список подписчиков скрыт настройками канала" : "Участники";
                return;
            }

            _membersHeader.Text = $"Участники ({info.Members.Count}):";
            foreach (var m in info.Members)
            {
                var row = new Grid { Margin = new Thickness(0, 1, 0, 2) };
                row.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(32) });
                row.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
                row.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });

                var avBorder = new Border
                {
                    Width = 26,
                    Height = 26,
                    BorderBrush = IcqPalette.BorderSoftBrush,
                    BorderThickness = new Thickness(1),
                    CornerRadius = new CornerRadius(2),
                    Background = System.Windows.Media.Brushes.White
                };
                var img = new WpfImage { Stretch = Stretch.UniformToFill };
                avBorder.Child = img;
                var capId = m.Id;
                WpfMediaCache.AttachAvatarAsync(img, capId, () => _tg.ResolveAvatarAsync(capId), 48, _theme.GetBitmap("ContactList/Avatars/no_avatar.png"));
                Grid.SetColumn(avBorder, 0);

                var stack = new StackPanel { Margin = new Thickness(4, 0, 6, 0), VerticalAlignment = VerticalAlignment.Center };
                stack.Children.Add(new TextBlock { Text = m.Name, FontFamily = IcqPalette.IcqFont, FontSize = 11, FontWeight = FontWeights.Bold, Foreground = IcqPalette.DarkTextBrush, TextTrimming = TextTrimming.CharacterEllipsis });
                stack.Children.Add(new TextBlock
                {
                    Text = !string.IsNullOrEmpty(m.Username) ? $"@{m.Username} • {m.Status}" : m.Status,
                    FontFamily = IcqPalette.IcqFont,
                    FontSize = 9.5,
                    Foreground = IcqPalette.MutedTextBrush
                });
                Grid.SetColumn(stack, 1);

                var dmBtn = new IcqButton(_theme, "small") { Content = "Написать", Height = 20, FontSize = 9.5, VerticalAlignment = VerticalAlignment.Center };
                var capturedMember = m;
                dmBtn.Click += (_, _) =>
                {
                    OpenDirectChatRequested?.Invoke(new DialogDto(
                        capturedMember.Id, "user", capturedMember.Name, capturedMember.Username, "",
                        capturedMember.Status, capturedMember.LastSeen, false, false, 0, 0, false,
                        false, false, false, false, null, true, capturedMember.Id, null, null, ["all", "personal"]
                    ));
                    Close();
                };
                Grid.SetColumn(dmBtn, 2);

                row.Children.Add(avBorder);
                row.Children.Add(stack);
                row.Children.Add(dmBtn);
                _membersStack.Children.Add(row);
            }
        }
        catch (Exception ex)
        {
            _subText.Text = ex.Message;
        }
    }
}

/// <summary>
/// Clean ICQ dialog for selecting a target chat/contact to forward a message to.
/// </summary>
public sealed class ForwardTargetWindow : Window
{
    public DialogDto? SelectedTarget { get; private set; }

    public ForwardTargetWindow(BoxelyEngine theme, IReadOnlyList<DialogDto> dialogs, Window owner)
    {
        Owner = owner;
        Width = 310;
        Height = 420;
        WindowStyle = WindowStyle.None;
        AllowsTransparency = true;
        Background = System.Windows.Media.Brushes.Transparent;
        WindowStartupLocation = WindowStartupLocation.CenterOwner;

        var root = new Grid();
        root.RowDefinitions.Add(new RowDefinition { Height = new GridLength(50) });
        root.RowDefinitions.Add(new RowDefinition { Height = new GridLength(1, GridUnitType.Star) });

        var topBar = new Grid { Height = 50, Background = System.Windows.Media.Brushes.Transparent };
        topBar.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
        topBar.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
        topBar.MouseLeftButtonDown += (_, e) => { if (e.ChangedButton == MouseButton.Left) try { DragMove(); } catch { } };
        topBar.Children.Add(new TextBlock
        {
            Text = "Переслать сообщение",
            FontFamily = IcqPalette.IcqFont,
            FontSize = 12.5,
            FontWeight = FontWeights.Bold,
            Foreground = System.Windows.Media.Brushes.White,
            Margin = new Thickness(14, 11, 8, 0),
            VerticalAlignment = VerticalAlignment.Top
        });
        var cls = IcqCaptionButtonFactory.Create(theme, "close", "Отмена", (_, _) => { DialogResult = false; });
        cls.Margin = new Thickness(0, 10, 8, 0);
        cls.VerticalAlignment = VerticalAlignment.Top;
        Grid.SetColumn(cls, 1);
        topBar.Children.Add(cls);
        Grid.SetRow(topBar, 0);
        root.Children.Add(topBar);

        var body = new Grid { Margin = new Thickness(10, 4, 10, 10) };
        body.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto });
        body.RowDefinitions.Add(new RowDefinition { Height = new GridLength(1, GridUnitType.Star) });
        body.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto });

        var search = new WpfTextBox { Height = 24, Margin = new Thickness(0, 0, 0, 6), FontSize = 11, Padding = new Thickness(6, 3, 6, 2), BorderBrush = IcqPalette.BorderSoftBrush, BorderThickness = new Thickness(1) };
        Grid.SetRow(search, 0);
        body.Children.Add(search);

        var list = new WpfListBox { BorderBrush = IcqPalette.BorderSoftBrush, BorderThickness = new Thickness(1), DisplayMemberPath = "Title", FontFamily = IcqPalette.IcqFont, FontSize = 11.5 };
        list.ItemsSource = dialogs;
        list.MouseDoubleClick += (_, _) =>
        {
            if (list.SelectedItem is DialogDto d) { SelectedTarget = d; DialogResult = true; }
        };
        search.TextChanged += (_, _) =>
        {
            var q = search.Text.Trim();
            list.ItemsSource = string.IsNullOrEmpty(q)
                ? dialogs
                : dialogs.Where(d => d.Title.Contains(q, StringComparison.OrdinalIgnoreCase)).ToList();
        };
        Grid.SetRow(list, 1);
        body.Children.Add(list);

        var btns = new StackPanel { Orientation = System.Windows.Controls.Orientation.Horizontal, HorizontalAlignment = System.Windows.HorizontalAlignment.Right, Margin = new Thickness(0, 8, 0, 0) };
        var ok = new IcqButton(theme) { Content = "Переслать", Margin = new Thickness(0, 0, 6, 0) };
        ok.Click += (_, _) => { if (list.SelectedItem is DialogDto d) { SelectedTarget = d; DialogResult = true; } };
        var cancel = new IcqButton(theme) { Content = "Отмена" };
        cancel.Click += (_, _) => { DialogResult = false; };
        btns.Children.Add(ok);
        btns.Children.Add(cancel);
        Grid.SetRow(btns, 2);
        body.Children.Add(btns);

        Grid.SetRow(body, 1);
        root.Children.Add(body);

        Content = new IcqWindowFrameDecorator { Theme = theme, ChromeKind = IcqChromeKind.StandardWindow, Child = root };
    }
}
