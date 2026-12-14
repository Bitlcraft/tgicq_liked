using System.Diagnostics;
using System.IO;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Documents;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using System.Windows.Threading;
using ICQ6Telegram.BoxelyRuntime;
using ICQ6Telegram.Config;
using ICQ6Telegram.Telegram;
using MediaColor = System.Windows.Media.Color;
using WpfButton = System.Windows.Controls.Button;
using WpfCheckBox = System.Windows.Controls.CheckBox;
using WpfContextMenu = System.Windows.Controls.ContextMenu;
using WpfImage = System.Windows.Controls.Image;
using WpfMenuItem = System.Windows.Controls.MenuItem;
using WpfTextBox = System.Windows.Controls.TextBox;

namespace ICQ6Telegram.Desktop;

/// <summary>
/// Pure native WPF ICQ 6 MsgSessionDlg window built directly on Boxely MsgSessionDlg.box/.style.box.
/// Features pixel-aligned window-topimg + window-mainimg seams, multi-tab sessions, detach,
/// unread read_inbox_max_id scroll anchor, incremental viewport read tracking,
/// pure WPF .tgs/.webp stickers, and clean Kolobok vs Telegram emoji separation.
/// </summary>
public sealed class MsgSessionWindow : Window
{
    public sealed class TabSession
    {
        public required DialogDto Dialog { get; set; }
        public int? TopicId { get; set; }
        public List<MessageDto> Messages { get; set; } = [];
        public MessageDto? PinnedMessage { get; set; }
        public int ReadInboxMaxId { get; set; }
        public int TopMessageId { get; set; }
        public bool HasMoreOlder { get; set; }
        public bool HasMoreNewer { get; set; }
        public bool AnchoredAtUnread { get; set; }
        public string? TypingText { get; set; }
        public MessageDto? ReplyTo { get; set; }
        public MessageDto? Editing { get; set; }
        public string Draft { get; set; } = "";
        public int UnreadInTab { get; set; }
        public bool IsLoadingOlder { get; set; }
        public bool IsLoadingNewer { get; set; }
    }

    private readonly BoxelyEngine _theme;
    private readonly AppPaths _paths;
    private readonly AppSettings _settings;
    private readonly ITelegramService _tg;

    private readonly IcqWindowFrameDecorator _frame;
    private readonly TextBlock _windowTitleText;
    private readonly StackPanel _tabsPanel;

    // Peer header / toolbar
    private readonly WpfImage _peerAvatarImg;
    private readonly TextBlock _peerTitleText;
    private readonly TextBlock _peerSubText;
    private readonly WpfButton _muteToggleBtn;
    private readonly WpfButton _callAudioBtn;
    private readonly WpfButton _callVideoBtn;
    private readonly WpfButton _attachBtn;
    private readonly WpfButton _searchChatBtn;
    private readonly WpfButton _joinChatBtn;
    private readonly WpfButton _membersInfoBtn;
    private readonly Border _pinnedBar;
    private readonly TextBlock _pinnedBarText;
    private readonly WrapPanel _forumTopicsPanel;
    private readonly Border _chatSearchBar;
    private readonly WpfTextBox _chatSearchBox;

    // History viewport
    private readonly ScrollViewer _historyScroll;
    private readonly StackPanel _messagesStack;
    private readonly Border _jumpBottomBtn;
    private Border? _unreadDividerElement;
    private readonly Dictionary<int, FrameworkElement> _msgElements = new();
    private readonly HashSet<string> _downloadingMediaKeys = [];
    private Func<IReadOnlyList<DialogDto>>? _dialogsProvider;

    // Feature Drawer (Stickers / GIFs / Koloboks)
    private readonly Border _drawerPanel;
    private readonly WrapPanel _drawerHeaderTabs;
    private readonly ScrollViewer _drawerGridScroll;
    private readonly WrapPanel _drawerGrid;
    private string _activeDrawer = "none"; // none | stickers | gifs | koloboks
    private string? _activeStickerSetId;

    // Reply & Composer
    private readonly Border _replyBanner;
    private readonly TextBlock _replyBannerText;
    private readonly WrapPanel _replyKeyboardPanel;
    private readonly WpfTextBox _composerBox;
    private readonly IcqButton _sendBtn;
    private readonly IcqButton _voiceRecordBtn;
    private readonly IcqButton _voiceCancelBtn;
    private readonly TextBlock _typingIndicatorText;

    private readonly List<TabSession> _tabs = [];
    private TabSession? _activeTab;
    private readonly DispatcherTimer _readProgressTimer;
    private readonly MediaPlayer _audioPlayer = new();
    private readonly VoiceRecorderService _voiceRecorder = new();
    private readonly AudioPlaybackEngine _voicePlayback = new();
    private string _playingAudioPath = "";
    private bool _suppressAutoScrollLoad;

    public string? ActiveChatId => _activeTab?.Dialog.Id;
    public IReadOnlyList<string> OpenChatIds => _tabs.Select(t => t.Dialog.Id).ToList();
    internal int RenderedMessageElementCountForTest => _messagesStack.Children.Count;

    public event Action<string, bool>? CallRequested;
    public event Action<DialogDto>? DetachTabRequested;
    public event Action<DialogDto>? OpenDirectChatRequested;
    public event Action<string, int>? ChatReadLocally;
    public event Action? JoinedChatRequested;

    public void SetDialogsProvider(Func<IReadOnlyList<DialogDto>> provider) => _dialogsProvider = provider;

    public void ApplyLiveSettings()
    {
        _composerBox.FontFamily = new System.Windows.Media.FontFamily(_settings.FontFamily);
        _composerBox.FontSize = Math.Max(11, _settings.FontSize);
    }

    public MsgSessionWindow(BoxelyEngine theme, AppPaths paths, AppSettings settings, ITelegramService tg)
    {
        _theme = theme;
        _paths = paths;
        _settings = settings;
        _tg = tg;

        var spec = theme.WindowSpecs.GetValueOrDefault("MsgSessionDlg")
            ?? new BoxelyWindowSpec("MsgSessionDlg", 640, 580, 532, 555, 50, 15, 10, 55, 18);

        Width = Math.Max(620, spec.Width);
        Height = Math.Max(580, spec.Height);
        MinWidth = 480;
        MinHeight = 440;
        WindowStyle = WindowStyle.None;
        AllowsTransparency = true;
        Background = System.Windows.Media.Brushes.Transparent;
        ResizeMode = ResizeMode.CanResize;
        WindowStartupLocation = WindowStartupLocation.CenterScreen;

        var icoPath = theme.ResolveImagePath("Common/IcqIcons/WindowsIcons/icq6.ico");
        if (File.Exists(icoPath))
            try { Icon = new BitmapImage(new Uri(icoPath)); } catch { }

        var root = new Grid();
        root.RowDefinitions.Add(new RowDefinition { Height = new GridLength(50) }); // Exact window-topimg.png 50px bar
        root.RowDefinitions.Add(new RowDefinition { Height = new GridLength(1, GridUnitType.Star) });

        // ---- Top Title Bar (Inside window-topimg.png 50px) ----
        var topBar = new Grid { Height = 50, Background = System.Windows.Media.Brushes.Transparent };
        topBar.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
        topBar.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
        topBar.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
        topBar.MouseLeftButtonDown += (_, e) =>
        {
            if (e.ClickCount == 2) ToggleMaximize();
            else if (e.ChangedButton == MouseButton.Left)
                try { DragMove(); } catch { }
        };

        var titleIcon = new WpfImage
        {
            Source = theme.GetBitmap("Common/IcqIcons/WindowsIcons/win-icon-message.png")
                     ?? theme.GetBitmap("Common/IcqIcons/WindowsIcons/win-icon-default.png"),
            Width = 18,
            Height = 18,
            Stretch = Stretch.Uniform,
            Margin = new Thickness(11, 10, 8, 0),
            VerticalAlignment = VerticalAlignment.Top
        };
        Grid.SetColumn(titleIcon, 0);

        _windowTitleText = new TextBlock
        {
            Text = theme.T("MsgSessionDlg.title", "Сообщение"),
            FontFamily = new System.Windows.Media.FontFamily("Tahoma"),
            FontSize = 13,
            FontWeight = FontWeights.Bold,
            Foreground = System.Windows.Media.Brushes.White,
            Margin = new Thickness(0, 11, 8, 0),
            VerticalAlignment = VerticalAlignment.Top,
            TextTrimming = TextTrimming.CharacterEllipsis
        };
        Grid.SetColumn(_windowTitleText, 1);

        var capControls = new StackPanel
        {
            Orientation = System.Windows.Controls.Orientation.Horizontal,
            Margin = new Thickness(0, 10, 8, 0),
            VerticalAlignment = VerticalAlignment.Top
        };
        capControls.Children.Add(IcqCaptionButtonFactory.Create(theme, "min", "Свернуть", (_, _) => WindowState = WindowState.Minimized));
        capControls.Children.Add(IcqCaptionButtonFactory.Create(theme, "maxmize", "Развернуть", (_, _) => ToggleMaximize()));
        capControls.Children.Add(IcqCaptionButtonFactory.Create(theme, "close", "Закрыть", (_, _) => Hide()));
        Grid.SetColumn(capControls, 2);

        topBar.Children.Add(titleIcon);
        topBar.Children.Add(_windowTitleText);
        topBar.Children.Add(capControls);
        Grid.SetRow(topBar, 0);
        root.Children.Add(topBar);

        // ---- Body Area ----
        var bodyGrid = new Grid { Margin = new Thickness(8, 2, 8, 6) };
        bodyGrid.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto }); // Session Tabs
        bodyGrid.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto }); // Peer + Comm Toolbar
        bodyGrid.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto }); // Forum / Pinned / Search bars
        bodyGrid.RowDefinitions.Add(new RowDefinition { Height = new GridLength(1, GridUnitType.Star) }); // History box
        bodyGrid.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto }); // Sticker/Emoji Drawer
        bodyGrid.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto }); // Reply banner + Composer + Footer
        Grid.SetRow(bodyGrid, 1);
        root.Children.Add(bodyGrid);

        // 1) Multi-session Tabs
        var tabRow = new Grid { Margin = new Thickness(0, 0, 0, 3) };
        tabRow.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
        tabRow.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });

        var tabScroll = new ScrollViewer
        {
            HorizontalScrollBarVisibility = ScrollBarVisibility.Auto,
            VerticalScrollBarVisibility = ScrollBarVisibility.Disabled
        };
        _tabsPanel = new StackPanel { Orientation = System.Windows.Controls.Orientation.Horizontal };
        tabScroll.Content = _tabsPanel;
        Grid.SetColumn(tabScroll, 0);

        var detachBtn = CreateToolbarIconButton("IcqMessageDlg/Toolbar/detach.png", "Вынести вкладку в отдельное окно", (_, _) =>
        {
            if (_activeTab is not null) DetachTabRequested?.Invoke(_activeTab.Dialog);
        });
        detachBtn.Margin = new Thickness(4, 2, 0, 0);
        Grid.SetColumn(detachBtn, 1);

        tabRow.Children.Add(tabScroll);
        tabRow.Children.Add(detachBtn);
        Grid.SetRow(tabRow, 0);
        bodyGrid.Children.Add(tabRow);

        // 2) Peer Card & Action Toolbar
        var headerBar = new Border
        {
            Background = new LinearGradientBrush(MediaColor.FromRgb(0xF0, 0xFF, 0xF5), MediaColor.FromRgb(0xDC, 0xF2, 0xE7), 90),
            BorderBrush = IcqPalette.BorderSoftBrush,
            BorderThickness = new Thickness(1),
            CornerRadius = new CornerRadius(3),
            Padding = new Thickness(6, 4, 6, 4),
            Margin = new Thickness(0, 0, 0, 4)
        };
        var peerGrid = new Grid();
        peerGrid.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(40) });
        peerGrid.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
        peerGrid.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });

        var peerAvFrame = new Border
        {
            Width = 34,
            Height = 34,
            BorderBrush = IcqPalette.FreezeBrush(MediaColor.FromRgb(0x41, 0xA3, 0xB4)),
            BorderThickness = new Thickness(1),
            CornerRadius = new CornerRadius(2),
            Background = System.Windows.Media.Brushes.White,
            Cursor = System.Windows.Input.Cursors.Hand,
            ToolTip = "Открыть профиль / участников чата"
        };
        _peerAvatarImg = new WpfImage { Stretch = Stretch.UniformToFill, Source = theme.GetBitmap("ContactList/Avatars/no_avatar.png") };
        peerAvFrame.Child = _peerAvatarImg;
        peerAvFrame.MouseLeftButtonUp += async (_, _) => await OpenCurrentChatInfoAsync();
        Grid.SetColumn(peerAvFrame, 0);

        var peerInfo = new StackPanel
        {
            VerticalAlignment = VerticalAlignment.Center,
            Margin = new Thickness(6, 0, 6, 0),
            Cursor = System.Windows.Input.Cursors.Hand,
            ToolTip = "Открыть информацию о чате и участниках"
        };
        peerInfo.MouseLeftButtonUp += async (_, _) => await OpenCurrentChatInfoAsync();
        _peerTitleText = new TextBlock
        {
            FontFamily = new System.Windows.Media.FontFamily("Tahoma"),
            FontSize = 12,
            FontWeight = FontWeights.Bold,
            Foreground = IcqPalette.TealTextBrush,
            TextTrimming = TextTrimming.CharacterEllipsis
        };
        _peerSubText = new TextBlock
        {
            FontFamily = new System.Windows.Media.FontFamily("Tahoma"),
            FontSize = 10,
            Foreground = IcqPalette.MutedTextBrush,
            TextTrimming = TextTrimming.CharacterEllipsis
        };
        peerInfo.Children.Add(_peerTitleText);
        peerInfo.Children.Add(_peerSubText);
        Grid.SetColumn(peerInfo, 1);

        var toolbarStack = new StackPanel { Orientation = System.Windows.Controls.Orientation.Horizontal, VerticalAlignment = VerticalAlignment.Center };
        _callAudioBtn = CreateCommButton("Common/IcqIcons/MessageWindowToolbar/pc2pc-big.png", "Аудиозвонок", (_, _) =>
        {
            if (_activeTab is not null) CallRequested?.Invoke(_activeTab.Dialog.Id, false);
        });
        _callVideoBtn = CreateCommButton("Common/IcqIcons/MessageWindowToolbar/pc2video-big.png", "Видеозвонок", (_, _) =>
        {
            if (_activeTab is not null) CallRequested?.Invoke(_activeTab.Dialog.Id, true);
        });
        _attachBtn = CreateCommButton("Common/IcqIcons/MessageWindowToolbar/file-transfer-big.png", "Отправить файл / фото", async (_, _) => await SendFileDialogAsync());
        _searchChatBtn = new IcqButton(theme, "small") { Content = "Поиск", Height = 24, Margin = new Thickness(2, 0, 2, 0), FontSize = 10 };
        _searchChatBtn.Click += (_, _) =>
        {
            if (_chatSearchBar is null) return;
            _chatSearchBar.Visibility = _chatSearchBar.Visibility == Visibility.Visible ? Visibility.Collapsed : Visibility.Visible;
            if (_chatSearchBar.Visibility == Visibility.Visible) _chatSearchBox?.Focus();
        };
        _membersInfoBtn = new IcqButton(theme, "small")
        {
            Content = "Инфо",
            Height = 24,
            Margin = new Thickness(2, 0, 2, 0),
            FontSize = 10,
            ToolTip = "Просмотр участников и информации о чате"
        };
        _membersInfoBtn.Click += async (_, _) => await OpenCurrentChatInfoAsync();
        _joinChatBtn = new IcqButton(theme, "main")
        {
            Content = "+ Вступить",
            Height = 24,
            Margin = new Thickness(2, 0, 2, 0),
            FontSize = 10,
            Visibility = Visibility.Collapsed,
            ToolTip = "Подписаться на канал или вступить в группу"
        };
        _joinChatBtn.Click += async (_, _) =>
        {
            if (_activeTab is null) return;
            try
            {
                await _tg.JoinChatAsync(_activeTab.Dialog.Id);
                _joinChatBtn.Visibility = Visibility.Collapsed;
                JoinedChatRequested?.Invoke();
            }
            catch (Exception ex)
            {
                System.Windows.MessageBox.Show(this, ex.Message, "ICQ 6", MessageBoxButton.OK, MessageBoxImage.Warning);
            }
        };
        _muteToggleBtn = new IcqButton(theme, "small") { Content = "Звук", Height = 24, Margin = new Thickness(2, 0, 0, 0), FontSize = 10 };
        _muteToggleBtn.Click += async (_, _) => await ToggleCurrentChatMuteAsync();

        toolbarStack.Children.Add(_callAudioBtn);
        toolbarStack.Children.Add(_callVideoBtn);
        toolbarStack.Children.Add(_attachBtn);
        toolbarStack.Children.Add(_searchChatBtn);
        toolbarStack.Children.Add(_joinChatBtn);
        toolbarStack.Children.Add(_membersInfoBtn);
        toolbarStack.Children.Add(_muteToggleBtn);
        Grid.SetColumn(toolbarStack, 2);

        peerGrid.Children.Add(peerAvFrame);
        peerGrid.Children.Add(peerInfo);
        peerGrid.Children.Add(toolbarStack);
        headerBar.Child = peerGrid;
        Grid.SetRow(headerBar, 1);
        bodyGrid.Children.Add(headerBar);

        // 3) Optional Forum / Pinned / Search bars
        var subBars = new StackPanel();
        _forumTopicsPanel = new WrapPanel { Visibility = Visibility.Collapsed, Margin = new Thickness(0, 0, 0, 3) };
        subBars.Children.Add(_forumTopicsPanel);

        _pinnedBar = new Border
        {
            Visibility = Visibility.Collapsed,
            Background = IcqPalette.FreezeBrush(MediaColor.FromRgb(0xE8, 0xF7, 0xEC)),
            BorderBrush = IcqPalette.BorderSoftBrush,
            BorderThickness = new Thickness(1),
            CornerRadius = new CornerRadius(2),
            Padding = new Thickness(6, 3, 6, 3),
            Margin = new Thickness(0, 0, 0, 3),
            Cursor = System.Windows.Input.Cursors.Hand
        };
        _pinnedBarText = new TextBlock
        {
            FontFamily = new System.Windows.Media.FontFamily("Tahoma"),
            FontSize = 10.5,
            Foreground = IcqPalette.TealTextBrush,
            TextTrimming = TextTrimming.CharacterEllipsis
        };
        _pinnedBar.Child = _pinnedBarText;
        _pinnedBar.MouseLeftButtonUp += (_, _) =>
        {
            if (_activeTab?.PinnedMessage is { } pm && _msgElements.TryGetValue(pm.Id, out var el))
                el.BringIntoView();
        };
        subBars.Children.Add(_pinnedBar);

        _chatSearchBar = new Border
        {
            Visibility = Visibility.Collapsed,
            Background = System.Windows.Media.Brushes.White,
            BorderBrush = IcqPalette.BorderSoftBrush,
            BorderThickness = new Thickness(1),
            Padding = new Thickness(4, 2, 4, 2),
            Margin = new Thickness(0, 0, 0, 3)
        };
        var csGrid = new Grid();
        csGrid.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
        csGrid.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
        _chatSearchBox = new WpfTextBox { BorderThickness = new Thickness(0), Height = 20, FontSize = 11 };
        _chatSearchBox.KeyDown += async (_, e) => { if (e.Key == Key.Enter) await SearchInCurrentChatAsync(); };
        var csBtn = new IcqButton(theme, "small") { Content = "Искать", Height = 20, FontSize = 10 };
        csBtn.Click += async (_, _) => await SearchInCurrentChatAsync();
        Grid.SetColumn(_chatSearchBox, 0);
        Grid.SetColumn(csBtn, 1);
        csGrid.Children.Add(_chatSearchBox);
        csGrid.Children.Add(csBtn);
        _chatSearchBar.Child = csGrid;
        subBars.Children.Add(_chatSearchBar);

        Grid.SetRow(subBars, 2);
        bodyGrid.Children.Add(subBars);

        // 4) History Area framed cleanly with authentic preview-flip.png (150x60 9-slice)
        var historyHost = new Grid { Margin = new Thickness(0, 0, 0, 4) };
        var historyFrame = new BoxelyBorderDecorator
        {
            Image = theme.GetBitmap("History/preview-flip.png"),
            Slice = new BoxelySlice(5, 5, 5, 5),
            InnerPadding = new Thickness(5)
        };
        _historyScroll = new ScrollViewer
        {
            VerticalScrollBarVisibility = ScrollBarVisibility.Auto,
            HorizontalScrollBarVisibility = ScrollBarVisibility.Disabled,
            Background = System.Windows.Media.Brushes.White,
            CanContentScroll = false
        };
        _messagesStack = new StackPanel { Margin = new Thickness(4, 4, 6, 36) };
        _historyScroll.Content = _messagesStack;
        _historyScroll.ScrollChanged += async (_, e) => await OnHistoryScrolledAsync(e);
        historyFrame.Child = _historyScroll;
        historyHost.Children.Add(historyFrame);

        _jumpBottomBtn = new Border
        {
            Visibility = Visibility.Collapsed,
            Background = IcqPalette.FreezeBrush(MediaColor.FromRgb(0xD8, 0xF5, 0xDB)),
            BorderBrush = IcqPalette.FreezeBrush(IcqPalette.BlueFrame),
            BorderThickness = new Thickness(1),
            CornerRadius = new CornerRadius(10),
            Padding = new Thickness(10, 4, 10, 4),
            HorizontalAlignment = System.Windows.HorizontalAlignment.Right,
            VerticalAlignment = VerticalAlignment.Bottom,
            Margin = new Thickness(0, 0, 22, 10),
            Cursor = System.Windows.Input.Cursors.Hand,
            Child = new TextBlock
            {
                Text = "К последним сообщениям ↓",
                FontFamily = new System.Windows.Media.FontFamily("Tahoma"),
                FontSize = 10.5,
                FontWeight = FontWeights.Bold,
                Foreground = IcqPalette.TealTextBrush
            }
        };
        _jumpBottomBtn.MouseLeftButtonUp += async (_, _) => await JumpToBottomAsync();
        historyHost.Children.Add(_jumpBottomBtn);

        Grid.SetRow(historyHost, 3);
        bodyGrid.Children.Add(historyHost);

        // 5) Feature Drawer (Telegram Stickers / Saved GIFs / Classic ICQ Koloboks)
        _drawerPanel = new Border
        {
            Visibility = Visibility.Collapsed,
            Height = 168,
            Background = System.Windows.Media.Brushes.White,
            BorderBrush = IcqPalette.BorderSoftBrush,
            BorderThickness = new Thickness(1),
            CornerRadius = new CornerRadius(3),
            Margin = new Thickness(0, 0, 0, 4),
            Padding = new Thickness(4)
        };
        var drawerGrid = new Grid();
        drawerGrid.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto });
        drawerGrid.RowDefinitions.Add(new RowDefinition { Height = new GridLength(1, GridUnitType.Star) });

        _drawerHeaderTabs = new WrapPanel { Margin = new Thickness(0, 0, 0, 4) };
        Grid.SetRow(_drawerHeaderTabs, 0);
        drawerGrid.Children.Add(_drawerHeaderTabs);

        _drawerGridScroll = new ScrollViewer { VerticalScrollBarVisibility = ScrollBarVisibility.Auto };
        _drawerGrid = new WrapPanel();
        _drawerGridScroll.Content = _drawerGrid;
        Grid.SetRow(_drawerGridScroll, 1);
        drawerGrid.Children.Add(_drawerGridScroll);

        _drawerPanel.Child = drawerGrid;
        Grid.SetRow(_drawerPanel, 4);
        bodyGrid.Children.Add(_drawerPanel);

        // 6) Composer Area + Feature Strip + Crisp 23px ICQ "Отправить" Button
        var bottomStack = new StackPanel();

        // Typing indicator + Feature selector strip
        var featureRow = new Grid { Margin = new Thickness(0, 0, 0, 3) };
        featureRow.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
        featureRow.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });

        var featBtns = new StackPanel { Orientation = System.Windows.Controls.Orientation.Horizontal };
        var bStickers = CreateFeatureTabButton("Стикеры", "IcqMessageDlg/icon-teaser.png", async () => await ToggleDrawerAsync("stickers"));
        var bGifs = CreateFeatureTabButton("GIF", null, async () => await ToggleDrawerAsync("gifs"));
        var bKoloboks = CreateFeatureTabButton("Колобки ICQ", "Common/IcqIcons/SpecificIcons/MessageDlg/icon-smiley.png", async () => await ToggleDrawerAsync("koloboks"));
        featBtns.Children.Add(bStickers);
        featBtns.Children.Add(bGifs);
        featBtns.Children.Add(bKoloboks);
        Grid.SetColumn(featBtns, 0);

        _typingIndicatorText = new TextBlock
        {
            FontFamily = new System.Windows.Media.FontFamily("Tahoma"),
            FontSize = 10,
            FontStyle = FontStyles.Italic,
            Foreground = IcqPalette.TealTextBrush,
            HorizontalAlignment = System.Windows.HorizontalAlignment.Right,
            VerticalAlignment = VerticalAlignment.Center
        };
        Grid.SetColumn(_typingIndicatorText, 1);

        featureRow.Children.Add(featBtns);
        featureRow.Children.Add(_typingIndicatorText);
        bottomStack.Children.Add(featureRow);

        // Reply / Edit Strip
        _replyBanner = new Border
        {
            Visibility = Visibility.Collapsed,
            Background = IcqPalette.CardBgBrush,
            BorderBrush = IcqPalette.BorderSoftBrush,
            BorderThickness = new Thickness(1),
            Padding = new Thickness(6, 3, 6, 3),
            Margin = new Thickness(0, 0, 0, 3)
        };
        var rbGrid = new Grid();
        rbGrid.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
        rbGrid.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
        _replyBannerText = new TextBlock { FontFamily = new System.Windows.Media.FontFamily("Tahoma"), FontSize = 10.5, Foreground = IcqPalette.TealTextBrush, TextTrimming = TextTrimming.CharacterEllipsis };
        var rbClose = new WpfButton { Content = "x", Width = 18, Height = 18, BorderThickness = new Thickness(0), Background = System.Windows.Media.Brushes.Transparent, Cursor = System.Windows.Input.Cursors.Hand };
        rbClose.Click += (_, _) => ClearReplyAndEdit();
        Grid.SetColumn(_replyBannerText, 0);
        Grid.SetColumn(rbClose, 1);
        rbGrid.Children.Add(_replyBannerText);
        rbGrid.Children.Add(rbClose);
        _replyBanner.Child = rbGrid;
        bottomStack.Children.Add(_replyBanner);

        _replyKeyboardPanel = new WrapPanel
        {
            Visibility = Visibility.Collapsed,
            Margin = new Thickness(0, 0, 0, 4)
        };
        bottomStack.Children.Add(_replyKeyboardPanel);

        // Input Box + "Отправить" Button Row
        var compGrid = new Grid();
        compGrid.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
        compGrid.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });

        var inputFrame = new BoxelyBorderDecorator
        {
            Image = theme.GetBitmap("ContactList/cl-border-frame.png"),
            Slice = new BoxelySlice(5, 5, 5, 5),
            InnerPadding = new Thickness(5)
        };
        _composerBox = new WpfTextBox
        {
            Height = 52,
            AcceptsReturn = false,
            TextWrapping = TextWrapping.Wrap,
            VerticalScrollBarVisibility = ScrollBarVisibility.Auto,
            BorderThickness = new Thickness(0),
            Background = System.Windows.Media.Brushes.White,
            FontFamily = new System.Windows.Media.FontFamily(_settings.FontFamily),
            FontSize = Math.Max(11, _settings.FontSize),
            Foreground = IcqPalette.DarkTextBrush
        };
        _composerBox.PreviewKeyDown += async (_, e) => await OnComposerKeyDownAsync(e);
        _composerBox.TextChanged += (_, _) =>
        {
            if (_activeTab is not null) _activeTab.Draft = _composerBox.Text;
        };
        inputFrame.Child = _composerBox;
        Grid.SetColumn(inputFrame, 0);

        // Authentic Voice Recording button (right above "Отправить") + fixed-23px main-button.png "Отправить"
        var sendCol = new StackPanel
        {
            VerticalAlignment = VerticalAlignment.Bottom,
            Margin = new Thickness(8, 0, 0, 1)
        };
        var voiceRow = new StackPanel
        {
            Orientation = System.Windows.Controls.Orientation.Horizontal,
            Margin = new Thickness(0, 0, 0, 5),
            HorizontalAlignment = System.Windows.HorizontalAlignment.Right
        };
        _voiceRecordBtn = new IcqButton(theme, "small")
        {
            Content = "🎙 Голос",
            MinWidth = 82,
            Height = 23,
            FontSize = 10,
            ToolTip = "Нажмите для записи голосового сообщения, ещё раз — отправить"
        };
        _voiceRecordBtn.Click += async (_, _) => await ToggleVoiceRecordingAsync();
        _voiceCancelBtn = new IcqButton(theme, "small")
        {
            Content = "✕",
            Width = 23,
            Height = 23,
            FontSize = 10,
            Margin = new Thickness(3, 0, 0, 0),
            Visibility = Visibility.Collapsed,
            ToolTip = "Отменить запись голосового сообщения"
        };
        _voiceCancelBtn.Click += (_, _) => CancelVoiceRecording();
        voiceRow.Children.Add(_voiceRecordBtn);
        voiceRow.Children.Add(_voiceCancelBtn);

        _sendBtn = new IcqButton(theme, "main")
        {
            Content = theme.T("MsgSessionPanel.Send", "Отправить"),
            MinWidth = 82,
            Height = 23
        };
        _sendBtn.Click += async (_, _) => await SendCurrentTextAsync();
        sendCol.Children.Add(voiceRow);
        sendCol.Children.Add(_sendBtn);
        Grid.SetColumn(sendCol, 1);

        _voiceRecorder.DurationChanged += d =>
        {
            try
            {
                Dispatcher.BeginInvoke(() =>
                {
                    if (_voiceRecorder.IsRecording)
                        _voiceRecordBtn.Content = $"⏹ {(int)d.TotalMinutes}:{d.Seconds:D2}";
                });
            }
            catch { }
        };
        Closed += (_, _) =>
        {
            _voiceRecorder.Dispose();
            _voicePlayback.Dispose();
        };

        compGrid.Children.Add(inputFrame);
        compGrid.Children.Add(sendCol);
        bottomStack.Children.Add(compGrid);

        Grid.SetRow(bottomStack, 5);
        bodyGrid.Children.Add(bottomStack);

        _frame = new IcqWindowFrameDecorator
        {
            Theme = theme,
            ChromeKind = IcqChromeKind.StandardWindow,
            Child = root
        };
        Content = _frame;

        Activated += (_, _) =>
        {
            _frame.IsWindowActive = true;
            _frame.InvalidateVisual();
            ScheduleReadProgressCheck();
        };
        Deactivated += (_, _) => { _frame.IsWindowActive = false; _frame.InvalidateVisual(); };
        Win32WindowHelper.AttachResizeBehavior(this, 8);

        _readProgressTimer = new DispatcherTimer { Interval = TimeSpan.FromMilliseconds(550) };
        _readProgressTimer.Tick += async (_, _) =>
        {
            _readProgressTimer.Stop();
            await CheckVisibleReadProgressAsync();
        };
    }

    private WpfButton CreateToolbarIconButton(string rel, string tip, RoutedEventHandler onClick)
    {
        var bmp = _theme.GetBitmap(rel);
        var b = new WpfButton
        {
            Width = 22,
            Height = 22,
            Background = System.Windows.Media.Brushes.Transparent,
            BorderThickness = new Thickness(0),
            ToolTip = tip,
            Cursor = System.Windows.Input.Cursors.Hand,
            Content = bmp is null ? new TextBlock { Text = "+" } : new WpfImage { Source = bmp, Width = 16, Height = 16 }
        };
        b.Click += onClick;
        return b;
    }

    private WpfButton CreateCommButton(string rel, string tip, RoutedEventHandler onClick)
    {
        var btn = new IcqButton(_theme, "toolbar")
        {
            Width = 42,
            Height = 32,
            Padding = new Thickness(4),
            Margin = new Thickness(2, 0, 2, 0),
            ToolTip = tip,
            Content = new WpfImage { Source = _theme.GetBitmap(rel), Width = 22, Height = 22, Stretch = Stretch.Uniform }
        };
        btn.Click += onClick;
        return btn;
    }

    private WpfButton CreateFeatureTabButton(string label, string? iconRel, Func<Task> onClick)
    {
        var sp = new StackPanel { Orientation = System.Windows.Controls.Orientation.Horizontal };
        if (iconRel is not null && _theme.GetBitmap(iconRel) is { } bmp)
            sp.Children.Add(new WpfImage { Source = bmp, Width = 14, Height = 14, Margin = new Thickness(0, 0, 4, 0) });
        sp.Children.Add(new TextBlock { Text = label, FontFamily = new System.Windows.Media.FontFamily("Tahoma"), FontSize = 10.5 });

        var b = new IcqButton(_theme, "small")
        {
            Height = 22,
            Margin = new Thickness(0, 0, 4, 0),
            Padding = new Thickness(8, 0, 8, 0),
            Content = sp
        };
        b.Click += async (_, _) => await onClick();
        return b;
    }

    private void ToggleMaximize()
    {
        WindowState = WindowState == WindowState.Maximized ? WindowState.Normal : WindowState.Maximized;
    }

    // ---- Tab Management ----

    public async Task OpenChatAsync(DialogDto dialog)
    {
        var existing = _tabs.FirstOrDefault(t => t.Dialog.Id == dialog.Id);
        if (existing is null)
        {
            existing = new TabSession
            {
                Dialog = dialog,
                ReadInboxMaxId = dialog.ReadInboxMaxId,
                TopMessageId = dialog.TopMessageId
            };
            _tabs.Add(existing);
        }
        else
        {
            existing.Dialog = dialog;
        }

        await SelectTabAsync(existing, reloadMessages: existing.Messages.Count == 0);
        if (!IsVisible) Show();
        if (WindowState == WindowState.Minimized) WindowState = WindowState.Normal;
        Activate();
    }

    public async Task SelectTabAsync(TabSession tab, bool reloadMessages = false)
    {
        if (_activeTab is not null)
            _activeTab.Draft = _composerBox.Text;

        _activeTab = tab;
        tab.UnreadInTab = 0;

        _windowTitleText.Text = $"{tab.Dialog.Title} — {(_theme.T("MsgSessionDlg.title", "Сообщение"))}";
        _peerTitleText.Text = tab.Dialog.Title;
        _peerSubText.Text = FormatPeerSubtitle(tab.Dialog, tab.TypingText);
        var noAv = _theme.GetBitmap("ContactList/Avatars/no_avatar.png");
        var peerIdCapture = tab.Dialog.Id;
        WpfMediaCache.AttachAvatarAsync(_peerAvatarImg, peerIdCapture, () => _tg.ResolveAvatarAsync(peerIdCapture), 64, noAv, () => _activeTab?.Dialog.Id == peerIdCapture);

        bool canCall = tab.Dialog.Kind == "user";
        _callAudioBtn.Visibility = canCall ? Visibility.Visible : Visibility.Collapsed;
        _callVideoBtn.Visibility = canCall ? Visibility.Visible : Visibility.Collapsed;
        _membersInfoBtn.Content = tab.Dialog.Kind is "group" or "supergroup" or "forum" or "channel" ? "Участники" : "Инфо";
        var subscribedList = _dialogsProvider?.Invoke();
        bool isUnsubscribed = tab.Dialog.Kind is "channel" or "group" or "supergroup" or "forum"
            && subscribedList is { Count: > 0 }
            && subscribedList.All(x => x.Id != tab.Dialog.Id);
        _joinChatBtn.Visibility = isUnsubscribed ? Visibility.Visible : Visibility.Collapsed;
        _muteToggleBtn.Content = tab.Dialog.Muted ? "Без звука" : "Звук вкл.";
        _composerBox.IsEnabled = tab.Dialog.CanSend;
        _sendBtn.IsEnabled = tab.Dialog.CanSend;
        _voiceRecordBtn.IsEnabled = tab.Dialog.CanSend;
        _composerBox.Text = tab.Draft;
        _typingIndicatorText.Text = tab.TypingText ?? "";
        UpdateReplyBanner();

        RebuildSessionTabsUi();

        if (reloadMessages)
            await LoadInitialMessagesForActiveTabAsync();
        else
            RenderMessagesForActiveTab(scrollToUnreadDivider: tab.AnchoredAtUnread);

        if (tab.Dialog.Kind == "forum")
            await LoadForumTopicsForActiveTabAsync();
        else
            _forumTopicsPanel.Visibility = Visibility.Collapsed;
    }

    private void RebuildSessionTabsUi()
    {
        _tabsPanel.Children.Clear();
        var selBmp = _theme.GetBitmap("IcqMessageDlg/msg-tab-selected.png");
        var unselBmp = _theme.GetBitmap("IcqMessageDlg/msg-tab-notselected.png");
        var closeBmp = _theme.GetBitmap("IcqMessageDlg/tab-close-selected.png");

        foreach (var tab in _tabs)
        {
            bool active = ReferenceEquals(tab, _activeTab);
            var tabDecor = new BoxelyBorderDecorator
            {
                Image = active ? selBmp : unselBmp,
                Slice = new BoxelySlice(10, 15, 10, 15),
                Height = 29,
                MinWidth = 96,
                MaxWidth = 170,
                Margin = new Thickness(0, 0, 2, 0),
                InnerPadding = new Thickness(8, 4, 6, 4),
                Cursor = System.Windows.Input.Cursors.Hand
            };

            var row = new Grid();
            row.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
            row.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
            row.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });

            var stIcon = new WpfImage
            {
                Source = WpfMediaCache.GetStatusBitmap(_theme, tab.Dialog),
                Width = 13,
                Height = 13,
                VerticalAlignment = VerticalAlignment.Center,
                Margin = new Thickness(0, 0, 4, 0)
            };
            Grid.SetColumn(stIcon, 0);

            var lbl = new TextBlock
            {
                Text = tab.UnreadInTab > 0 ? $"{tab.Dialog.Title} ({tab.UnreadInTab})" : tab.Dialog.Title,
                FontFamily = new System.Windows.Media.FontFamily("Tahoma"),
                FontSize = 10.5,
                FontWeight = active ? FontWeights.Bold : FontWeights.Normal,
                Foreground = active ? IcqPalette.DarkTextBrush : IcqPalette.TealTextBrush,
                TextTrimming = TextTrimming.CharacterEllipsis,
                VerticalAlignment = VerticalAlignment.Center,
                Margin = new Thickness(0, 0, 4, 0)
            };
            Grid.SetColumn(lbl, 1);

            var closeBtn = new WpfButton
            {
                Width = 13,
                Height = 13,
                Background = System.Windows.Media.Brushes.Transparent,
                BorderThickness = new Thickness(0),
                Padding = new Thickness(0),
                Cursor = System.Windows.Input.Cursors.Hand,
                VerticalAlignment = VerticalAlignment.Center,
                Content = closeBmp is not null ? new WpfImage { Source = closeBmp, Width = 11, Height = 11 } : new TextBlock { Text = "x", FontSize = 9 }
            };
            var captured = tab;
            closeBtn.Click += async (_, e) =>
            {
                e.Handled = true;
                await CloseTabAsync(captured);
            };
            Grid.SetColumn(closeBtn, 2);

            row.Children.Add(stIcon);
            row.Children.Add(lbl);
            row.Children.Add(closeBtn);
            tabDecor.Child = row;
            tabDecor.MouseLeftButtonUp += async (_, _) => await SelectTabAsync(captured);

            _tabsPanel.Children.Add(tabDecor);
        }
    }

    private async Task CloseTabAsync(TabSession tab)
    {
        int idx = _tabs.IndexOf(tab);
        _tabs.Remove(tab);
        if (_tabs.Count == 0)
        {
            _activeTab = null;
            _messagesStack.Children.Clear();
            Hide();
            return;
        }
        if (ReferenceEquals(tab, _activeTab))
        {
            var next = _tabs[Math.Clamp(idx - 1, 0, _tabs.Count - 1)];
            await SelectTabAsync(next);
        }
        else
        {
            RebuildSessionTabsUi();
        }
    }

    // ---- Messages Loading (Anchored at Unread Position & No Auto-Read-All) ----

    public async Task LoadInitialMessagesForActiveTabAsync()
    {
        if (_activeTab is null) return;
        var tab = _activeTab;
        try
        {
            var page = await _tg.GetMessagesAsync(tab.Dialog.Id, limit: 50, offsetId: 0, topicId: tab.TopicId, addOffset: 0, jumpToUnread: true);
            tab.Messages = page.Messages;
            tab.PinnedMessage = page.PinnedMessage;
            tab.ReadInboxMaxId = page.ReadInboxMaxId > 0 ? page.ReadInboxMaxId : tab.ReadInboxMaxId;
            tab.HasMoreOlder = page.HasMore;
            tab.HasMoreNewer = page.HasMoreNewer;
            tab.AnchoredAtUnread = page.AnchoredAtUnread;

            if (ReferenceEquals(tab, _activeTab))
                RenderMessagesForActiveTab(scrollToUnreadDivider: tab.AnchoredAtUnread);
        }
        catch (Exception ex)
        {
            _messagesStack.Children.Clear();
            _messagesStack.Children.Add(new TextBlock
            {
                Text = $"Не удалось загрузить сообщения: {ex.Message}",
                Foreground = System.Windows.Media.Brushes.DarkRed,
                Margin = new Thickness(8)
            });
        }
    }

    public void RenderMessagesForActiveTab(bool scrollToUnreadDivider)
    {
        _suppressAutoScrollLoad = true;
        _messagesStack.Children.Clear();
        _msgElements.Clear();
        _unreadDividerElement = null;

        if (_activeTab is null)
        {
            _suppressAutoScrollLoad = false;
            return;
        }

        if (_activeTab.PinnedMessage is { } pm)
        {
            _pinnedBarText.Text = $"Закреплено: {(string.IsNullOrWhiteSpace(pm.Text) ? $"[{pm.Media?.Kind ?? "Вложение"}]" : pm.Text)}";
            _pinnedBarText.FontFamily = IcqPalette.IcqFont;
            _pinnedBar.Visibility = Visibility.Visible;
        }
        else
        {
            _pinnedBar.Visibility = Visibility.Collapsed;
        }

        bool dividerInserted = false;
        int readMax = _activeTab.ReadInboxMaxId;
        bool shouldShowUnreadDivider = _activeTab.Dialog.UnreadCount > 0 && readMax > 0
            && _activeTab.Messages.Any(m => m.Id > readMax && !m.Out);

        foreach (var group in GroupMessagesForDisplay(_activeTab.Messages))
        {
            if (shouldShowUnreadDivider && !dividerInserted && group.Any(m => m.Id > readMax && !m.Out))
            {
                _unreadDividerElement = BuildUnreadDivider();
                _messagesStack.Children.Add(_unreadDividerElement);
                dividerInserted = true;
            }

            var el = BuildMessageGroupElement(group);
            foreach (var gm in group)
                _msgElements[gm.Id] = el;
            _messagesStack.Children.Add(el);
        }

        _jumpBottomBtn.Visibility = _activeTab.HasMoreNewer || _activeTab.Dialog.UnreadCount > 0
            ? Visibility.Visible
            : Visibility.Collapsed;

        RefreshReplyKeyboardPanel();

        Dispatcher.BeginInvoke(DispatcherPriority.Loaded, new Action(() =>
        {
            try
            {
                _messagesStack.UpdateLayout();
                if (scrollToUnreadDivider && _unreadDividerElement is not null)
                {
                    var pt = _unreadDividerElement.TranslatePoint(new System.Windows.Point(0, 0), _messagesStack);
                    _historyScroll.ScrollToVerticalOffset(Math.Max(0, pt.Y - 40));
                }
                else
                {
                    _historyScroll.ScrollToEnd();
                }
            }
            finally
            {
                _suppressAutoScrollLoad = false;
                ScheduleReadProgressCheck();
            }
        }));
    }

    private Border BuildUnreadDivider()
    {
        return new Border
        {
            Background = IcqPalette.FreezeBrush(MediaColor.FromRgb(0xDF, 0xF7, 0xDF)),
            BorderBrush = IcqPalette.UnreadGreenBrush,
            BorderThickness = new Thickness(0, 1, 0, 1),
            Padding = new Thickness(6, 3, 6, 3),
            Margin = new Thickness(0, 6, 0, 6),
            Child = new TextBlock
            {
                Text = "Непрочитанные сообщения",
                FontFamily = new System.Windows.Media.FontFamily("Tahoma"),
                FontSize = 10.5,
                FontWeight = FontWeights.Bold,
                Foreground = IcqPalette.TealTextBrush,
                HorizontalAlignment = System.Windows.HorizontalAlignment.Center
            }
        };
    }

    internal static List<List<MessageDto>> GroupMessagesForDisplay(IReadOnlyList<MessageDto> messages)
    {
        var result = new List<List<MessageDto>>();
        foreach (var m in messages)
        {
            if (m.ServiceAction is null && !string.IsNullOrEmpty(m.GroupedId) && result.Count > 0)
            {
                var last = result[^1];
                if (last[0].ServiceAction is null && string.Equals(last[0].GroupedId, m.GroupedId, StringComparison.Ordinal))
                {
                    last.Add(m);
                    continue;
                }
            }
            result.Add([m]);
        }
        return result;
    }

    private FrameworkElement BuildMessageItemElement(MessageDto m) => BuildMessageGroupElement([m]);

    internal FrameworkElement BuildMessageGroupElement(IReadOnlyList<MessageDto> group)
    {
        var first = group[0];
        if (group.Count == 1 && first.ServiceAction is { } sa)
        {
            return new Border
            {
                Background = IcqPalette.FreezeBrush(MediaColor.FromRgb(0xF1, 0xFA, 0xF5)),
                CornerRadius = new CornerRadius(4),
                Padding = new Thickness(8, 3, 8, 3),
                Margin = new Thickness(24, 4, 24, 4),
                HorizontalAlignment = System.Windows.HorizontalAlignment.Center,
                Child = new TextBlock
                {
                    Text = sa.Text,
                    FontFamily = new System.Windows.Media.FontFamily("Tahoma"),
                    FontSize = 10,
                    Foreground = IcqPalette.MutedTextBrush
                }
            };
        }

        var primary = group.FirstOrDefault(x => !string.IsNullOrWhiteSpace(x.Text)) ?? first;
        var last = group[^1];
        var reactionOwner = group.FirstOrDefault(x => x.Reactions.Count > 0) ?? first;
        int? maxViews = group.Where(x => x.Views is > 0).Select(x => x.Views).Max();

        var container = new Border
        {
            Tag = last.Id,
            Margin = new Thickness(2, 2, 2, 3),
            Padding = new Thickness(6, 4, 6, 4),
            CornerRadius = new CornerRadius(3),
            Background = first.Out
                ? IcqPalette.FreezeBrush(MediaColor.FromRgb(0xEE, 0xF8, 0xFF))
                : IcqPalette.FreezeBrush(MediaColor.FromRgb(0xF4, 0xFD, 0xF6)),
            BorderBrush = IcqPalette.FreezeBrush(first.Out
                ? MediaColor.FromRgb(0xC8, 0xE2, 0xF2)
                : MediaColor.FromRgb(0xD2, 0xEE, 0xDA)),
            BorderThickness = new Thickness(1)
        };
        container.MouseLeftButtonDown += (_, e) =>
        {
            if (e.ClickCount != 2 || _activeTab is null) return;
            DependencyObject? cur = e.OriginalSource as DependencyObject;
            while (cur is not null && !ReferenceEquals(cur, container))
            {
                if (cur is System.Windows.Controls.Primitives.ButtonBase or System.Windows.Controls.Primitives.ToggleButton or WpfImage)
                    return;
                cur = VisualTreeHelper.GetParent(cur) ?? LogicalTreeHelper.GetParent(cur);
            }
            _activeTab.Editing = null;
            _activeTab.ReplyTo = primary;
            UpdateReplyBanner();
            _composerBox.Focus();
        };

        var stack = new StackPanel();

        // Header line: Sender + Time + Edited + Views + Quick Action Links
        var hdr = new Grid { Margin = new Thickness(0, 0, 0, 2) };
        hdr.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
        hdr.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });

        var senderLbl = new TextBlock
        {
            Text = first.Out ? "Вы" : first.SenderName,
            FontFamily = IcqPalette.IcqFont,
            FontSize = 11,
            FontWeight = FontWeights.Bold,
            Foreground = first.Out
                ? IcqPalette.FreezeBrush(MediaColor.FromRgb(0x0B, 0x56, 0x94))
                : IcqPalette.FreezeBrush(MediaColor.FromRgb(0x22, 0x7C, 0x1D)),
            TextTrimming = TextTrimming.CharacterEllipsis
        };
        Grid.SetColumn(senderLbl, 0);

        var hdrRight = new StackPanel { Orientation = System.Windows.Controls.Orientation.Horizontal, VerticalAlignment = VerticalAlignment.Center };
        var quickReplyBtn = CreateMessageMiniActionBtn("Отв.", "Ответить (или двойной клик)", (_, _) =>
        {
            if (_activeTab is null) return;
            _activeTab.Editing = null;
            _activeTab.ReplyTo = primary;
            UpdateReplyBanner();
            _composerBox.Focus();
        });
        var groupIds = group.Select(x => x.Id).ToList();
        var quickFwdBtn = CreateMessageMiniActionBtn("Пересл.", "Переслать сообщение", async (_, _) => await ForwardMessagesAsync(first.ChatId, groupIds));
        var quickReactBtn = CreateMessageMiniActionBtn("☺+", "Поставить реакцию", null);
        quickReactBtn.Click += (_, _) => ShowQuickReactionMenu(quickReactBtn, reactionOwner);

        var timeStr = DateTime.TryParse(first.Date, out var dt) ? dt.ToLocalTime().ToString("HH:mm") : "";
        if (group.Any(x => !string.IsNullOrEmpty(x.EditDate))) timeStr += " (ред.)";
        if (maxViews is > 0) timeStr += $"  {maxViews} просм.";
        if (group.Count > 1) timeStr += $"  [{group.Count} медиа]";
        var timeLbl = new TextBlock
        {
            Text = timeStr,
            FontFamily = IcqPalette.IcqFont,
            FontSize = 9.5,
            Foreground = IcqPalette.MutedTextBrush,
            VerticalAlignment = VerticalAlignment.Center,
            Margin = new Thickness(6, 0, 0, 0)
        };
        hdrRight.Children.Add(quickReplyBtn);
        hdrRight.Children.Add(quickFwdBtn);
        hdrRight.Children.Add(quickReactBtn);
        hdrRight.Children.Add(timeLbl);
        Grid.SetColumn(hdrRight, 1);

        hdr.Children.Add(senderLbl);
        hdr.Children.Add(hdrRight);
        stack.Children.Add(hdr);

        if (!string.IsNullOrWhiteSpace(first.ForwardFrom))
        {
            stack.Children.Add(new TextBlock
            {
                Text = $"Переслано от: {first.ForwardFrom}",
                FontFamily = new System.Windows.Media.FontFamily("Tahoma"),
                FontSize = 10,
                FontStyle = FontStyles.Italic,
                Foreground = IcqPalette.TealTextBrush,
                Margin = new Thickness(0, 0, 0, 2)
            });
        }

        if (first.ReplyTo is { } rep)
        {
            var repBox = new Border
            {
                BorderBrush = IcqPalette.FreezeBrush(IcqPalette.BlueFrame),
                BorderThickness = new Thickness(2, 0, 0, 0),
                Background = IcqPalette.FreezeBrush(MediaColor.FromRgb(0xE8, 0xF5, 0xFC)),
                Padding = new Thickness(6, 2, 6, 2),
                Margin = new Thickness(0, 0, 0, 3),
                Cursor = System.Windows.Input.Cursors.Hand
            };
            repBox.Child = new TextBlock
            {
                Text = $"{rep.SenderName}: {(string.IsNullOrWhiteSpace(rep.Text) ? "[Вложение]" : rep.Text)}",
                FontFamily = new System.Windows.Media.FontFamily("Tahoma"),
                FontSize = 10,
                Foreground = IcqPalette.TealTextBrush,
                TextTrimming = TextTrimming.CharacterEllipsis
            };
            repBox.MouseLeftButtonUp += (_, _) =>
            {
                if (_msgElements.TryGetValue(rep.MsgId, out var target)) target.BringIntoView();
            };
            stack.Children.Add(repBox);
        }

        if (group.Count == 1)
        {
            if (first.Media is { } singleMedia)
                stack.Children.Add(BuildMediaElement(first.ChatId, first.Id, singleMedia));
        }
        else
        {
            var visualAlbum = group.Where(x => x.Media?.Kind is "photo" or "video" or "gif" or "video_note").ToList();
            if (visualAlbum.Count > 1)
                stack.Children.Add(BuildAlbumGridElement(visualAlbum));
            else if (visualAlbum.Count == 1)
                stack.Children.Add(BuildMediaElement(visualAlbum[0].ChatId, visualAlbum[0].Id, visualAlbum[0].Media!));

            foreach (var extra in group.Where(x => x.Media is not null && x.Media.Kind is not ("photo" or "video" or "gif" or "video_note")))
                stack.Children.Add(BuildMediaElement(extra.ChatId, extra.Id, extra.Media!));
        }

        foreach (var textItem in group.Where(x => !string.IsNullOrWhiteSpace(x.Text)))
        {
            stack.Children.Add(BuildCleanRichTextBlock(textItem.Text, textItem.Entities));
        }

        if (primary.RichBlocks is { Count: > 0 } richBlocks)
            stack.Children.Add(BuildRichBlocksElement(primary.ChatId, primary.Id, richBlocks));

        if (primary.ReplyMarkup is { IsInline: true, Rows.Count: > 0 } inlineMarkup)
            stack.Children.Add(BuildInlineMarkupElement(primary.ChatId, primary.Id, inlineMarkup));

        if (reactionOwner.Reactions.Count > 0)
        {
            var rPanel = new WrapPanel { Margin = new Thickness(0, 4, 0, 0) };
            foreach (var r in reactionOwner.Reactions)
            {
                var rb = new WpfButton
                {
                    Content = $"{r.Emoji} {r.Count}",
                    FontFamily = IcqPalette.IcqFont,
                    Padding = new Thickness(5, 1, 5, 1),
                    Margin = new Thickness(0, 0, 4, 2),
                    FontSize = 10.5,
                    Background = r.Chosen ? IcqPalette.SelectedRowBrush : IcqPalette.CardBgBrush,
                    BorderBrush = IcqPalette.BorderSoftBrush,
                    BorderThickness = new Thickness(1),
                    Cursor = System.Windows.Input.Cursors.Hand
                };
                var emojiCapture = r.Emoji;
                rb.Click += async (_, _) => await _tg.SendReactionAsync(reactionOwner.ChatId, reactionOwner.Id, emojiCapture);
                rPanel.Children.Add(rb);
            }
            stack.Children.Add(rPanel);
        }

        container.Child = stack;
        container.ContextMenu = BuildMessageGroupContextMenu(group, primary);
        return container;
    }

    private FrameworkElement BuildAlbumGridElement(List<MessageDto> items)
    {
        var lightboxItems = items.Select(m => new LightboxMediaItem(
            m.Media!.Kind == "photo" ? "photo" : "video",
            null,
            prog => _tg.ResolveMessageMediaAsync(m.ChatId, m.Id, thumb: false, prog),
            m.Text)).ToList();

        FrameworkElement BuildTile(int idx, double w, double h)
        {
            var m = items[idx];
            var media = m.Media!;
            var isVideo = media.Kind is "video" or "video_note" or "gif";

            var tile = new Border
            {
                Width = w,
                Height = h,
                Margin = new Thickness(1.5),
                Background = IcqPalette.FreezeBrush(MediaColor.FromRgb(0xE3, 0xEE, 0xF5)),
                BorderBrush = IcqPalette.BorderSoftBrush,
                BorderThickness = new Thickness(1),
                CornerRadius = new CornerRadius(2),
                ClipToBounds = true,
                Cursor = System.Windows.Input.Cursors.Hand
            };

            var cell = new Grid();
            var stripped = DecodeStrippedThumb(media.StrippedThumb);
            var img = new WpfImage
            {
                Stretch = Stretch.UniformToFill,
                HorizontalAlignment = System.Windows.HorizontalAlignment.Center,
                VerticalAlignment = VerticalAlignment.Center,
                Source = stripped
            };
            WpfMediaCache.AttachAsync(img, () => _tg.ResolveMessageMediaAsync(m.ChatId, m.Id, thumb: isVideo), 420, stripped);
            cell.Children.Add(img);

            if (isVideo)
            {
                var durBadge = new Border
                {
                    Background = IcqPalette.FreezeBrush(MediaColor.FromArgb(0xB8, 0x0A, 0x16, 0x22)),
                    CornerRadius = new CornerRadius(3),
                    Padding = new Thickness(5, 2, 5, 2),
                    Margin = new Thickness(4),
                    HorizontalAlignment = System.Windows.HorizontalAlignment.Left,
                    VerticalAlignment = VerticalAlignment.Bottom,
                    Child = new TextBlock
                    {
                        Text = media.Kind == "gif" ? "▶ GIF" : $"▶ {TimeSpan.FromSeconds(media.Duration ?? 0):m\\:ss}",
                        FontFamily = IcqPalette.IcqFont,
                        FontSize = 9.5,
                        FontWeight = FontWeights.Bold,
                        Foreground = System.Windows.Media.Brushes.White
                    }
                };
                cell.Children.Add(durBadge);
            }

            tile.Child = cell;
            tile.MouseLeftButtonUp += (_, e) =>
            {
                e.Handled = true;
                MediaLightboxWindow.ShowItems(this, lightboxItems, idx);
            };
            return tile;
        }

        if (items.Count == 3)
        {
            var g = new Grid { MaxWidth = 376, HorizontalAlignment = System.Windows.HorizontalAlignment.Left, Margin = new Thickness(0, 2, 0, 4) };
            g.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
            g.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
            g.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto });
            g.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto });

            var t0 = BuildTile(0, 198, 213);
            Grid.SetRow(t0, 0); Grid.SetRowSpan(t0, 2); Grid.SetColumn(t0, 0);
            var t1 = BuildTile(1, 170, 105);
            Grid.SetRow(t1, 0); Grid.SetColumn(t1, 1);
            var t2 = BuildTile(2, 170, 105);
            Grid.SetRow(t2, 1); Grid.SetColumn(t2, 1);
            g.Children.Add(t0); g.Children.Add(t1); g.Children.Add(t2);
            return g;
        }

        int cols = items.Count >= 5 ? 3 : 2;
        double tileW = cols == 3 ? 120 : 178;
        double tileH = cols == 3 ? 105 : (items.Count == 2 ? 168 : 122);

        var ug = new System.Windows.Controls.Primitives.UniformGrid
        {
            Columns = cols,
            MaxWidth = 378,
            HorizontalAlignment = System.Windows.HorizontalAlignment.Left,
            Margin = new Thickness(0, 2, 0, 4)
        };
        for (int i = 0; i < items.Count; i++)
            ug.Children.Add(BuildTile(i, tileW, tileH));
        return ug;
    }

    private TextBoxBaseLikeReadOnly BuildCleanRichTextBlock(string text, List<EntityDto> entities)
    {
        // Selectable, zero-chrome RichTextBox with system typography + clean Windows emoji fallback (no forced GIF mixing)
        var tb = new TextBoxBaseLikeReadOnly();
        var para = new Paragraph { Margin = new Thickness(0), LineHeight = 16 };
        if (entities.Count == 0)
        {
            para.Inlines.Add(new Run(text));
        }
        else
        {
            // Render formatted spans / links safely
            int pos = 0;
            foreach (var ent in entities.Where(e => e.Offset >= 0 && e.Length > 0).OrderBy(e => e.Offset))
            {
                if (ent.Offset > pos && ent.Offset <= text.Length)
                    para.Inlines.Add(new Run(text[pos..ent.Offset]));

                int end = Math.Min(text.Length, ent.Offset + ent.Length);
                if (end <= ent.Offset) continue;
                var seg = text[ent.Offset..end];
                if (ent.Type is "url" or "text_url")
                {
                    var href = ent.Url ?? (seg.StartsWith("http", StringComparison.OrdinalIgnoreCase) ? seg : $"https://{seg}");
                    var link = new Hyperlink(new Run(seg)) { Foreground = IcqPalette.FreezeBrush(MediaColor.FromRgb(0x03, 0x5E, 0xBB)) };
                    link.Click += (_, _) =>
                    {
                        try { Process.Start(new ProcessStartInfo(href) { UseShellExecute = true }); } catch { }
                    };
                    para.Inlines.Add(link);
                }
                else if (ent.Type == "custom_emoji" && long.TryParse(ent.Url, out var emojiDocId) && emojiDocId != 0)
                {
                    var fallbackTxt = string.IsNullOrWhiteSpace(seg) ? "✦" : seg;
                    var holder = new Border
                    {
                        Width = 15,
                        Height = 15,
                        VerticalAlignment = VerticalAlignment.Center,
                        ToolTip = fallbackTxt,
                        Child = new TextBlock { Text = fallbackTxt, FontFamily = IcqPalette.IcqFont, FontSize = 11.5, VerticalAlignment = VerticalAlignment.Center }
                    };
                    var capturedHolder = holder;
                    var capturedAlt = fallbackTxt;
                    var capturedId = emojiDocId;
                    _ = Task.Run(async () =>
                    {
                        try
                        {
                            var cached = await _tg.ResolveCustomEmojiAsync(capturedId, preferLottieJson: false);
                            if (cached is null || !File.Exists(cached.FilePath)) return;
                            string? ext = System.IO.Path.GetExtension(cached.FilePath)?.ToLowerInvariant();
                            if (ext == ".tgs" || ext == ".webm") return;
                            var bmp = WpfMediaCache.LoadFile(cached.FilePath, 32);
                            if (bmp is not null)
                            {
                                await capturedHolder.Dispatcher.InvokeAsync(() =>
                                {
                                    capturedHolder.Child = new WpfImage { Source = bmp, Width = 15, Height = 15, Stretch = Stretch.Uniform, ToolTip = capturedAlt };
                                });
                            }
                        }
                        catch { }
                    });
                    para.Inlines.Add(new InlineUIContainer(holder) { BaselineAlignment = BaselineAlignment.Center });
                }
                else
                {
                    var run = new Run(seg);
                    if (ent.Type == "bold") run.FontWeight = FontWeights.Bold;
                    else if (ent.Type == "italic") run.FontStyle = FontStyles.Italic;
                    else if (ent.Type == "strike") run.TextDecorations = TextDecorations.Strikethrough;
                    else if (ent.Type == "underline") run.TextDecorations = TextDecorations.Underline;
                    else if (ent.Type == "spoiler") { run.Background = IcqPalette.FreezeBrush(MediaColor.FromRgb(0xCC, 0xDC, 0xE6)); }
                    else if (ent.Type is "code" or "pre") run.FontFamily = new System.Windows.Media.FontFamily("Consolas");
                    para.Inlines.Add(run);
                }
                pos = end;
            }
            if (pos < text.Length)
                para.Inlines.Add(new Run(text[pos..]));
        }
        tb.Document = new FlowDocument(para) { PagePadding = new Thickness(0) };
        return tb;
    }

    private sealed class TextBoxBaseLikeReadOnly : System.Windows.Controls.RichTextBox
    {
        public TextBoxBaseLikeReadOnly()
        {
            IsReadOnly = true;
            IsDocumentEnabled = true;
            BorderThickness = new Thickness(0);
            Background = System.Windows.Media.Brushes.Transparent;
            FontFamily = IcqPalette.IcqFont;
            FontSize = 11.5;
            Foreground = IcqPalette.DarkTextBrush;
            Padding = new Thickness(0);
            Margin = new Thickness(0, 1, 0, 1);
            HorizontalAlignment = System.Windows.HorizontalAlignment.Left;
        }
    }

    private FrameworkElement BuildMediaElement(string chatId, int msgId, MediaDto media)
    {
        if (media.Kind is "photo" or "sticker_webp")
        {
            var maxW = media.Kind == "sticker_webp" ? 132 : 280;
            var img = new WpfImage
            {
                MaxWidth = maxW,
                MaxHeight = media.Kind == "sticker_webp" ? 132 : 240,
                Stretch = Stretch.Uniform,
                HorizontalAlignment = System.Windows.HorizontalAlignment.Left,
                Margin = new Thickness(0, 2, 0, 4),
                Cursor = System.Windows.Input.Cursors.Hand
            };
            BitmapSource? thumb = null;
            if (!string.IsNullOrEmpty(media.StrippedThumb) && media.StrippedThumb.Contains(","))
            {
                try
                {
                    var b64 = media.StrippedThumb[(media.StrippedThumb.IndexOf(',') + 1)..];
                    thumb = WpfMediaCache.LoadBytes(Convert.FromBase64String(b64));
                }
                catch { }
            }
            WpfMediaCache.AttachAsync(img, () => _tg.ResolveMessageMediaAsync(chatId, msgId, thumb: false), maxW * 2, thumb);
            img.MouseLeftButtonUp += (_, e) =>
            {
                e.Handled = true;
                if (media.Kind == "photo")
                {
                    MediaLightboxWindow.ShowItems(this, [new LightboxMediaItem("photo", null, prog => _tg.ResolveMessageMediaAsync(chatId, msgId, thumb: false, prog))], 0);
                }
            };
            return img;
        }

        if (media.Kind == "sticker_tgs")
        {
            var host = new Border { Width = 128, Height = 128, HorizontalAlignment = System.Windows.HorizontalAlignment.Left, Margin = new Thickness(0, 2, 0, 4) };
            var lottie = new LottieTgsControl { Width = 124, Height = 124 };
            host.Child = lottie;

            _ = Task.Run(async () =>
            {
                var raw = await _tg.ResolveMessageMediaAsync(chatId, msgId, thumb: false);
                if (raw is not null && File.Exists(raw.FilePath))
                    await host.Dispatcher.InvokeAsync(() => lottie.LoadTgsOrJsonAsync(raw.FilePath));
            });
            return host;
        }

        if (media.Kind == "sticker_webm")
        {
            var box = new Border { Width = 128, Height = 128, HorizontalAlignment = System.Windows.HorizontalAlignment.Left, Margin = new Thickness(0, 2, 0, 4), Cursor = System.Windows.Input.Cursors.Hand };
            var grid = new Grid();
            var thumbImg = new WpfImage { Stretch = Stretch.Uniform };
            WpfMediaCache.AttachAsync(thumbImg, () => _tg.ResolveMessageMediaAsync(chatId, msgId, thumb: true), 180);

            var anim = new AnimatedVideoControl { Stretch = Stretch.Uniform };
            grid.Children.Add(thumbImg);
            grid.Children.Add(anim);
            box.Child = grid;
            box.ToolTip = $"Видеостикер {media.Alt}";

            _ = Task.Run(async () =>
            {
                var full = await _tg.ResolveMessageMediaAsync(chatId, msgId, thumb: false);
                if (full is not null && File.Exists(full.FilePath))
                    await box.Dispatcher.InvokeAsync(() => anim.LoadFromFile(full.FilePath, 160, 96));
            });
            box.MouseLeftButtonUp += async (_, _) =>
            {
                var full = await _tg.ResolveMessageMediaAsync(chatId, msgId, thumb: false);
                if (full is not null && File.Exists(full.FilePath))
                    try { Process.Start(new ProcessStartInfo(full.FilePath) { UseShellExecute = true }); } catch { }
            };
            return box;
        }

        if (media.Kind == "gif")
        {
            var card = new Border
            {
                Background = IcqPalette.CardBgBrush,
                BorderBrush = IcqPalette.BorderSoftBrush,
                BorderThickness = new Thickness(1),
                CornerRadius = new CornerRadius(3),
                Padding = new Thickness(3),
                Margin = new Thickness(0, 2, 0, 4),
                HorizontalAlignment = System.Windows.HorizontalAlignment.Left,
                Cursor = System.Windows.Input.Cursors.Hand
            };
            var grid = new Grid { MaxWidth = 260, MaxHeight = 220 };
            var preview = new WpfImage
            {
                MaxWidth = 250,
                MaxHeight = 210,
                Stretch = Stretch.Uniform,
                Source = DecodeStrippedThumb(media.StrippedThumb)
            };
            WpfMediaCache.AttachAsync(preview, () => _tg.ResolveMessageMediaAsync(chatId, msgId, thumb: true), 260, preview.Source as BitmapSource);

            var anim = new AnimatedVideoControl
            {
                MaxWidth = 250,
                MaxHeight = 210,
                Stretch = Stretch.Uniform
            };

            var badge = new Border
            {
                Background = IcqPalette.FreezeBrush(MediaColor.FromArgb(0xB0, 0x10, 0x20, 0x30)),
                CornerRadius = new CornerRadius(2),
                Padding = new Thickness(4, 1, 4, 1),
                Margin = new Thickness(4),
                HorizontalAlignment = System.Windows.HorizontalAlignment.Left,
                VerticalAlignment = VerticalAlignment.Top,
                Child = new TextBlock { Text = "GIF", FontSize = 9, FontWeight = FontWeights.Bold, Foreground = System.Windows.Media.Brushes.White }
            };

            grid.Children.Add(preview);
            grid.Children.Add(anim);
            grid.Children.Add(badge);
            card.Child = grid;

            _ = Task.Run(async () =>
            {
                try
                {
                    var full = await _tg.ResolveMessageMediaAsync(chatId, msgId, thumb: false);
                    if (full is not null && File.Exists(full.FilePath))
                        await card.Dispatcher.InvokeAsync(() => anim.LoadFromFile(full.FilePath, 260, 120));
                }
                catch { }
            });
            card.MouseLeftButtonUp += (_, e) =>
            {
                e.Handled = true;
                MediaLightboxWindow.ShowItems(this, [new LightboxMediaItem("video", null, prog => _tg.ResolveMessageMediaAsync(chatId, msgId, thumb: false, prog))], 0);
            };
            return card;
        }

        if (media.Kind is "video" or "video_note")
        {
            var card = new Border
            {
                Background = IcqPalette.CardBgBrush,
                BorderBrush = IcqPalette.BorderSoftBrush,
                BorderThickness = new Thickness(1),
                CornerRadius = new CornerRadius(3),
                Padding = new Thickness(4),
                Margin = new Thickness(0, 2, 0, 4),
                HorizontalAlignment = System.Windows.HorizontalAlignment.Left,
                Cursor = System.Windows.Input.Cursors.Hand
            };
            var sp = new StackPanel();
            var preview = new WpfImage
            {
                MaxWidth = 240,
                MaxHeight = 180,
                Stretch = Stretch.Uniform,
                Source = DecodeStrippedThumb(media.StrippedThumb)
            };
            WpfMediaCache.AttachAsync(preview, () => _tg.ResolveMessageMediaAsync(chatId, msgId, thumb: true), 320, preview.Source as BitmapSource);
            sp.Children.Add(preview);

            var sizeLabel = media.Size is > 0 ? $" • {IcqPalette.FormatBytes(media.Size.Value)}" : "";
            var statusLbl = new TextBlock
            {
                Text = $"{(media.Kind == "video_note" ? "Кружок" : "Видео")} ({media.Duration ?? 0} сек.{sizeLabel}) — открыть",
                FontFamily = IcqPalette.IcqFont,
                FontSize = 10,
                Foreground = IcqPalette.TealTextBrush,
                Margin = new Thickness(0, 3, 0, 0)
            };
            var bar = new System.Windows.Controls.ProgressBar
            {
                Height = 5,
                Minimum = 0,
                Maximum = 100,
                Visibility = Visibility.Collapsed,
                Margin = new Thickness(0, 3, 0, 0),
                Foreground = IcqPalette.UnreadGreenBrush
            };
            sp.Children.Add(statusLbl);
            sp.Children.Add(bar);
            card.Child = sp;

            card.MouseLeftButtonUp += async (_, e) =>
            {
                e.Handled = true;
                await DownloadAndOpenMessageMediaWithProgressAsync(chatId, msgId, media.Size ?? 0, statusLbl, bar, media.Kind == "video_note" ? "Кружок" : "Видео", openInLightbox: true);
            };
            return card;
        }

        if (media.Kind is "voice" or "audio")
        {
            var bar = new IcqButton(_theme, "small")
            {
                Content = media.Kind == "voice"
                    ? $"Голосовое сообщение ({media.Duration ?? 0} сек.)"
                    : $"Аудио: {media.Filename ?? "трек"} ({media.Duration ?? 0} сек.)",
                HorizontalAlignment = System.Windows.HorizontalAlignment.Left,
                Margin = new Thickness(0, 2, 0, 4),
                Padding = new Thickness(8, 2, 8, 2)
            };
            bar.Click += async (_, _) => await PlayOrOpenAudioAsync(chatId, msgId);
            return bar;
        }

        if (media.Kind == "poll")
        {
            var pollBorder = new Border
            {
                Background = IcqPalette.CardBgBrush,
                BorderBrush = IcqPalette.BorderSoftBrush,
                BorderThickness = new Thickness(1),
                CornerRadius = new CornerRadius(3),
                Padding = new Thickness(6),
                Margin = new Thickness(0, 2, 0, 4)
            };
            var pStack = new StackPanel();
            pStack.Children.Add(new TextBlock { Text = media.Question ?? "Опрос", FontFamily = IcqPalette.IcqFont, FontWeight = FontWeights.Bold, FontSize = 11, TextWrapping = TextWrapping.Wrap, Margin = new Thickness(0, 0, 0, 4) });
            foreach (var opt in media.Options ?? [])
            {
                var ob = new WpfButton
                {
                    Content = $"{(opt.Chosen ? "[✓] " : "")}{opt.Text} ({opt.Voters})",
                    FontFamily = IcqPalette.IcqFont,
                    HorizontalContentAlignment = System.Windows.HorizontalAlignment.Left,
                    Margin = new Thickness(0, 1, 0, 2),
                    Padding = new Thickness(6, 2, 6, 2),
                    FontSize = 10.5
                };
                var optB64 = opt.OptionB64;
                ob.Click += async (_, _) => await _tg.VotePollAsync(chatId, msgId, [optB64]);
                pStack.Children.Add(ob);
            }
            pollBorder.Child = pStack;
            return pollBorder;
        }

        if (media.Kind == "todo")
        {
            var card = new Border
            {
                Background = IcqPalette.CardBgBrush,
                BorderBrush = IcqPalette.BorderSoftBrush,
                BorderThickness = new Thickness(1),
                CornerRadius = new CornerRadius(3),
                Padding = new Thickness(6),
                Margin = new Thickness(0, 2, 0, 4)
            };
            var tStack = new StackPanel();
            tStack.Children.Add(new TextBlock
            {
                Text = string.IsNullOrWhiteSpace(media.Title) ? "Список задач" : media.Title,
                FontFamily = IcqPalette.IcqFont,
                FontWeight = FontWeights.Bold,
                FontSize = 11,
                Margin = new Thickness(0, 0, 0, 4)
            });
            foreach (var item in media.TodoItems ?? [])
            {
                var cb = new WpfCheckBox
                {
                    Content = new TextBlock { Text = item.Text, FontFamily = IcqPalette.IcqFont, FontSize = 10.5, TextWrapping = TextWrapping.Wrap },
                    IsChecked = item.Completed,
                    Margin = new Thickness(0, 1, 0, 2)
                };
                var itemId = item.Id;
                cb.Click += async (_, _) => await _tg.ToggleTodoItemAsync(chatId, msgId, itemId, cb.IsChecked == true);
                tStack.Children.Add(cb);
            }
            card.Child = tStack;
            return card;
        }

        if (media.Kind == "webpage")
        {
            var wpBorder = new Border
            {
                BorderBrush = IcqPalette.FreezeBrush(IcqPalette.BlueFrame),
                BorderThickness = new Thickness(3, 0, 0, 0),
                Background = IcqPalette.FreezeBrush(MediaColor.FromRgb(0xF6, 0xFB, 0xFF)),
                CornerRadius = new CornerRadius(2),
                Padding = new Thickness(7, 4, 7, 4),
                Margin = new Thickness(0, 2, 0, 4),
                Cursor = !string.IsNullOrEmpty(media.Url) ? System.Windows.Input.Cursors.Hand : System.Windows.Input.Cursors.Arrow
            };
            var wpStack = new StackPanel();
            if (!string.IsNullOrWhiteSpace(media.SiteName))
                wpStack.Children.Add(new TextBlock { Text = media.SiteName, FontFamily = IcqPalette.IcqFont, FontSize = 10, FontWeight = FontWeights.Bold, Foreground = IcqPalette.TealTextBrush });
            if (!string.IsNullOrWhiteSpace(media.Title))
                wpStack.Children.Add(new TextBlock { Text = media.Title, FontFamily = IcqPalette.IcqFont, FontSize = 11, FontWeight = FontWeights.Bold, Foreground = IcqPalette.DarkTextBrush, TextWrapping = TextWrapping.Wrap });
            if (!string.IsNullOrWhiteSpace(media.Description))
                wpStack.Children.Add(new TextBlock { Text = media.Description, FontFamily = IcqPalette.IcqFont, FontSize = 10, Foreground = IcqPalette.MutedTextBrush, TextWrapping = TextWrapping.Wrap, MaxHeight = 68, Margin = new Thickness(0, 1, 0, 2) });

            if (media.HasPreviewMedia || !string.IsNullOrEmpty(media.StrippedThumb))
            {
                var wpImg = new WpfImage
                {
                    MaxWidth = 260,
                    MaxHeight = 190,
                    Stretch = Stretch.Uniform,
                    HorizontalAlignment = System.Windows.HorizontalAlignment.Left,
                    Margin = new Thickness(0, 3, 0, 1),
                    Source = DecodeStrippedThumb(media.StrippedThumb)
                };
                WpfMediaCache.AttachAsync(wpImg, () => _tg.ResolveMessageMediaAsync(chatId, msgId, thumb: false), 480, wpImg.Source as BitmapSource);
                wpStack.Children.Add(wpImg);
            }

            if (!string.IsNullOrEmpty(media.Url))
            {
                wpBorder.MouseLeftButtonUp += (_, _) =>
                {
                    try { Process.Start(new ProcessStartInfo(media.Url) { UseShellExecute = true }); } catch { }
                };
            }
            wpBorder.Child = wpStack;
            return wpBorder;
        }

        if (media.Kind is "paid_media" or "story" or "game" or "invoice" or "giveaway" or "giveaway_results" or "dice" or "venue" or "geo" or "contact" or "unsupported")
        {
            var specialBorder = new Border
            {
                Background = IcqPalette.FreezeBrush(media.Kind == "paid_media" ? MediaColor.FromRgb(0xFF, 0xF9, 0xE6) : MediaColor.FromRgb(0xF5, 0xF9, 0xFC)),
                BorderBrush = IcqPalette.BorderSoftBrush,
                BorderThickness = new Thickness(1),
                CornerRadius = new CornerRadius(3),
                Padding = new Thickness(7, 5, 7, 5),
                Margin = new Thickness(0, 2, 0, 4)
            };
            var spStack = new StackPanel();
            string headerText = media.Kind switch
            {
                "paid_media" => $"⭐ Платный контент ({media.StarsAmount ?? 0} ★)",
                "story" => "История Telegram",
                "game" => $"Игра: {media.Title ?? "Telegram"}",
                "invoice" => $"Счёт на оплату: {media.Title ?? ""}",
                "giveaway" => $"🎁 Розыгрыш: {media.Title ?? "Telegram"}",
                "giveaway_results" => $"🏆 Итоги розыгрыша: {media.Title ?? "Telegram"}",
                "dice" => $"{media.Alt ?? "🎲"} {media.Title ?? "Результат"}",
                "venue" => $"📍 {media.Title ?? "Место"}",
                "geo" => $"📍 Геопозиция ({media.Lat:0.####}, {media.Lon:0.####})",
                "contact" => $"👤 Контакт: {media.Name} {media.Phone}".Trim(),
                _ => media.Title ?? "Сообщение Telegram"
            };
            spStack.Children.Add(new TextBlock { Text = headerText, FontFamily = IcqPalette.IcqFont, FontSize = 11, FontWeight = FontWeights.Bold, Foreground = IcqPalette.DarkTextBrush, TextWrapping = TextWrapping.Wrap });
            if (!string.IsNullOrWhiteSpace(media.Description))
                spStack.Children.Add(new TextBlock { Text = media.Description, FontFamily = IcqPalette.IcqFont, FontSize = 10, Foreground = IcqPalette.MutedTextBrush, TextWrapping = TextWrapping.Wrap, Margin = new Thickness(0, 2, 0, 0) });

            if (media.HasPreviewMedia || !string.IsNullOrEmpty(media.StrippedThumb))
            {
                var pImg = new WpfImage
                {
                    MaxWidth = 220,
                    MaxHeight = 160,
                    Stretch = Stretch.Uniform,
                    HorizontalAlignment = System.Windows.HorizontalAlignment.Left,
                    Margin = new Thickness(0, 4, 0, 0),
                    Source = DecodeStrippedThumb(media.StrippedThumb),
                    Cursor = System.Windows.Input.Cursors.Hand
                };
                WpfMediaCache.AttachAsync(pImg, () => _tg.ResolveMessageMediaAsync(chatId, msgId, thumb: false), 320, pImg.Source as BitmapSource);
                pImg.MouseLeftButtonUp += (_, e) =>
                {
                    e.Handled = true;
                    MediaLightboxWindow.ShowItems(this, [new LightboxMediaItem("photo", null, prog => _tg.ResolveMessageMediaAsync(chatId, msgId, thumb: false, prog))], 0);
                };
                spStack.Children.Add(pImg);
            }
            specialBorder.Child = spStack;
            return specialBorder;
        }

        // Document with live progress bar
        var docCard = new StackPanel { Margin = new Thickness(0, 2, 0, 4), HorizontalAlignment = System.Windows.HorizontalAlignment.Left };
        var docBtn = new IcqButton(_theme, "small")
        {
            Content = $"Файл: {media.Filename ?? media.Kind} ({IcqPalette.FormatBytes(media.Size ?? 0)})",
            HorizontalAlignment = System.Windows.HorizontalAlignment.Left,
            Padding = new Thickness(8, 2, 8, 2)
        };
        var docStatus = new TextBlock
        {
            FontFamily = IcqPalette.IcqFont,
            FontSize = 9.5,
            Foreground = IcqPalette.TealTextBrush,
            Visibility = Visibility.Collapsed,
            Margin = new Thickness(0, 2, 0, 0)
        };
        var docBar = new System.Windows.Controls.ProgressBar
        {
            Height = 4,
            Minimum = 0,
            Maximum = 100,
            Visibility = Visibility.Collapsed,
            Margin = new Thickness(0, 2, 0, 0),
            Foreground = IcqPalette.UnreadGreenBrush
        };
        docCard.Children.Add(docBtn);
        docCard.Children.Add(docStatus);
        docCard.Children.Add(docBar);
        docBtn.Click += async (_, _) =>
        {
            docStatus.Visibility = Visibility.Visible;
            await DownloadAndOpenMessageMediaWithProgressAsync(chatId, msgId, media.Size ?? 0, docStatus, docBar, media.Filename ?? "Файл");
        };
        return docCard;
    }

    private WpfContextMenu BuildMessageGroupContextMenu(IReadOnlyList<MessageDto> group, MessageDto m)
    {
        var cm = new WpfContextMenu();
        var rep = new WpfMenuItem { Header = "Ответить" };
        rep.Click += (_, _) =>
        {
            if (_activeTab is null) return;
            _activeTab.Editing = null;
            _activeTab.ReplyTo = m;
            UpdateReplyBanner();
            _composerBox.Focus();
        };
        cm.Items.Add(rep);

        var ids = group.Select(x => x.Id).ToList();
        var fwd = new WpfMenuItem { Header = group.Count > 1 ? $"Переслать альбом ({group.Count})..." : "Переслать..." };
        fwd.Click += async (_, _) => await ForwardMessagesAsync(m.ChatId, ids);
        cm.Items.Add(fwd);

        var reactMenu = new WpfMenuItem { Header = "Поставить реакцию" };
        foreach (var em in QuickReactionEmojis)
        {
            var mi = new WpfMenuItem { Header = em, FontFamily = IcqPalette.IcqFont, FontSize = 13 };
            var cap = em;
            mi.Click += async (_, _) => await _tg.SendReactionAsync(m.ChatId, m.Id, cap);
            reactMenu.Items.Add(mi);
        }
        cm.Items.Add(reactMenu);

        if (m.Out && !string.IsNullOrEmpty(m.Text))
        {
            var edit = new WpfMenuItem { Header = "Редактировать" };
            edit.Click += (_, _) =>
            {
                if (_activeTab is null) return;
                _activeTab.ReplyTo = null;
                _activeTab.Editing = m;
                _composerBox.Text = m.Text;
                UpdateReplyBanner();
                _composerBox.Focus();
            };
            cm.Items.Add(edit);
        }

        if (!string.IsNullOrEmpty(m.Text))
        {
            var copy = new WpfMenuItem { Header = "Копировать текст" };
            copy.Click += (_, _) => { try { System.Windows.Clipboard.SetText(m.Text); } catch { } };
            cm.Items.Add(copy);
        }

        if (m.Media is not null)
        {
            var extOpen = new WpfMenuItem { Header = "Открыть во внешней программе" };
            extOpen.Click += async (_, _) =>
            {
                var full = await _tg.ResolveMessageMediaAsync(m.ChatId, m.Id, thumb: false);
                if (full is not null && File.Exists(full.FilePath))
                    try { Process.Start(new ProcessStartInfo(full.FilePath) { UseShellExecute = true }); } catch { }
            };
            cm.Items.Add(extOpen);
        }

        var pin = new WpfMenuItem { Header = m.Pinned ? "Открепить" : "Закрепить" };
        pin.Click += async (_, _) => await _tg.PinMessageAsync(m.ChatId, m.Id, m.Pinned);
        cm.Items.Add(pin);

        var del = new WpfMenuItem { Header = group.Count > 1 ? $"Удалить альбом ({group.Count})" : "Удалить" };
        del.Click += async (_, _) => await _tg.DeleteMessagesAsync(m.ChatId, ids, revoke: true);
        cm.Items.Add(del);

        return cm;
    }

    // ---- Scroll Pagination & Incremental Read Progress ----

    private async Task OnHistoryScrolledAsync(ScrollChangedEventArgs e)
    {
        if (_suppressAutoScrollLoad || _activeTab is null) return;

        bool nearBottom = _historyScroll.VerticalOffset >= Math.Max(0, _historyScroll.ScrollableHeight - 28);
        _jumpBottomBtn.Visibility = (!nearBottom || _activeTab.HasMoreNewer) ? Visibility.Visible : Visibility.Collapsed;

        // Scroll UP -> load older messages
        if (_historyScroll.VerticalOffset <= 40 && _activeTab.HasMoreOlder && !_activeTab.IsLoadingOlder && _activeTab.Messages.Count > 0)
        {
            await LoadOlderMessagesAsync(_activeTab);
        }

        // Scroll DOWN -> load newer messages when viewing unread window mid-history
        if (nearBottom && _activeTab.HasMoreNewer && !_activeTab.IsLoadingNewer && _activeTab.Messages.Count > 0)
        {
            await LoadNewerMessagesAsync(_activeTab);
        }

        ScheduleReadProgressCheck();
    }

    private async Task LoadOlderMessagesAsync(TabSession tab)
    {
        tab.IsLoadingOlder = true;
        try
        {
            int firstId = tab.Messages[0].Id;
            double oldExtent = _historyScroll.ExtentHeight;
            var page = await _tg.GetMessagesAsync(tab.Dialog.Id, limit: 45, offsetId: firstId, topicId: tab.TopicId);
            var existing = tab.Messages.Select(m => m.Id).ToHashSet();
            var fresh = page.Messages.Where(m => !existing.Contains(m.Id)).ToList();
            if (fresh.Count > 0)
            {
                bool boundarySharesGroup = tab.Messages.Count > 0
                    && !string.IsNullOrEmpty(tab.Messages[0].GroupedId)
                    && fresh.Any(f => f.GroupedId == tab.Messages[0].GroupedId);
                tab.Messages.InsertRange(0, fresh);
                tab.HasMoreOlder = page.HasMore;
                if (ReferenceEquals(tab, _activeTab))
                {
                    if (boundarySharesGroup)
                    {
                        var curOffset = _historyScroll.VerticalOffset;
                        RenderMessagesForActiveTab(scrollToUnreadDivider: false);
                        _messagesStack.UpdateLayout();
                        double delta = _historyScroll.ExtentHeight - oldExtent;
                        if (delta > 0) _historyScroll.ScrollToVerticalOffset(curOffset + delta);
                    }
                    else
                    {
                        _suppressAutoScrollLoad = true;
                        var groupedFresh = GroupMessagesForDisplay(fresh);
                        for (int i = groupedFresh.Count - 1; i >= 0; i--)
                        {
                            var grp = groupedFresh[i];
                            var el = BuildMessageGroupElement(grp);
                            foreach (var gm in grp)
                                _msgElements[gm.Id] = el;
                            _messagesStack.Children.Insert(0, el);
                        }
                        _messagesStack.UpdateLayout();
                        double delta = _historyScroll.ExtentHeight - oldExtent;
                        if (delta > 0) _historyScroll.ScrollToVerticalOffset(_historyScroll.VerticalOffset + delta);
                        _suppressAutoScrollLoad = false;
                    }
                }
            }
            else
            {
                tab.HasMoreOlder = false;
            }
        }
        catch { }
        finally { tab.IsLoadingOlder = false; }
    }

    private async Task LoadNewerMessagesAsync(TabSession tab)
    {
        tab.IsLoadingNewer = true;
        try
        {
            int lastId = tab.Messages[^1].Id;
            var page = await _tg.GetMessagesAsync(tab.Dialog.Id, limit: 45, offsetId: lastId, topicId: tab.TopicId, addOffset: -45);
            var existing = tab.Messages.Select(m => m.Id).ToHashSet();
            var fresh = page.Messages.Where(m => !existing.Contains(m.Id) && m.Id > lastId).OrderBy(m => m.Id).ToList();
            if (fresh.Count > 0)
            {
                bool boundarySharesGroup = tab.Messages.Count > 0
                    && !string.IsNullOrEmpty(tab.Messages[^1].GroupedId)
                    && fresh.Any(f => f.GroupedId == tab.Messages[^1].GroupedId);
                tab.Messages.AddRange(fresh);
                tab.HasMoreNewer = page.HasMoreNewer;
                if (ReferenceEquals(tab, _activeTab))
                {
                    if (boundarySharesGroup)
                    {
                        var offset = _historyScroll.VerticalOffset;
                        RenderMessagesForActiveTab(scrollToUnreadDivider: false);
                        _ = Dispatcher.BeginInvoke(DispatcherPriority.Loaded, new Action(() => _historyScroll.ScrollToVerticalOffset(offset)));
                    }
                    else
                    {
                        foreach (var grp in GroupMessagesForDisplay(fresh))
                        {
                            var el = BuildMessageGroupElement(grp);
                            foreach (var gm in grp)
                                _msgElements[gm.Id] = el;
                            _messagesStack.Children.Add(el);
                        }
                    }
                }
            }
            else
            {
                tab.HasMoreNewer = false;
            }
            _jumpBottomBtn.Visibility = tab.HasMoreNewer ? Visibility.Visible : Visibility.Collapsed;
        }
        catch { }
        finally { tab.IsLoadingNewer = false; }
    }

    private async Task JumpToBottomAsync()
    {
        if (_activeTab is null) return;
        if (_activeTab.HasMoreNewer)
        {
            var latest = await _tg.GetMessagesAsync(_activeTab.Dialog.Id, limit: 45, offsetId: 0, topicId: _activeTab.TopicId);
            _activeTab.Messages = latest.Messages;
            _activeTab.HasMoreNewer = false;
            _activeTab.HasMoreOlder = latest.HasMore;
            _activeTab.AnchoredAtUnread = false;
            RenderMessagesForActiveTab(scrollToUnreadDivider: false);
        }
        else
        {
            _historyScroll.ScrollToEnd();
        }
        ScheduleReadProgressCheck();
    }

    private void ScheduleReadProgressCheck()
    {
        _readProgressTimer.Stop();
        _readProgressTimer.Start();
    }

    private async Task CheckVisibleReadProgressAsync()
    {
        if (!IsVisible || !IsActive || _settings.StealthRead || _activeTab is null)
            return;

        int maxVisibleId = 0;
        double vpBottom = _historyScroll.ViewportHeight + 12;
        foreach (FrameworkElement child in _messagesStack.Children)
        {
            if (child.Tag is not int msgId) continue;
            try
            {
                var rel = child.TransformToAncestor(_historyScroll).Transform(new System.Windows.Point(0, child.ActualHeight));
                if (rel.Y <= vpBottom && msgId > maxVisibleId)
                    maxVisibleId = msgId;
            }
            catch { }
        }

        if (maxVisibleId > _activeTab.ReadInboxMaxId && _activeTab.Dialog.UnreadCount > 0)
        {
            int newRead = maxVisibleId;
            _activeTab.ReadInboxMaxId = newRead;
            await _tg.MarkReadAsync(_activeTab.Dialog.Id, newRead);

            // Compute remaining unread messages locally without blanking unread chats below viewport!
            int stillUnread = _activeTab.HasMoreNewer
                ? Math.Max(1, _activeTab.Messages.Count(m => m.Id > newRead && !m.Out) + (_activeTab.TopMessageId > _activeTab.Messages.LastOrDefault()?.Id ? 1 : 0))
                : _activeTab.Messages.Count(m => m.Id > newRead && !m.Out);

            _activeTab.Dialog = _activeTab.Dialog with { UnreadCount = stillUnread, ReadInboxMaxId = newRead };
            ChatReadLocally?.Invoke(_activeTab.Dialog.Id, stillUnread);
        }
    }

    // ---- Realtime Updates ----

    public void OnIncomingMessage(MessageDto msg)
    {
        var tab = _tabs.FirstOrDefault(t => t.Dialog.Id == msg.ChatId);
        if (tab is null) return;
        if (tab.Messages.Any(m => m.Id == msg.Id)) return;

        tab.TopMessageId = Math.Max(tab.TopMessageId, msg.Id);
        if (tab.HasMoreNewer)
        {
            // Keep view anchored safely; bump unread count & footer button
            if (!msg.Out) tab.Dialog = tab.Dialog with { UnreadCount = tab.Dialog.UnreadCount + 1 };
            return;
        }

        bool mergedIntoLastGroup = !string.IsNullOrEmpty(msg.GroupedId)
            && tab.Messages.Count > 0
            && tab.Messages[^1].ServiceAction is null
            && string.Equals(tab.Messages[^1].GroupedId, msg.GroupedId, StringComparison.Ordinal);

        tab.Messages.Add(msg);
        if (ReferenceEquals(tab, _activeTab))
        {
            bool atBottom = _historyScroll.VerticalOffset >= Math.Max(0, _historyScroll.ScrollableHeight - 36);
            if (mergedIntoLastGroup)
            {
                var updatedGroup = new List<MessageDto>();
                for (int i = tab.Messages.Count - 1; i >= 0; i--)
                {
                    if (tab.Messages[i].ServiceAction is null && string.Equals(tab.Messages[i].GroupedId, msg.GroupedId, StringComparison.Ordinal))
                        updatedGroup.Insert(0, tab.Messages[i]);
                    else
                        break;
                }
                var newEl = BuildMessageGroupElement(updatedGroup);
                int replaceIdx = -1;
                if (_msgElements.TryGetValue(updatedGroup[0].Id, out var prevEl))
                    replaceIdx = _messagesStack.Children.IndexOf(prevEl);
                foreach (var gm in updatedGroup)
                    _msgElements[gm.Id] = newEl;
                if (replaceIdx >= 0)
                {
                    _messagesStack.Children.RemoveAt(replaceIdx);
                    _messagesStack.Children.Insert(replaceIdx, newEl);
                }
                else
                {
                    _messagesStack.Children.Add(newEl);
                }
            }
            else
            {
                var el = BuildMessageItemElement(msg);
                _msgElements[msg.Id] = el;
                _messagesStack.Children.Add(el);
            }
            RefreshReplyKeyboardPanel();
            if (atBottom || msg.Out)
            {
                _historyScroll.ScrollToEnd();
                ScheduleReadProgressCheck();
            }
        }
        else if (!msg.Out)
        {
            tab.UnreadInTab++;
            RebuildSessionTabsUi();
        }
    }

    public void OnMessageEdited(MessageDto msg)
    {
        var tab = _tabs.FirstOrDefault(t => t.Dialog.Id == msg.ChatId);
        if (tab is null) return;
        for (int i = 0; i < tab.Messages.Count; i++)
        {
            if (tab.Messages[i].Id == msg.Id)
            {
                tab.Messages[i] = msg;
                if (ReferenceEquals(tab, _activeTab))
                {
                    var offset = _historyScroll.VerticalOffset;
                    RenderMessagesForActiveTab(scrollToUnreadDivider: false);
                    Dispatcher.BeginInvoke(DispatcherPriority.Loaded, new Action(() => _historyScroll.ScrollToVerticalOffset(offset)));
                }
                break;
            }
        }
    }

    public void OnReactionsUpdated(string chatId, int msgId, List<ReactionDto> reactions)
    {
        var tab = _tabs.FirstOrDefault(t => t.Dialog.Id == chatId);
        if (tab is null) return;
        for (int i = 0; i < tab.Messages.Count; i++)
        {
            if (tab.Messages[i].Id == msgId)
            {
                tab.Messages[i] = tab.Messages[i] with { Reactions = reactions };
                if (ReferenceEquals(tab, _activeTab))
                {
                    var offset = _historyScroll.VerticalOffset;
                    RenderMessagesForActiveTab(scrollToUnreadDivider: false);
                    Dispatcher.BeginInvoke(DispatcherPriority.Loaded, new Action(() => _historyScroll.ScrollToVerticalOffset(offset)));
                }
                break;
            }
        }
    }

    public void OnMessagesDeleted(string? chatId, List<int> ids)
    {
        var set = ids.ToHashSet();
        foreach (var tab in _tabs.Where(t => chatId is null || t.Dialog.Id == chatId))
        {
            tab.Messages.RemoveAll(m => set.Contains(m.Id));
            if (ReferenceEquals(tab, _activeTab))
                RenderMessagesForActiveTab(scrollToUnreadDivider: false);
        }
    }

    public void OnTyping(string chatId, string label)
    {
        var tab = _tabs.FirstOrDefault(t => t.Dialog.Id == chatId);
        if (tab is null) return;
        tab.TypingText = label;
        if (ReferenceEquals(tab, _activeTab))
            _typingIndicatorText.Text = label;
    }

    // ---- Drawers: Telegram Stickers, Saved GIFs, ICQ Koloboks ----

    private async Task ToggleDrawerAsync(string mode)
    {
        if (_activeDrawer == mode)
        {
            _activeDrawer = "none";
            _drawerPanel.Visibility = Visibility.Collapsed;
            return;
        }
        _activeDrawer = mode;
        _drawerPanel.Visibility = Visibility.Visible;
        _drawerHeaderTabs.Children.Clear();
        _drawerGrid.Children.Clear();

        if (mode == "koloboks")
        {
            var packs = IcqAssetCatalog.LoadEmoticonPacks(_theme.FrontendDir);
            if (packs.Count == 0) return;

            void RenderPack(EmoticonPackDto pack)
            {
                _drawerGrid.Children.Clear();
                foreach (var item in pack.Items)
                {
                    var img = new WpfImage { Source = WpfMediaCache.LoadFile(item.Url), Width = 28, Height = 28, Stretch = Stretch.Uniform };
                    var b = new WpfButton
                    {
                        Width = 34,
                        Height = 34,
                        Margin = new Thickness(2),
                        Background = System.Windows.Media.Brushes.Transparent,
                        BorderThickness = new Thickness(0),
                        ToolTip = $"{item.Title} ({string.Join(" ", item.Keys)})",
                        Cursor = System.Windows.Input.Cursors.Hand,
                        Content = img
                    };
                    var key = item.Keys.FirstOrDefault() ?? ":-)";
                    b.Click += (_, _) =>
                    {
                        int caret = _composerBox.CaretIndex;
                        _composerBox.Text = _composerBox.Text.Insert(caret, $" {key} ");
                        _composerBox.CaretIndex = Math.Min(_composerBox.Text.Length, caret + key.Length + 2);
                        _composerBox.Focus();
                    };
                    _drawerGrid.Children.Add(b);
                }
            }

            foreach (var p in packs)
            {
                var pBtn = new IcqButton(_theme, "small") { Content = p.Title, Height = 20, Margin = new Thickness(0, 0, 4, 2), FontSize = 10 };
                var captured = p;
                pBtn.Click += (_, _) => RenderPack(captured);
                _drawerHeaderTabs.Children.Add(pBtn);
            }
            RenderPack(packs[0]);
            return;
        }

        if (mode == "gifs")
        {
            var gifs = await _tg.GetSavedGifsAsync();
            if (gifs.Count == 0)
            {
                _drawerGrid.Children.Add(new TextBlock { Text = "Сохранённых GIF пока нет", FontFamily = IcqPalette.IcqFont, Margin = new Thickness(8) });
                return;
            }
            foreach (var g in gifs.Take(40))
            {
                var box = new Border
                {
                    Width = 68,
                    Height = 68,
                    Margin = new Thickness(3),
                    BorderBrush = IcqPalette.BorderSoftBrush,
                    BorderThickness = new Thickness(1),
                    Background = IcqPalette.CardBgBrush,
                    Cursor = System.Windows.Input.Cursors.Hand
                };
                var grid = new Grid();
                var strippedThumb = DecodeStrippedThumb(g.StrippedThumb);
                var img = new WpfImage { Stretch = Stretch.UniformToFill, Source = strippedThumb };
                WpfMediaCache.AttachAsync(img, () => _tg.ResolveGifFileAsync(g.Id, thumb: true), 96, strippedThumb);
                var anim = new AnimatedVideoControl { Stretch = Stretch.UniformToFill };
                grid.Children.Add(img);
                grid.Children.Add(anim);
                box.Child = grid;

                var gifId = g.Id;
                _ = Task.Run(async () =>
                {
                    var full = await _tg.ResolveGifFileAsync(gifId, thumb: false);
                    if (full is not null && File.Exists(full.FilePath))
                        await box.Dispatcher.InvokeAsync(() => anim.LoadFromFile(full.FilePath, 96, 48));
                });
                var cap = g;
                box.MouseLeftButtonUp += async (_, _) =>
                {
                    if (_activeTab is not null)
                    {
                        var repId = _activeTab.ReplyTo?.Id;
                        var topId = _activeTab.TopicId;
                        ClearReplyAndEdit();
                        var sent = await _tg.SendCachedDocumentAsync(_activeTab.Dialog.Id, cap.Id, cap.AccessHash, cap.FileReference, repId, topId);
                        OnIncomingMessage(sent);
                    }
                };
                _drawerGrid.Children.Add(box);
            }
            return;
        }

        if (mode == "stickers")
        {
            var sets = await _tg.GetStickerSetsAsync();
            if (sets.Count == 0)
            {
                _drawerGrid.Children.Add(new TextBlock { Text = "У вас пока нет сохранённых стикерпаков", Margin = new Thickness(8) });
                return;
            }
            foreach (var s in sets.Take(16))
            {
                var sb = new IcqButton(_theme, "small") { Content = s.Title, Height = 20, Margin = new Thickness(0, 0, 4, 2), FontSize = 10 };
                var cs = s;
                sb.Click += async (_, _) => await LoadStickerPackItemsAsync(cs);
                _drawerHeaderTabs.Children.Add(sb);
            }
            _activeStickerSetId ??= sets[0].Id;
            await LoadStickerPackItemsAsync(sets.FirstOrDefault(x => x.Id == _activeStickerSetId) ?? sets[0]);
        }
    }

    private async Task LoadStickerPackItemsAsync(StickerSetSummaryDto set)
    {
        _activeStickerSetId = set.Id;
        _drawerGrid.Children.Clear();
        var items = await _tg.GetStickerSetItemsAsync(set.Id, set.AccessHash);
        foreach (var it in items.Take(48))
        {
            var holder = new Border { Width = 54, Height = 54, Margin = new Thickness(3), Cursor = System.Windows.Input.Cursors.Hand };
            if (it.Kind == "tgs")
            {
                var lottie = new LottieTgsControl { Width = 52, Height = 52 };
                holder.Child = lottie;
                var sit = it;
                _ = Task.Run(async () =>
                {
                    var cached = await _tg.ResolveStickerFileAsync(sit.SetId, sit.AccessHash, sit.Id, thumb: false, lottieJson: true)
                        ?? await _tg.ResolveStickerFileAsync(sit.SetId, sit.AccessHash, sit.Id, thumb: false, lottieJson: false);
                    if (cached is not null) await holder.Dispatcher.InvokeAsync(() => lottie.LoadTgsOrJsonAsync(cached.FilePath));
                });
            }
            else if (it.Kind == "webm")
            {
                var g = new Grid { Width = 52, Height = 52 };
                var img = new WpfImage { Width = 52, Height = 52, Stretch = Stretch.Uniform };
                WpfMediaCache.AttachAsync(img, () => _tg.ResolveStickerFileAsync(it.SetId, it.AccessHash, it.Id, thumb: true, lottieJson: false), 96);
                var anim = new AnimatedVideoControl { Width = 52, Height = 52, Stretch = Stretch.Uniform };
                g.Children.Add(img);
                g.Children.Add(anim);
                holder.Child = g;
                var sit = it;
                _ = Task.Run(async () =>
                {
                    var full = await _tg.ResolveStickerFileAsync(sit.SetId, sit.AccessHash, sit.Id, thumb: false, lottieJson: false);
                    if (full is not null && File.Exists(full.FilePath))
                        await holder.Dispatcher.InvokeAsync(() => anim.LoadFromFile(full.FilePath, 80, 48));
                });
            }
            else
            {
                var img = new WpfImage { Width = 52, Height = 52, Stretch = Stretch.Uniform };
                holder.Child = img;
                WpfMediaCache.AttachAsync(img, () => _tg.ResolveStickerFileAsync(it.SetId, it.AccessHash, it.Id, thumb: false, lottieJson: false), 96);
            }
            var captured = it;
            holder.MouseLeftButtonUp += async (_, _) =>
            {
                if (_activeTab is not null)
                {
                    var repId = _activeTab.ReplyTo?.Id;
                    var topId = _activeTab.TopicId;
                    ClearReplyAndEdit();
                    var sent = await _tg.SendCachedDocumentAsync(_activeTab.Dialog.Id, captured.Id, captured.AccessHash, captured.FileReference, repId, topId);
                    OnIncomingMessage(sent);
                }
            };
            _drawerGrid.Children.Add(holder);
        }
    }

    // ---- Sending Actions ----

    private async Task OnComposerKeyDownAsync(System.Windows.Input.KeyEventArgs e)
    {
        if (e.Key == Key.Enter)
        {
            bool shiftOrCtrl = (Keyboard.Modifiers & (ModifierKeys.Shift | ModifierKeys.Control)) != 0;
            if (_settings.SendOnEnter && !shiftOrCtrl)
            {
                e.Handled = true;
                await SendCurrentTextAsync();
            }
            else if (shiftOrCtrl)
            {
                e.Handled = true;
                int caret = _composerBox.CaretIndex;
                _composerBox.Text = _composerBox.Text.Insert(caret, Environment.NewLine);
                _composerBox.CaretIndex = caret + Environment.NewLine.Length;
            }
        }
        else if (e.Key == Key.V && (Keyboard.Modifiers & ModifierKeys.Control) == ModifierKeys.Control)
        {
            if (_activeTab is not null)
            {
                var pastedFiles = ClipboardMediaHelper.ExtractFilesOrImageFromClipboard(_paths.MediaCacheDir);
                if (pastedFiles.Count > 0)
                {
                    e.Handled = true;
                    var caption = _composerBox.Text.Trim();
                    _composerBox.Clear();
                    var repId = _activeTab.ReplyTo?.Id;
                    var topId = _activeTab.TopicId;
                    ClearReplyAndEdit();
                    foreach (var path in pastedFiles)
                    {
                        try
                        {
                            var sent = await _tg.SendFileAsync(_activeTab.Dialog.Id, path, Path.GetFileName(path), caption, repId, topId, false, false, false, null);
                            caption = "";
                            repId = null;
                            OnIncomingMessage(sent);
                        }
                        catch (Exception ex)
                        {
                            System.Windows.MessageBox.Show(this, ex.Message, "Ошибка отправки из буфера", MessageBoxButton.OK, MessageBoxImage.Warning);
                        }
                    }
                }
            }
        }
    }

    private async Task SendCurrentTextAsync()
    {
        if (_activeTab is null) return;
        var text = _composerBox.Text.Trim();
        if (string.IsNullOrEmpty(text)) return;
        _composerBox.Clear();
        _activeTab.Draft = "";

        try
        {
            if (_activeTab.Editing is { } ed)
            {
                var edited = await _tg.EditMessageAsync(_activeTab.Dialog.Id, ed.Id, text);
                ClearReplyAndEdit();
                OnMessageEdited(edited);
            }
            else
            {
                var repId = _activeTab.ReplyTo?.Id;
                var topicId = _activeTab.TopicId;
                ClearReplyAndEdit();
                var sent = await _tg.SendMessageAsync(_activeTab.Dialog.Id, text, repId, topicId);
                OnIncomingMessage(sent);
            }
        }
        catch (Exception ex)
        {
            _composerBox.Text = text;
            System.Windows.MessageBox.Show(this, ex.Message, "Ошибка отправки", MessageBoxButton.OK, MessageBoxImage.Warning);
        }
    }

    private async Task SendFileDialogAsync()
    {
        if (_activeTab is null) return;
        var ofd = new Microsoft.Win32.OpenFileDialog { Title = "Отправить файл в Telegram", Multiselect = true };
        if (ofd.ShowDialog(this) != true) return;

        foreach (var path in ofd.FileNames)
        {
            try
            {
                var sent = await _tg.SendFileAsync(_activeTab.Dialog.Id, path, Path.GetFileName(path), "", _activeTab.ReplyTo?.Id, _activeTab.TopicId, false, false, false, null);
                OnIncomingMessage(sent);
            }
            catch (Exception ex)
            {
                System.Windows.MessageBox.Show(this, ex.Message, "Ошибка файла", MessageBoxButton.OK, MessageBoxImage.Warning);
            }
        }
        ClearReplyAndEdit();
    }

    private async Task ToggleVoiceRecordingAsync()
    {
        if (_activeTab is null) return;
        if (!_voiceRecorder.IsRecording)
        {
            try
            {
                _voiceRecorder.StartRecording(_settings.AudioInputDevice);
                _voiceRecordBtn.Content = "⏹ 0:00";
                _voiceRecordBtn.MinWidth = 60;
                _voiceCancelBtn.Visibility = Visibility.Visible;
                _typingIndicatorText.Text = "🎙 Запись голосового сообщения...";
            }
            catch (Exception ex)
            {
                System.Windows.MessageBox.Show(this, ex.Message, "Запись голосового", MessageBoxButton.OK, MessageBoxImage.Warning);
            }
            return;
        }

        var wavPath = _voiceRecorder.StopRecordingToWav(_paths.MediaCacheDir);
        ResetVoiceButtonUi();
        if (string.IsNullOrEmpty(wavPath) || !File.Exists(wavPath))
            return;

        try
        {
            var repId = _activeTab.ReplyTo?.Id;
            var topicId = _activeTab.TopicId;
            ClearReplyAndEdit();
            var sent = await _tg.SendFileAsync(_activeTab.Dialog.Id, wavPath, Path.GetFileName(wavPath), "", repId, topicId, voiceNote: true, videoNote: false, forceDocument: false, null);
            OnIncomingMessage(sent);
        }
        catch (Exception ex)
        {
            System.Windows.MessageBox.Show(this, ex.Message, "Ошибка отправки голосового", MessageBoxButton.OK, MessageBoxImage.Warning);
        }
    }

    private void CancelVoiceRecording()
    {
        _voiceRecorder.StopAndDiscard();
        ResetVoiceButtonUi();
        _typingIndicatorText.Text = _activeTab?.TypingText ?? "";
    }

    private void ResetVoiceButtonUi()
    {
        _voiceRecordBtn.Content = "🎙 Голос";
        _voiceRecordBtn.MinWidth = 82;
        _voiceCancelBtn.Visibility = Visibility.Collapsed;
        _typingIndicatorText.Text = _activeTab?.TypingText ?? "";
    }

    private async Task PlayOrOpenAudioAsync(string chatId, int msgId)
    {
        var media = await _tg.ResolveMessageMediaAsync(chatId, msgId, thumb: false);
        if (media is null || !File.Exists(media.FilePath)) return;

        if (_voicePlayback.IsPlaying(media.FilePath) || _playingAudioPath == media.FilePath)
        {
            _voicePlayback.Stop();
            _audioPlayer.Stop();
            _playingAudioPath = "";
            return;
        }

        // First try Media Foundation -> selected WaveOut device (handles .ogg Opus/Vorbis, .mp3, .m4a, .wav!)
        if (_voicePlayback.TryPlayFile(media.FilePath, _settings.AudioOutputDevice, Math.Clamp(_settings.SoundVolume, 0.1, 1.0)))
        {
            _playingAudioPath = media.FilePath;
            return;
        }

        var ext = Path.GetExtension(media.FilePath).ToLowerInvariant();
        if (ext is ".mp3" or ".wav" or ".m4a")
        {
            _audioPlayer.Open(new Uri(media.FilePath));
            _audioPlayer.Volume = Math.Clamp(_settings.SoundVolume, 0.1, 1.0);
            _audioPlayer.Play();
            _playingAudioPath = media.FilePath;
        }
        else
        {
            try { Process.Start(new ProcessStartInfo(media.FilePath) { UseShellExecute = true }); } catch { }
        }
    }

    private async Task LoadForumTopicsForActiveTabAsync()
    {
        if (_activeTab is null) return;
        _forumTopicsPanel.Children.Clear();
        var topics = await _tg.GetForumTopicsAsync(_activeTab.Dialog.Id);
        if (topics.Count == 0)
        {
            _forumTopicsPanel.Visibility = Visibility.Collapsed;
            return;
        }
        _forumTopicsPanel.Visibility = Visibility.Visible;
        foreach (var t in topics)
        {
            var tb = new IcqButton(_theme, "small")
            {
                Content = t.UnreadCount > 0 ? $"{t.Title} ({t.UnreadCount})" : t.Title,
                Height = 20,
                Margin = new Thickness(0, 0, 4, 2),
                FontSize = 10
            };
            var tid = t.Id;
            tb.Click += async (_, _) =>
            {
                _activeTab.TopicId = tid;
                await LoadInitialMessagesForActiveTabAsync();
            };
            _forumTopicsPanel.Children.Add(tb);
        }
    }

    private async Task SearchInCurrentChatAsync()
    {
        if (_activeTab is null) return;
        var q = _chatSearchBox.Text.Trim();
        if (string.IsNullOrEmpty(q))
        {
            RenderMessagesForActiveTab(scrollToUnreadDivider: false);
            return;
        }
        var found = await _tg.SearchMessagesAsync(_activeTab.Dialog.Id, q);
        _activeTab.Messages = found.OrderBy(m => m.Id).ToList();
        _activeTab.HasMoreNewer = true;
        RenderMessagesForActiveTab(scrollToUnreadDivider: false);
    }

    private async Task ToggleCurrentChatMuteAsync()
    {
        if (_activeTab is null) return;
        var d = _activeTab.Dialog;
        bool next = !d.Muted;
        await _tg.SetChatMutedAsync(d.Id, next);
        _activeTab.Dialog = d with { Muted = next };
        _muteToggleBtn.Content = next ? "Без звука" : "Звук вкл.";
    }

    private void UpdateReplyBanner()
    {
        if (_activeTab?.Editing is { } ed)
        {
            _replyBannerText.Text = $"Редактирование: {ed.Text}";
            _replyBanner.Visibility = Visibility.Visible;
        }
        else if (_activeTab?.ReplyTo is { } rep)
        {
            _replyBannerText.Text = $"Ответ для {rep.SenderName}: {rep.Text}";
            _replyBanner.Visibility = Visibility.Visible;
        }
        else
        {
            _replyBanner.Visibility = Visibility.Collapsed;
        }
    }

    private void ClearReplyAndEdit()
    {
        if (_activeTab is null) return;
        _activeTab.ReplyTo = null;
        _activeTab.Editing = null;
        UpdateReplyBanner();
    }

    private static readonly string[] QuickReactionEmojis = ["👍", "❤️", "🔥", "😂", "😮", "😢", "👏", "⚡", "👎", "🎉"];

    private FrameworkElement BuildRichBlocksElement(string chatId, int msgId, List<RichBlockDto> blocks)
    {
        var sp = new StackPanel { Margin = new Thickness(0, 3, 0, 2) };
        foreach (var b in blocks)
        {
            if (b.Kind == "divider")
            {
                sp.Children.Add(new Border { Height = 1, Background = IcqPalette.BorderSoftBrush, Margin = new Thickness(0, 4, 0, 4) });
                continue;
            }
            if (b.Kind is "photo" or "video" or "document" && long.TryParse(b.MediaId, out var mediaId) && mediaId != 0)
            {
                var holder = new StackPanel { Margin = new Thickness(0, 2, 0, 3) };
                if (b.IsPhoto)
                {
                    var img = new WpfImage { MaxWidth = 260, MaxHeight = 190, Stretch = Stretch.Uniform, HorizontalAlignment = System.Windows.HorizontalAlignment.Left, Cursor = System.Windows.Input.Cursors.Hand };
                    WpfMediaCache.AttachAsync(img, () => _tg.ResolveRichMediaAsync(mediaId, true, false), 480);
                    img.MouseLeftButtonUp += (_, e) =>
                    {
                        e.Handled = true;
                        MediaLightboxWindow.ShowItems(this, [new LightboxMediaItem("photo", null, prog => _tg.ResolveRichMediaAsync(mediaId, true, false, prog))], 0);
                    };
                    holder.Children.Add(img);
                }
                else
                {
                    var btn = new IcqButton(_theme, "small")
                    {
                        Content = string.IsNullOrWhiteSpace(b.Text) ? (b.Kind == "video" ? "▶ Открыть видео" : "📎 Открыть файл") : b.Text,
                        HorizontalAlignment = System.Windows.HorizontalAlignment.Left
                    };
                    var st = new TextBlock { FontFamily = IcqPalette.IcqFont, FontSize = 9.5, Foreground = IcqPalette.TealTextBrush, Visibility = Visibility.Collapsed };
                    btn.Click += async (_, _) =>
                    {
                        st.Visibility = Visibility.Visible;
                        st.Text = "Загрузка: 0%...";
                        var prog = new Progress<(long Downloaded, long Total)>(p =>
                        {
                            var pct = p.Total > 0 ? (int)Math.Clamp(p.Downloaded * 100 / p.Total, 0, 100) : 0;
                            Dispatcher.BeginInvoke(() => st.Text = $"Загрузка: {pct}% ({IcqPalette.FormatBytes(p.Downloaded)})");
                        });
                        var f = await _tg.ResolveRichMediaAsync(mediaId, false, false, prog);
                        if (f is not null && File.Exists(f.FilePath))
                        {
                            st.Text = "Готово";
                            if (b.Kind == "video")
                                MediaLightboxWindow.ShowVideo(this, f.FilePath);
                            else
                                try { Process.Start(new ProcessStartInfo(f.FilePath) { UseShellExecute = true }); } catch { }
                        }
                    };
                    holder.Children.Add(btn);
                    holder.Children.Add(st);
                }
                sp.Children.Add(holder);
                continue;
            }
            if (b.Kind == "button_row" && b.Buttons is { Count: > 0 })
            {
                sp.Children.Add(BuildButtonRowPanel(chatId, msgId, b.Buttons));
                continue;
            }
            if (!string.IsNullOrWhiteSpace(b.Text))
            {
                var txt = new TextBlock
                {
                    Text = b.Text,
                    FontFamily = b.Kind == "code" ? new System.Windows.Media.FontFamily("Consolas") : IcqPalette.IcqFont,
                    FontSize = b.Kind is "title" or "header" ? 12.5 : 11,
                    FontWeight = b.Kind is "title" or "subtitle" or "header" ? FontWeights.Bold : FontWeights.Normal,
                    Foreground = IcqPalette.DarkTextBrush,
                    TextWrapping = TextWrapping.Wrap,
                    Margin = new Thickness(0, 1, 0, 2)
                };
                if (b.Kind is "quote" or "code")
                {
                    sp.Children.Add(new Border
                    {
                        BorderBrush = IcqPalette.BorderSoftBrush,
                        BorderThickness = new Thickness(b.Kind == "quote" ? 2 : 1, b.Kind == "quote" ? 0 : 1, b.Kind == "quote" ? 0 : 1, b.Kind == "quote" ? 0 : 1),
                        Background = IcqPalette.CardBgBrush,
                        Padding = new Thickness(6, 3, 6, 3),
                        Margin = new Thickness(0, 2, 0, 2),
                        Child = txt
                    });
                }
                else
                {
                    sp.Children.Add(txt);
                }
            }
        }
        return sp;
    }

    private FrameworkElement BuildInlineMarkupElement(string chatId, int msgId, ReplyMarkupDto markup)
    {
        var panel = new StackPanel { Margin = new Thickness(0, 4, 0, 1) };
        foreach (var row in markup.Rows)
        {
            if (row.Count == 0) continue;
            panel.Children.Add(BuildButtonRowPanel(chatId, msgId, row));
        }
        return panel;
    }

    private FrameworkElement BuildButtonRowPanel(string chatId, int msgId, List<KeyboardButtonDto> row)
    {
        var ug = new System.Windows.Controls.Primitives.UniformGrid { Columns = Math.Max(1, row.Count), Margin = new Thickness(0, 1, 0, 1) };
        foreach (var btn in row)
            ug.Children.Add(CreateStyledBotButton(chatId, msgId, btn));
        return ug;
    }

    private WpfButton CreateStyledBotButton(string chatId, int msgId, KeyboardButtonDto b)
    {
        MediaColor bg = b.StyleKind switch
        {
            "success" => MediaColor.FromRgb(0x35, 0x88, 0x47),
            "danger" => MediaColor.FromRgb(0xC2, 0x3D, 0x3D),
            "primary" => MediaColor.FromRgb(0x1E, 0x6F, 0xB8),
            _ => MediaColor.FromRgb(0xE8, 0xF2, 0xFB)
        };
        MediaColor fg = b.StyleKind is "success" or "danger" or "primary" ? Colors.White : IcqPalette.DarkText;
        MediaColor bd = b.StyleKind switch
        {
            "success" => MediaColor.FromRgb(0x27, 0x6E, 0x37),
            "danger" => MediaColor.FromRgb(0x99, 0x2B, 0x2B),
            "primary" => MediaColor.FromRgb(0x16, 0x56, 0x8F),
            _ => MediaColor.FromRgb(0x98, 0xBC, 0xD9)
        };

        var btn = new WpfButton
        {
            Content = new TextBlock
            {
                Text = b.Kind == "url" ? $"{b.Text} ↗" : b.Text,
                FontFamily = IcqPalette.IcqFont,
                FontSize = 10.5,
                FontWeight = FontWeights.SemiBold,
                TextTrimming = TextTrimming.CharacterEllipsis
            },
            Foreground = IcqPalette.FreezeBrush(fg),
            Background = IcqPalette.FreezeBrush(bg),
            BorderBrush = IcqPalette.FreezeBrush(bd),
            BorderThickness = new Thickness(1),
            Padding = new Thickness(6, 4, 6, 4),
            Margin = new Thickness(1.5),
            MinHeight = 24,
            Cursor = System.Windows.Input.Cursors.Hand,
            IsEnabled = b.Kind != "disabled"
        };
        var captured = b;
        btn.Click += async (_, _) => await ClickInlineButtonVisualAsync(chatId, msgId, captured);
        return btn;
    }

    private async Task ClickInlineButtonVisualAsync(string chatId, int msgId, KeyboardButtonDto b)
    {
        try
        {
            if (b.Kind == "copy")
            {
                try { System.Windows.Clipboard.SetText(b.CopyText ?? b.Text); } catch { }
                _typingIndicatorText.Text = "Скопировано в буфер";
                return;
            }
            if (b.Kind == "url" && !string.IsNullOrEmpty(b.Url))
            {
                try { Process.Start(new ProcessStartInfo(b.Url) { UseShellExecute = true }); } catch { }
                return;
            }
            if (b.Kind == "reply" && _activeTab is not null)
            {
                var sent = await _tg.SendMessageAsync(_activeTab.Dialog.Id, b.Text, _activeTab.ReplyTo?.Id, _activeTab.TopicId);
                ClearReplyAndEdit();
                OnIncomingMessage(sent);
                return;
            }
            var toast = await _tg.ClickInlineButtonAsync(chatId, msgId, b);
            if (!string.IsNullOrWhiteSpace(toast))
                _typingIndicatorText.Text = toast;
        }
        catch (Exception ex)
        {
            _typingIndicatorText.Text = ex.Message;
        }
    }

    private void RefreshReplyKeyboardPanel()
    {
        _replyKeyboardPanel.Children.Clear();
        if (_activeTab is null)
        {
            _replyKeyboardPanel.Visibility = Visibility.Collapsed;
            return;
        }
        var markupMsg = _activeTab.Messages.LastOrDefault(m => m.ReplyMarkup is { IsInline: false });
        if (markupMsg?.ReplyMarkup is not { IsInline: false, Rows.Count: > 0 } rk)
        {
            _replyKeyboardPanel.Visibility = Visibility.Collapsed;
            return;
        }
        _replyKeyboardPanel.Visibility = Visibility.Visible;
        foreach (var row in rk.Rows)
        {
            foreach (var b in row)
            {
                var btn = new IcqButton(_theme, "small")
                {
                    Content = b.Text,
                    Margin = new Thickness(0, 0, 4, 3),
                    Padding = new Thickness(8, 2, 8, 2),
                    FontFamily = IcqPalette.IcqFont,
                    FontSize = 10.5
                };
                var textToSend = b.Text;
                btn.Click += async (_, _) =>
                {
                    if (_activeTab is null) return;
                    var sent = await _tg.SendMessageAsync(_activeTab.Dialog.Id, textToSend, topicId: _activeTab.TopicId);
                    OnIncomingMessage(sent);
                };
                _replyKeyboardPanel.Children.Add(btn);
            }
        }
    }

    private static WpfButton CreateMessageMiniActionBtn(string label, string tip, RoutedEventHandler? onClick)
    {
        var b = new WpfButton
        {
            Content = label,
            ToolTip = tip,
            FontFamily = IcqPalette.IcqFont,
            FontSize = 9.5,
            Foreground = IcqPalette.TealTextBrush,
            Background = System.Windows.Media.Brushes.Transparent,
            BorderThickness = new Thickness(0),
            Padding = new Thickness(3, 0, 3, 0),
            Margin = new Thickness(2, 0, 0, 0),
            Cursor = System.Windows.Input.Cursors.Hand,
            VerticalAlignment = VerticalAlignment.Center
        };
        if (onClick is not null) b.Click += onClick;
        return b;
    }

    private void ShowQuickReactionMenu(WpfButton anchor, MessageDto m)
    {
        var cm = new WpfContextMenu();
        foreach (var em in QuickReactionEmojis)
        {
            var mi = new WpfMenuItem { Header = em, FontFamily = IcqPalette.IcqFont, FontSize = 14 };
            var cap = em;
            mi.Click += async (_, _) => await _tg.SendReactionAsync(m.ChatId, m.Id, cap);
            cm.Items.Add(mi);
        }
        cm.PlacementTarget = anchor;
        cm.IsOpen = true;
    }

    private Task ForwardMessageAsync(MessageDto m) => ForwardMessagesAsync(m.ChatId, [m.Id]);

    private async Task ForwardMessagesAsync(string chatId, List<int> msgIds)
    {
        try
        {
            var dialogs = _dialogsProvider?.Invoke() ?? (await _tg.RefreshDialogsAsync(200)).Dialogs;
            if (dialogs.Count == 0) return;
            var picker = new ForwardTargetWindow(_theme, dialogs, this);
            if (picker.ShowDialog() != true || picker.SelectedTarget is null) return;
            var sent = await _tg.ForwardMessagesAsync(chatId, picker.SelectedTarget.Id, msgIds);
            foreach (var sm in sent)
                OnIncomingMessage(sm);
            _typingIndicatorText.Text = $"Переслано в {picker.SelectedTarget.Title}";
        }
        catch (Exception ex)
        {
            System.Windows.MessageBox.Show(this, ex.Message, "Ошибка пересылки", MessageBoxButton.OK, MessageBoxImage.Warning);
        }
    }

    private Task OpenCurrentChatInfoAsync()
    {
        if (_activeTab is null) return Task.CompletedTask;
        var win = new ChatInfoWindow(_theme, _tg, _activeTab.Dialog.Id, _activeTab.Dialog.Title);
        win.OpenDirectChatRequested += d => OpenDirectChatRequested?.Invoke(d);
        win.Show();
        return Task.CompletedTask;
    }

    private async Task DownloadAndOpenMessageMediaWithProgressAsync(string chatId, int msgId, long knownSize, TextBlock statusLbl, System.Windows.Controls.ProgressBar bar, string titlePrefix, bool openInLightbox = false)
    {
        var key = $"{chatId}:{msgId}";
        if (!_downloadingMediaKeys.Add(key)) return;
        try
        {
            statusLbl.Text = $"{titlePrefix}: подготовка загрузки...";
            bar.Visibility = Visibility.Visible;
            bar.Value = 0;

            var progress = new Progress<(long Downloaded, long Total)>(p =>
            {
                long total = p.Total > 0 ? p.Total : knownSize;
                int pct = total > 0 ? (int)Math.Clamp(p.Downloaded * 100 / total, 0, 100) : 0;
                Dispatcher.BeginInvoke(() =>
                {
                    bar.Value = pct;
                    statusLbl.Text = total > 0
                        ? $"Загрузка: {pct}% ({IcqPalette.FormatBytes(p.Downloaded)} / {IcqPalette.FormatBytes(total)})"
                        : $"Загрузка: {IcqPalette.FormatBytes(p.Downloaded)}";
                });
            });

            var full = await _tg.ResolveMessageMediaAsync(chatId, msgId, thumb: false, progress);
            if (full is not null && File.Exists(full.FilePath))
            {
                bar.Value = 100;
                statusLbl.Text = $"{titlePrefix} загружен ({IcqPalette.FormatBytes(knownSize)}) — открыть";
                if (openInLightbox)
                    MediaLightboxWindow.ShowVideo(this, full.FilePath);
                else
                    try { Process.Start(new ProcessStartInfo(full.FilePath) { UseShellExecute = true }); } catch { }
            }
            else
            {
                statusLbl.Text = "Не удалось загрузить файл — повторите попытку";
            }
        }
        catch (Exception ex)
        {
            statusLbl.Text = $"Ошибка: {ex.Message}";
        }
        finally
        {
            _downloadingMediaKeys.Remove(key);
        }
    }

    private static BitmapSource? DecodeStrippedThumb(string? dataUrl)
    {
        if (string.IsNullOrEmpty(dataUrl)) return null;
        int idx = dataUrl.IndexOf(',');
        if (idx < 0 || idx + 1 >= dataUrl.Length) return null;
        try { return WpfMediaCache.LoadBytes(Convert.FromBase64String(dataUrl[(idx + 1)..])); }
        catch { return null; }
    }

    private static string FormatPeerSubtitle(DialogDto d, string? typing)
    {
        if (!string.IsNullOrEmpty(typing)) return typing;
        if (d.Kind == "saved") return "Избранные сообщения";
        if (d.Kind is "channel" or "group" or "supergroup" or "forum")
            return d.ParticipantsCount is > 0 ? $"Участников: {d.ParticipantsCount}" : (string.IsNullOrEmpty(d.Username) ? d.Kind : $"@{d.Username}");
        return d.Status == "online" ? "в сети"
             : d.Status == "recently" ? "был(а) недавно"
             : !string.IsNullOrEmpty(d.Username) ? $"@{d.Username}"
             : "не в сети";
    }

    private static string FormatSize(long bytes)
    {
        if (bytes < 1024) return $"{bytes} B";
        if (bytes < 1024 * 1024) return $"{bytes / 1024.0:0.0} KB";
        return $"{bytes / (1024.0 * 1024.0):0.0} MB";
    }
}
