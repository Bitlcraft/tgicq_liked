using System.Diagnostics;
using System.IO;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;
using ICQ6Telegram.BoxelyRuntime;
using ICQ6Telegram.Config;
using ICQ6Telegram.Telegram;
using MediaColor = System.Windows.Media.Color;
using WpfButton = System.Windows.Controls.Button;
using WpfCheckBox = System.Windows.Controls.CheckBox;
using WpfComboBox = System.Windows.Controls.ComboBox;
using WpfImage = System.Windows.Controls.Image;
using WpfPasswordBox = System.Windows.Controls.PasswordBox;
using WpfTextBox = System.Windows.Controls.TextBox;

namespace ICQ6Telegram.Desktop;

/// <summary>
/// Authentic ICQ 6 Owner Preferences dialog modeled strictly on OwnerPrefsDlg.box / OwnerPrefsDlg.style.box.
/// Features ICQ 6 grouped sidebar tabs, Prefernces/ic-* icons, blue-bordered section headers,
/// bg-flower watermark, Autostart, Audio Input/Output & Camera selection with mic level meter,
/// SOCKS5 / HTTP / MTProto Proxy settings with live test, Sounds, Notifications, and Chat settings.
/// </summary>
public sealed class PreferencesWindow : Window
{
    private sealed record NavTabMeta(string Key, string Label, string IconRel, string PressIconRel, Border RowBorder, TextBlock LabelText, WpfImage IconImg);
    private sealed record ChoiceItem(string Key, string Label);

    private readonly BoxelyEngine _theme;
    private readonly AppPaths _paths;
    private readonly AppSettings _settings;
    private readonly Action<string, double?> _previewSound;
    private readonly Action _previewToast;
    private readonly Func<Task>? _reconnectProxy;

    private readonly IcqWindowFrameDecorator _frame;
    private readonly StackPanel _navContainer;
    private readonly StackPanel _contentStack;
    private readonly List<NavTabMeta> _navTabs = [];
    private readonly List<(string Key, FrameworkElement Panel)> _tabPanels = [];
    private string _activeTab = "general";

    // General & Autostart
    private WpfCheckBox _autoStartCheck = null!;
    private WpfCheckBox _startMinimizedCheck = null!;
    private WpfComboBox _dockModeCombo = null!;

    // Sounds
    private WpfCheckBox _soundEnabledCheck = null!;
    private Slider _volumeSlider = null!;
    private TextBlock _volumeLabel = null!;
    private WpfCheckBox _soundOnlyUnfocusedCheck = null!;
    private WpfCheckBox _sndIncomingMsgCheck = null!;
    private WpfCheckBox _sndIncomingGroupCheck = null!;
    private WpfCheckBox _sndOutgoingMsgCheck = null!;
    private WpfCheckBox _sndIncomingCallCheck = null!;
    private WpfCheckBox _sndSignInCheck = null!;
    private WpfCheckBox _sndFileDoneCheck = null!;

    // Notifications
    private WpfCheckBox _toasterEnabledCheck = null!;
    private WpfCheckBox _notifyFocusedCheck = null!;

    // Messages & View
    private WpfCheckBox _sendOnEnterCheck = null!;
    private WpfCheckBox _stealthReadCheck = null!;
    private WpfComboBox _fontFamilyCombo = null!;
    private WpfComboBox _fontSizeCombo = null!;

    // Audio Input/Output & Camera
    private WpfComboBox _micCombo = null!;
    private WpfComboBox _speakerCombo = null!;
    private WpfComboBox _cameraCombo = null!;
    private System.Windows.Controls.ProgressBar _micMeterBar = null!;
    private IcqButton _micTestBtn = null!;
    private TextBlock _avStatusText = null!;
    private readonly VoiceRecorderService _micMonitor = new();
    private bool _monitoringMic;

    // Network & Proxy
    private WpfComboBox _proxyTypeCombo = null!;
    private WpfTextBox _proxyHostBox = null!;
    private WpfTextBox _proxyPortBox = null!;
    private WpfTextBox _proxyUserBox = null!;
    private WpfPasswordBox _proxyPassBox = null!;
    private WpfTextBox _proxyMtprotoBox = null!;
    private TextBlock _proxyStatusText = null!;

    // Privacy & Data
    private TextBlock _cacheStatusText = null!;

    public event Action? SettingsApplied;

    public PreferencesWindow(
        BoxelyEngine theme,
        AppPaths paths,
        AppSettings settings,
        Action<string, double?> previewSound,
        Action previewToast,
        Func<Task>? reconnectProxy = null)
    {
        _theme = theme;
        _paths = paths;
        _settings = settings;
        _previewSound = previewSound;
        _previewToast = previewToast;
        _reconnectProxy = reconnectProxy;

        Title = theme.T("ownerPrefsDlg.Title", "Параметры");
        Width = 585;
        Height = 525;
        MinWidth = 520;
        MinHeight = 440;
        WindowStyle = WindowStyle.None;
        AllowsTransparency = true;
        Background = System.Windows.Media.Brushes.Transparent;
        WindowStartupLocation = WindowStartupLocation.CenterScreen;

        var root = new Grid();
        root.RowDefinitions.Add(new RowDefinition { Height = new GridLength(50) });
        root.RowDefinitions.Add(new RowDefinition { Height = new GridLength(1, GridUnitType.Star) });

        // Top Bar with authentic win-icon-prefrences.png
        var topBar = new Grid { Height = 50, Background = System.Windows.Media.Brushes.Transparent };
        topBar.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
        topBar.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
        topBar.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
        topBar.MouseLeftButtonDown += (_, e) => { if (e.ChangedButton == MouseButton.Left) try { DragMove(); } catch { } };

        var icon = new WpfImage
        {
            Source = theme.GetBitmap("Common/IcqIcons/WindowsIcons/win-icon-prefrences.png")
                     ?? theme.GetBitmap("Common/IcqIcons/WindowsIcons/win-icon-default.png"),
            Width = 18,
            Height = 18,
            Margin = new Thickness(12, 10, 8, 0),
            VerticalAlignment = VerticalAlignment.Top
        };
        Grid.SetColumn(icon, 0);

        var titleTxt = new TextBlock
        {
            Text = $"{theme.T("ownerPrefsDlg.Title", "Параметры")} — ICQ 6 Telegram",
            FontFamily = IcqPalette.IcqFont,
            FontSize = 12.5,
            FontWeight = FontWeights.Bold,
            Foreground = System.Windows.Media.Brushes.White,
            Margin = new Thickness(0, 11, 8, 0),
            VerticalAlignment = VerticalAlignment.Top
        };
        Grid.SetColumn(titleTxt, 1);

        var capCtrls = new StackPanel
        {
            Orientation = System.Windows.Controls.Orientation.Horizontal,
            Margin = new Thickness(0, 10, 8, 0),
            VerticalAlignment = VerticalAlignment.Top
        };
        capCtrls.Children.Add(IcqCaptionButtonFactory.Create(theme, "close", "Закрыть", (_, _) => Close()));
        Grid.SetColumn(capCtrls, 2);

        topBar.Children.Add(icon);
        topBar.Children.Add(titleTxt);
        topBar.Children.Add(capCtrls);
        Grid.SetRow(topBar, 0);
        root.Children.Add(topBar);

        // Body (OwnerPrefsDlg.box layout)
        var body = new Grid { Margin = new Thickness(9, 2, 9, 9) };
        body.RowDefinitions.Add(new RowDefinition { Height = new GridLength(1, GridUnitType.Star) });
        body.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto });

        var split = new Grid();
        split.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(154) });
        split.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });

        // Left Sidebar styled with Preferences/tab-top.png + tabs-background.png
        var sidebarOuter = new Border
        {
            BorderBrush = IcqPalette.FreezeBrush(MediaColor.FromRgb(0x6D, 0xAF, 0xBE)),
            BorderThickness = new Thickness(1),
            CornerRadius = new CornerRadius(3),
            Margin = new Thickness(0, 0, 8, 0),
            Background = new LinearGradientBrush(
                MediaColor.FromRgb(0xEA, 0xFB, 0xEE),
                MediaColor.FromRgb(0xC9, 0xEF, 0xDB), 90)
        };
        var sidebarGrid = new Grid();
        sidebarGrid.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto });
        sidebarGrid.RowDefinitions.Add(new RowDefinition { Height = new GridLength(1, GridUnitType.Star) });
        sidebarGrid.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto });

        if (theme.GetBitmap("Preferences/tab-top.png") is { } topStrip)
        {
            var topImg = new WpfImage { Source = topStrip, Height = 12, Stretch = Stretch.Fill };
            Grid.SetRow(topImg, 0);
            sidebarGrid.Children.Add(topImg);
        }

        _navContainer = new StackPanel { Margin = new Thickness(2, 2, 2, 4) };
        Grid.SetRow(_navContainer, 1);
        sidebarGrid.Children.Add(_navContainer);

        if (theme.GetBitmap("Preferences/top-grid-pre.png") is { } botStrip)
        {
            var botImg = new WpfImage { Source = botStrip, Height = 10, Stretch = Stretch.Fill, Opacity = 0.7 };
            Grid.SetRow(botImg, 2);
            sidebarGrid.Children.Add(botImg);
        }

        sidebarOuter.Child = sidebarGrid;
        Grid.SetColumn(sidebarOuter, 0);
        split.Children.Add(sidebarOuter);

        // Right Content Area with faint Common/bg-flower.png watermark + cl-border-frame
        var contentHost = new Border
        {
            BorderBrush = IcqPalette.BorderSoftBrush,
            BorderThickness = new Thickness(1),
            CornerRadius = new CornerRadius(3),
            Background = System.Windows.Media.Brushes.White,
            ClipToBounds = true
        };
        var contentLayer = new Grid();
        if (theme.GetBitmap("Common/bg-flower.png") is { } bgFlower)
        {
            contentLayer.Children.Add(new WpfImage
            {
                Source = bgFlower,
                Width = 220,
                Height = 270,
                Stretch = Stretch.Uniform,
                HorizontalAlignment = System.Windows.HorizontalAlignment.Right,
                VerticalAlignment = VerticalAlignment.Bottom,
                Opacity = 0.14,
                IsHitTestVisible = false,
                Margin = new Thickness(0, 0, -18, -22)
            });
        }
        var contentScroll = new ScrollViewer
        {
            VerticalScrollBarVisibility = ScrollBarVisibility.Auto,
            Background = System.Windows.Media.Brushes.Transparent
        };
        _contentStack = new StackPanel { Margin = new Thickness(12, 8, 12, 10) };
        contentScroll.Content = _contentStack;
        contentLayer.Children.Add(contentScroll);
        contentHost.Child = contentLayer;
        Grid.SetColumn(contentHost, 1);
        split.Children.Add(contentHost);

        Grid.SetRow(split, 0);
        body.Children.Add(split);

        // Bottom Buttons bar
        var bottomBar = new Grid { Margin = new Thickness(0, 8, 0, 0) };
        bottomBar.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
        bottomBar.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });

        var resetBtn = new IcqButton(theme, "small") { Content = "По умолчанию", HorizontalAlignment = System.Windows.HorizontalAlignment.Left };
        resetBtn.Click += (_, _) => ResetDefaultsToUi();
        Grid.SetColumn(resetBtn, 0);

        var okCancelRow = new StackPanel { Orientation = System.Windows.Controls.Orientation.Horizontal };
        var okBtn = new IcqButton(theme, "main") { Content = "ОК", MinWidth = 76, Height = 23, Margin = new Thickness(0, 0, 6, 0) };
        okBtn.Click += async (_, _) =>
        {
            bool proxyChanged = IsProxyConfigModified();
            ApplyUiToSettings();
            if (proxyChanged && _reconnectProxy is not null)
                await _reconnectProxy();
            Close();
        };
        var applyBtn = new IcqButton(theme, "small") { Content = "Применить", MinWidth = 78, Height = 23, Margin = new Thickness(0, 0, 6, 0) };
        applyBtn.Click += async (_, _) =>
        {
            bool proxyChanged = IsProxyConfigModified();
            ApplyUiToSettings();
            if (proxyChanged && _reconnectProxy is not null)
                await _reconnectProxy();
        };
        var cancelBtn = new IcqButton(theme, "small") { Content = "Отмена", MinWidth = 70, Height = 23 };
        cancelBtn.Click += (_, _) => Close();

        okCancelRow.Children.Add(okBtn);
        okCancelRow.Children.Add(applyBtn);
        okCancelRow.Children.Add(cancelBtn);
        Grid.SetColumn(okCancelRow, 1);

        bottomBar.Children.Add(resetBtn);
        bottomBar.Children.Add(okCancelRow);
        Grid.SetRow(bottomBar, 1);
        body.Children.Add(bottomBar);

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
        Closed += (_, _) => StopMicTest();
        Win32WindowHelper.AttachResizeBehavior(this, 8);

        _micMonitor.LevelChanged += lvl =>
        {
            try { Dispatcher.BeginInvoke(() => _micMeterBar.Value = lvl * 100.0); } catch { }
        };

        BuildTabs();
        LoadSettingsToUi(_settings);
        SelectTab("sounds");
    }

    public void SelectTab(string tabKey)
    {
        if (tabKey == "chat") tabKey = "messages";
        if (tabKey != "av") StopMicTest();
        _activeTab = tabKey;

        var pressBmp = _theme.GetBitmap("Preferences/tab-press.png");
        foreach (var t in _navTabs)
        {
            bool sel = t.Key == tabKey;
            t.RowBorder.Background = sel
                ? (pressBmp is not null ? new ImageBrush(pressBmp) { Stretch = Stretch.Fill } : IcqPalette.SelectedRowBrush)
                : System.Windows.Media.Brushes.Transparent;
            t.RowBorder.BorderBrush = sel ? IcqPalette.FreezeBrush(MediaColor.FromRgb(0x41, 0xA3, 0xB4)) : System.Windows.Media.Brushes.Transparent;
            t.LabelText.FontWeight = sel ? FontWeights.Bold : FontWeights.Normal;
            t.LabelText.Foreground = sel ? IcqPalette.DarkTextBrush : IcqPalette.TealTextBrush;
            t.IconImg.Source = _theme.GetBitmap(sel ? t.PressIconRel : t.IconRel) ?? _theme.GetBitmap(t.IconRel);
        }

        foreach (var (k, panel) in _tabPanels)
            panel.Visibility = k == tabKey ? Visibility.Visible : Visibility.Collapsed;
    }

    private void BuildTabs()
    {
        AddSidebarGroupHeader("Персонализация");
        AddNavTab("general", "Общие", "Common/IcqIcons/SpecificIcons/Prefernces/ic-General.png", "Common/IcqIcons/SpecificIcons/Prefernces/ic-General-press.png");
        AddNavTab("sounds", "Звуки и тема", "Common/IcqIcons/SpecificIcons/Prefernces/ic-Skin.png", "Common/IcqIcons/SpecificIcons/Prefernces/ic-Skin-press.png");
        AddNavTab("notifications", "Уведомления", "Common/IcqIcons/SpecificIcons/Prefernces/ic-Notifications.png", "Common/IcqIcons/SpecificIcons/Prefernces/ic-Notifications-press.png");
        AddNavTab("messages", "Сообщения", "Common/IcqIcons/SpecificIcons/Prefernces/ic-Message.png", "Common/IcqIcons/SpecificIcons/Prefernces/ic-Message-press.png");

        AddSidebarGroupHeader("Аудио, видео и сеть");
        AddNavTab("av", "Звук и камера", "Common/IcqIcons/SpecificIcons/Prefernces/ic-Advanced.png", "Common/IcqIcons/SpecificIcons/Prefernces/ic-Advanced-press.png");
        AddNavTab("proxy", "Соединение", "Common/IcqIcons/SpecificIcons/Prefernces/ic-Connection.png", "Common/IcqIcons/SpecificIcons/Prefernces/ic-Connection-press.png");
        AddNavTab("privacy", "Приватность", "Common/IcqIcons/SpecificIcons/Prefernces/ic-Privacy.png", "Common/IcqIcons/SpecificIcons/Prefernces/ic-Privacy-press.png");

        // Alias "chat" -> "messages" for compatibility
        _tabPanels.Add(("general", BuildGeneralPanel()));
        _tabPanels.Add(("sounds", BuildSoundsPanel()));
        _tabPanels.Add(("notifications", BuildNotificationsPanel()));
        _tabPanels.Add(("messages", BuildMessagesPanel()));
        _tabPanels.Add(("av", BuildAudioVideoPanel()));
        _tabPanels.Add(("proxy", BuildProxyPanel()));
        _tabPanels.Add(("privacy", BuildPrivacyPanel()));

        foreach (var (_, p) in _tabPanels)
            _contentStack.Children.Add(p);
    }

    private void AddSidebarGroupHeader(string title)
    {
        _navContainer.Children.Add(new Border
        {
            Background = IcqPalette.FreezeBrush(MediaColor.FromRgb(0xC6, 0xEC, 0xD7)),
            BorderBrush = IcqPalette.FreezeBrush(MediaColor.FromRgb(0x98, 0xCF, 0xB3)),
            BorderThickness = new Thickness(0, 1, 0, 1),
            Padding = new Thickness(7, 3, 4, 3),
            Margin = new Thickness(0, 4, 0, 2),
            Child = new TextBlock
            {
                Text = title,
                FontFamily = IcqPalette.IcqFont,
                FontSize = 10.5,
                FontWeight = FontWeights.Bold,
                Foreground = IcqPalette.FreezeBrush(MediaColor.FromRgb(0x0B, 0x4E, 0x8A))
            }
        });
    }

    private void AddNavTab(string key, string label, string iconRel, string pressIconRel)
    {
        var border = new Border
        {
            Height = 25,
            Padding = new Thickness(6, 2, 6, 2),
            Margin = new Thickness(1, 1, 1, 1),
            BorderThickness = new Thickness(1),
            CornerRadius = new CornerRadius(2),
            Cursor = System.Windows.Input.Cursors.Hand
        };
        var row = new StackPanel { Orientation = System.Windows.Controls.Orientation.Horizontal, VerticalAlignment = VerticalAlignment.Center };
        var img = new WpfImage
        {
            Source = _theme.GetBitmap(iconRel),
            Width = 16,
            Height = 16,
            Margin = new Thickness(0, 0, 6, 0),
            Stretch = Stretch.Uniform
        };
        var txt = new TextBlock
        {
            Text = label,
            FontFamily = IcqPalette.IcqFont,
            FontSize = 11,
            Foreground = IcqPalette.TealTextBrush,
            VerticalAlignment = VerticalAlignment.Center
        };
        row.Children.Add(img);
        row.Children.Add(txt);
        border.Child = row;

        border.MouseEnter += (_, _) =>
        {
            if (_activeTab != key)
                border.Background = IcqPalette.HoverRowBrush;
        };
        border.MouseLeave += (_, _) =>
        {
            if (_activeTab != key)
                border.Background = System.Windows.Media.Brushes.Transparent;
        };
        border.MouseLeftButtonUp += (_, _) => SelectTab(key);

        _navTabs.Add(new NavTabMeta(key, label, iconRel, pressIconRel, border, txt, img));
        _navContainer.Children.Add(border);
    }

    private FrameworkElement BuildGeneralPanel()
    {
        var sp = new StackPanel();
        sp.Children.Add(MakeIcqSectionHeader("Общие (Запуск Windows)"));

        _autoStartCheck = MakeCheck("Запускать ICQ 6 Telegram автоматически при входе в Windows");
        _startMinimizedCheck = MakeCheck("Запускать свёрнутым в системный трей (рядом с часами)");
        sp.Children.Add(_autoStartCheck);
        sp.Children.Add(_startMinimizedCheck);

        sp.Children.Add(MakeIcqSectionHeader("Список контактов и расположение"));
        var dRow = MakeLabeledRow("Прикрепление (Док):");
        _dockModeCombo = new WpfComboBox { Height = 23, FontFamily = IcqPalette.IcqFont, FontSize = 11, DisplayMemberPath = "Label" };
        _dockModeCombo.Items.Add(new ChoiceItem("none", "Свободное окно"));
        _dockModeCombo.Items.Add(new ChoiceItem("right", "Прикрепить к правому краю"));
        _dockModeCombo.Items.Add(new ChoiceItem("left", "Прикрепить к левому краю"));
        Grid.SetColumn(_dockModeCombo, 1);
        dRow.Children.Add(_dockModeCombo);
        sp.Children.Add(dRow);

        return sp;
    }

    private FrameworkElement BuildSoundsPanel()
    {
        var sp = new StackPanel();
        sp.Children.Add(MakeIcqSectionHeader("Звуковые эффекты ICQ 6"));

        _soundEnabledCheck = MakeCheck("Включить звуковые эффекты ICQ");
        sp.Children.Add(_soundEnabledCheck);

        var volRow = new Grid { Margin = new Thickness(0, 5, 0, 6) };
        volRow.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
        volRow.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
        volRow.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(42) });

        var lbl = new TextBlock { Text = "Громкость:", FontFamily = IcqPalette.IcqFont, FontSize = 11, VerticalAlignment = VerticalAlignment.Center, Margin = new Thickness(0, 0, 8, 0) };
        _volumeSlider = new Slider { Minimum = 0, Maximum = 100, TickFrequency = 5, IsSnapToTickEnabled = true, VerticalAlignment = VerticalAlignment.Center };
        _volumeLabel = new TextBlock { Text = "75%", FontFamily = IcqPalette.IcqFont, FontSize = 11, HorizontalAlignment = System.Windows.HorizontalAlignment.Right, VerticalAlignment = VerticalAlignment.Center };
        _volumeSlider.ValueChanged += (_, _) => _volumeLabel.Text = $"{(int)_volumeSlider.Value}%";
        Grid.SetColumn(lbl, 0);
        Grid.SetColumn(_volumeSlider, 1);
        Grid.SetColumn(_volumeLabel, 2);
        volRow.Children.Add(lbl);
        volRow.Children.Add(_volumeSlider);
        volRow.Children.Add(_volumeLabel);
        sp.Children.Add(volRow);

        _soundOnlyUnfocusedCheck = MakeCheck("Не воспроизводить звук, если нужный чат уже открыт и активен");
        sp.Children.Add(_soundOnlyUnfocusedCheck);

        sp.Children.Add(MakeIcqSectionHeader("События и проверка звуков (Default Scheme)"));
        _sndIncomingMsgCheck = AddSoundEventRow(sp, "Входящее личное сообщение / от бота", "IncomingIM");
        _sndIncomingGroupCheck = AddSoundEventRow(sp, "Входящее сообщение в группе / канале", "IncomingChat");
        _sndOutgoingMsgCheck = AddSoundEventRow(sp, "Звук отправки исходящего сообщения", "OutgoingIM");
        _sndIncomingCallCheck = AddSoundEventRow(sp, "Входящий звонок", "IncomingCall");
        _sndSignInCheck = AddSoundEventRow(sp, "Вход в сеть / запуск ICQ", "UserSignIn");
        _sndFileDoneCheck = AddSoundEventRow(sp, "Завершение скачивания файла / медиа", "FileTransferDone");

        return sp;
    }

    private WpfCheckBox AddSoundEventRow(StackPanel parent, string label, string soundKey)
    {
        var row = new Grid { Margin = new Thickness(0, 2, 0, 3) };
        row.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
        row.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });

        var cb = new WpfCheckBox
        {
            Content = new TextBlock { Text = label, FontFamily = IcqPalette.IcqFont, FontSize = 11, TextWrapping = TextWrapping.Wrap },
            VerticalAlignment = VerticalAlignment.Center
        };
        var playBtn = new IcqButton(_theme, "small")
        {
            Content = "▶ Тест",
            Height = 20,
            FontSize = 9.5,
            Padding = new Thickness(6, 0, 6, 0),
            Margin = new Thickness(8, 0, 0, 0),
            ToolTip = $"Прослушать звук {soundKey}"
        };
        playBtn.Click += (_, _) => _previewSound(soundKey, _volumeSlider.Value / 100.0);

        Grid.SetColumn(cb, 0);
        Grid.SetColumn(playBtn, 1);
        row.Children.Add(cb);
        row.Children.Add(playBtn);
        parent.Children.Add(row);
        return cb;
    }

    private FrameworkElement BuildNotificationsPanel()
    {
        var sp = new StackPanel();
        sp.Children.Add(MakeIcqSectionHeader("Всплывающие уведомления ICQ 6 (Toaster)"));

        _toasterEnabledCheck = MakeCheck("Показывать всплывающие окна о новых сообщениях");
        _notifyFocusedCheck = MakeCheck("Показывать уведомления даже если открыт текущий чат");
        sp.Children.Add(_toasterEnabledCheck);
        sp.Children.Add(_notifyFocusedCheck);

        sp.Children.Add(new TextBlock
        {
            Text = "Чаты, группы и каналы, заглушённые в Telegram, автоматически не выводят всплывающие окна и звуки.",
            FontFamily = IcqPalette.IcqFont,
            FontSize = 10.5,
            Foreground = IcqPalette.MutedTextBrush,
            TextWrapping = TextWrapping.Wrap,
            Margin = new Thickness(0, 4, 0, 10)
        });

        var testBtn = new IcqButton(_theme, "small") { Content = "Проверить уведомление и звук сейчас", HorizontalAlignment = System.Windows.HorizontalAlignment.Left };
        testBtn.Click += (_, _) => _previewToast();
        sp.Children.Add(testBtn);
        return sp;
    }

    private FrameworkElement BuildMessagesPanel()
    {
        var sp = new StackPanel();
        sp.Children.Add(MakeIcqSectionHeader("Окно сообщений и отправка"));

        _sendOnEnterCheck = MakeCheck("Отправлять сообщение по клавише Enter (Shift+Enter — новая строка)");
        _stealthReadCheck = MakeCheck("Не отмечать входящие прочитанными автоматически (Stealth Mode)");
        sp.Children.Add(_sendOnEnterCheck);
        sp.Children.Add(_stealthReadCheck);

        sp.Children.Add(MakeIcqSectionHeader("Шрифт переписки"));
        var fRow = MakeLabeledRow("Шрифт:");
        _fontFamilyCombo = new WpfComboBox { Height = 23, FontFamily = IcqPalette.IcqFont, FontSize = 11 };
        foreach (var ff in new[] { "Tahoma", "Segoe UI Emoji, Tahoma", "Segoe UI", "Arial" })
            _fontFamilyCombo.Items.Add(ff);
        Grid.SetColumn(_fontFamilyCombo, 1);
        fRow.Children.Add(_fontFamilyCombo);
        sp.Children.Add(fRow);

        var sRow = MakeLabeledRow("Размер шрифта:");
        _fontSizeCombo = new WpfComboBox { Height = 23, FontFamily = IcqPalette.IcqFont, FontSize = 11 };
        foreach (var sz in new[] { 10, 11, 12, 13, 14, 15, 16 })
            _fontSizeCombo.Items.Add(sz);
        Grid.SetColumn(_fontSizeCombo, 1);
        sRow.Children.Add(_fontSizeCombo);
        sp.Children.Add(sRow);
        return sp;
    }

    private FrameworkElement BuildAudioVideoPanel()
    {
        var sp = new StackPanel();
        sp.Children.Add(MakeIcqSectionHeader("Устройства ввода и вывода звука"));

        var micRow = MakeLabeledRow("Микрофон (ввод):");
        _micCombo = new WpfComboBox { Height = 23, FontFamily = IcqPalette.IcqFont, FontSize = 11, DisplayMemberPath = "Label" };
        Grid.SetColumn(_micCombo, 1);
        micRow.Children.Add(_micCombo);
        sp.Children.Add(micRow);

        var meterGrid = new Grid { Margin = new Thickness(0, 4, 0, 8) };
        meterGrid.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
        meterGrid.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });

        _micTestBtn = new IcqButton(_theme, "small") { Content = "🎙 Проверить микрофон", Height = 22, FontSize = 10, HorizontalAlignment = System.Windows.HorizontalAlignment.Left, Margin = new Thickness(0, 0, 4, 0) };
        _micTestBtn.Click += (_, _) => ToggleMicTest();
        _micMeterBar = new System.Windows.Controls.ProgressBar
        {
            Minimum = 0,
            Maximum = 100,
            Height = 10,
            Foreground = IcqPalette.UnreadGreenBrush,
            Margin = new Thickness(6, 0, 0, 0),
            VerticalAlignment = VerticalAlignment.Center
        };
        Grid.SetColumn(_micTestBtn, 0);
        Grid.SetColumn(_micMeterBar, 1);
        meterGrid.Children.Add(_micTestBtn);
        meterGrid.Children.Add(_micMeterBar);
        sp.Children.Add(meterGrid);

        var spkRow = MakeLabeledRow("Динамики / вывод:");
        _speakerCombo = new WpfComboBox { Height = 23, FontFamily = IcqPalette.IcqFont, FontSize = 11, DisplayMemberPath = "Label" };
        Grid.SetColumn(_speakerCombo, 1);
        spkRow.Children.Add(_speakerCombo);
        sp.Children.Add(spkRow);

        var spkTestRow = new StackPanel { Orientation = System.Windows.Controls.Orientation.Horizontal, Margin = new Thickness(136, 3, 0, 8) };
        var testOutBtn = new IcqButton(_theme, "small") { Content = "▶ Проверить вывод звука", Height = 21, FontSize = 10 };
        testOutBtn.Click += (_, _) =>
        {
            _settings.AudioOutputDevice = (_speakerCombo.SelectedItem as ChoiceItem)?.Key ?? "";
            _previewSound("IncomingIM", _volumeSlider.Value / 100.0);
        };
        spkTestRow.Children.Add(testOutBtn);
        sp.Children.Add(spkTestRow);

        sp.Children.Add(MakeIcqSectionHeader("Камера (Видеозвонки)"));
        var camRow = MakeLabeledRow("Веб-камера:");
        _cameraCombo = new WpfComboBox { Height = 23, FontFamily = IcqPalette.IcqFont, FontSize = 11, DisplayMemberPath = "Label" };
        Grid.SetColumn(_cameraCombo, 1);
        camRow.Children.Add(_cameraCombo);
        sp.Children.Add(camRow);

        var refreshAvRow = new StackPanel { Orientation = System.Windows.Controls.Orientation.Horizontal, Margin = new Thickness(0, 6, 0, 4) };
        var refreshBtn = new IcqButton(_theme, "small") { Content = "🔄 Обновить список устройств", Height = 22, FontSize = 10.5 };
        refreshBtn.Click += (_, _) => PopulateAvDevices();
        refreshAvRow.Children.Add(refreshBtn);
        sp.Children.Add(refreshAvRow);

        _avStatusText = new TextBlock { FontFamily = IcqPalette.IcqFont, FontSize = 10, Foreground = IcqPalette.MutedTextBrush, TextWrapping = TextWrapping.Wrap, Margin = new Thickness(0, 2, 0, 0) };
        sp.Children.Add(_avStatusText);

        PopulateAvDevices();
        return sp;
    }

    private void PopulateAvDevices()
    {
        var curMic = (_micCombo.SelectedItem as ChoiceItem)?.Key ?? _settings.AudioInputDevice;
        var curSpk = (_speakerCombo.SelectedItem as ChoiceItem)?.Key ?? _settings.AudioOutputDevice;
        var curCam = (_cameraCombo.SelectedItem as ChoiceItem)?.Key ?? _settings.VideoCameraDevice;

        var mics = MediaDevicesHelper.GetAudioInputDevices();
        _micCombo.Items.Clear();
        _micCombo.Items.Add(new ChoiceItem("", "Системный микрофон по умолчанию"));
        foreach (var m in mics)
            _micCombo.Items.Add(new ChoiceItem(m.Id, m.IsDefault ? $"{m.Name} (По умолч.)" : m.Name));
        _micCombo.SelectedItem = _micCombo.Items.OfType<ChoiceItem>().FirstOrDefault(x => string.Equals(x.Key, curMic, StringComparison.OrdinalIgnoreCase)) ?? _micCombo.Items[0];

        var spks = MediaDevicesHelper.GetAudioOutputDevices();
        _speakerCombo.Items.Clear();
        _speakerCombo.Items.Add(new ChoiceItem("", "Системный вывод по умолчанию"));
        foreach (var s in spks)
            _speakerCombo.Items.Add(new ChoiceItem(s.Id, s.IsDefault ? $"{s.Name} (По умолч.)" : s.Name));
        _speakerCombo.SelectedItem = _speakerCombo.Items.OfType<ChoiceItem>().FirstOrDefault(x => string.Equals(x.Key, curSpk, StringComparison.OrdinalIgnoreCase)) ?? _speakerCombo.Items[0];

        var cams = MediaDevicesHelper.GetCameraDevices();
        _cameraCombo.Items.Clear();
        _cameraCombo.Items.Add(new ChoiceItem("", "Камера по умолчанию"));
        foreach (var c in cams)
            _cameraCombo.Items.Add(new ChoiceItem(c.MonikerName, c.Name));
        _cameraCombo.SelectedItem = _cameraCombo.Items.OfType<ChoiceItem>().FirstOrDefault(x => string.Equals(x.Key, curCam, StringComparison.OrdinalIgnoreCase)) ?? _cameraCombo.Items[0];

        _avStatusText.Text = $"Обнаружено: микрофонов — {mics.Count}, выводов — {spks.Count}, камер — {cams.Count}.";
    }

    private void ToggleMicTest()
    {
        if (_monitoringMic)
        {
            StopMicTest();
            return;
        }
        try
        {
            var devKey = (_micCombo.SelectedItem as ChoiceItem)?.Key ?? "";
            _micMonitor.StartMonitor(devKey);
            _monitoringMic = true;
            _micTestBtn.Content = "⏹ Остановить тест";
            _avStatusText.Text = "Микрофон активен — скажите что-нибудь, шкала должна двигаться.";
        }
        catch (Exception ex)
        {
            _monitoringMic = false;
            _avStatusText.Text = ex.Message;
        }
    }

    private void StopMicTest()
    {
        _monitoringMic = false;
        _micMonitor.StopAndDiscard();
        try
        {
            _micMeterBar.Value = 0;
            _micTestBtn.Content = "🎙 Проверить микрофон";
        }
        catch { }
    }

    private FrameworkElement BuildProxyPanel()
    {
        var sp = new StackPanel();
        sp.Children.Add(MakeIcqSectionHeader("Настройки соединения и прокси для Telegram"));

        var typeRow = MakeLabeledRow("Тип прокси:");
        _proxyTypeCombo = new WpfComboBox { Height = 23, FontFamily = IcqPalette.IcqFont, FontSize = 11, DisplayMemberPath = "Label" };
        _proxyTypeCombo.Items.Add(new ChoiceItem("none", "Нет (прямое подключение)"));
        _proxyTypeCombo.Items.Add(new ChoiceItem("socks5", "SOCKS5 прокси"));
        _proxyTypeCombo.Items.Add(new ChoiceItem("http", "HTTP CONNECT прокси"));
        _proxyTypeCombo.Items.Add(new ChoiceItem("mtproto", "Telegram MTProto прокси"));
        Grid.SetColumn(_proxyTypeCombo, 1);
        typeRow.Children.Add(_proxyTypeCombo);
        sp.Children.Add(typeRow);

        var hRow = MakeLabeledRow("Сервер / Хост:");
        _proxyHostBox = new WpfTextBox { Height = 23, FontSize = 11, Padding = new Thickness(5, 2, 5, 2) };
        Grid.SetColumn(_proxyHostBox, 1);
        hRow.Children.Add(_proxyHostBox);
        sp.Children.Add(hRow);

        var pRow = MakeLabeledRow("Порт:");
        _proxyPortBox = new WpfTextBox { Height = 23, FontSize = 11, Padding = new Thickness(5, 2, 5, 2), MaxLength = 5 };
        Grid.SetColumn(_proxyPortBox, 1);
        pRow.Children.Add(_proxyPortBox);
        sp.Children.Add(pRow);

        var uRow = MakeLabeledRow("Логин (SOCKS5/HTTP):");
        _proxyUserBox = new WpfTextBox { Height = 23, FontSize = 11, Padding = new Thickness(5, 2, 5, 2) };
        Grid.SetColumn(_proxyUserBox, 1);
        uRow.Children.Add(_proxyUserBox);
        sp.Children.Add(uRow);

        var pwRow = MakeLabeledRow("Пароль / Secret:");
        _proxyPassBox = new WpfPasswordBox { Height = 23, FontSize = 11, Padding = new Thickness(5, 2, 5, 2) };
        Grid.SetColumn(_proxyPassBox, 1);
        pwRow.Children.Add(_proxyPassBox);
        sp.Children.Add(pwRow);

        var mtRow = MakeLabeledRow("Ссылка t.me/proxy:");
        _proxyMtprotoBox = new WpfTextBox { Height = 23, FontSize = 11, Padding = new Thickness(5, 2, 5, 2) };
        Grid.SetColumn(_proxyMtprotoBox, 1);
        mtRow.Children.Add(_proxyMtprotoBox);
        sp.Children.Add(mtRow);

        var btns = new StackPanel { Orientation = System.Windows.Controls.Orientation.Horizontal, Margin = new Thickness(0, 8, 0, 4) };
        var testProxyBtn = new IcqButton(_theme, "small") { Content = "🔌 Проверить прокси", Margin = new Thickness(0, 0, 6, 0) };
        testProxyBtn.Click += async (_, _) =>
        {
            _proxyStatusText.Text = "Проверка соединения...";
            var probe = BuildTempSettingsSnapshot();
            var (ok, msg) = await ProxyConnector.TestConnectionAsync(probe);
            _proxyStatusText.Text = msg;
            _proxyStatusText.Foreground = IcqPalette.FreezeBrush(ok ? MediaColor.FromRgb(0x1B, 0x6F, 0x2A) : MediaColor.FromRgb(0xB5, 0x1A, 0x1A));
        };
        btns.Children.Add(testProxyBtn);
        sp.Children.Add(btns);

        _proxyStatusText = new TextBlock { FontFamily = IcqPalette.IcqFont, FontSize = 10.5, Foreground = IcqPalette.MutedTextBrush, TextWrapping = TextWrapping.Wrap };
        sp.Children.Add(_proxyStatusText);
        return sp;
    }

    private FrameworkElement BuildPrivacyPanel()
    {
        var sp = new StackPanel();
        sp.Children.Add(MakeIcqSectionHeader("Данные сессии и кэш"));

        bool hasSess = File.Exists(_paths.SessionPath);
        long sessSize = hasSess ? new FileInfo(_paths.SessionPath).Length : 0;
        sp.Children.Add(new TextBlock
        {
            Text = $"Папка профиля: {_paths.DataDir}\nФайл сессии Telegram: {(hasSess ? $"сохранён ({IcqPalette.FormatBytes(sessSize)})" : "не создан")}",
            FontFamily = IcqPalette.IcqFont,
            FontSize = 10.5,
            Foreground = IcqPalette.DarkTextBrush,
            TextWrapping = TextWrapping.Wrap,
            Margin = new Thickness(0, 2, 0, 8)
        });

        var actions = new WrapPanel { Margin = new Thickness(0, 0, 0, 6) };
        var openDataBtn = new IcqButton(_theme, "small") { Content = "Открыть папку data", Margin = new Thickness(0, 0, 6, 4) };
        openDataBtn.Click += (_, _) =>
        {
            try { Process.Start(new ProcessStartInfo(_paths.DataDir) { UseShellExecute = true }); } catch { }
        };
        var clearAvBtn = new IcqButton(_theme, "small") { Content = "Сбросить кэш аватарок", Margin = new Thickness(0, 0, 6, 4) };
        clearAvBtn.Click += (_, _) =>
        {
            WpfMediaCache.ClearAvatarCache();
            _cacheStatusText.Text = "Оперативный кэш аватарок очищен.";
        };
        actions.Children.Add(openDataBtn);
        actions.Children.Add(clearAvBtn);
        sp.Children.Add(actions);

        _cacheStatusText = new TextBlock { FontFamily = IcqPalette.IcqFont, FontSize = 10, Foreground = IcqPalette.TealTextBrush, TextWrapping = TextWrapping.Wrap };
        sp.Children.Add(_cacheStatusText);
        return sp;
    }

    private void LoadSettingsToUi(AppSettings s)
    {
        _autoStartCheck.IsChecked = s.AutoStart || AutoStartHelper.IsEnabled();
        _startMinimizedCheck.IsChecked = s.StartMinimized;
        _dockModeCombo.SelectedItem = _dockModeCombo.Items.OfType<ChoiceItem>().FirstOrDefault(d => d.Key == s.DockMode) ?? _dockModeCombo.Items[0];

        _soundEnabledCheck.IsChecked = s.SoundEnabled;
        _volumeSlider.Value = Math.Clamp((int)Math.Round(s.SoundVolume * 100), 0, 100);
        _volumeLabel.Text = $"{(int)_volumeSlider.Value}%";
        _soundOnlyUnfocusedCheck.IsChecked = s.SoundOnlyWhenUnfocused;
        _sndIncomingMsgCheck.IsChecked = s.SoundIncomingMsg;
        _sndIncomingGroupCheck.IsChecked = s.SoundIncomingGroup;
        _sndOutgoingMsgCheck.IsChecked = s.SoundOutgoingMsg;
        _sndIncomingCallCheck.IsChecked = s.SoundIncomingCall;
        _sndSignInCheck.IsChecked = s.SoundSignIn;
        _sndFileDoneCheck.IsChecked = s.SoundFileDone;

        _toasterEnabledCheck.IsChecked = s.ToasterEnabled;
        _notifyFocusedCheck.IsChecked = s.NotifyWhenChatFocused;

        _sendOnEnterCheck.IsChecked = s.SendOnEnter;
        _stealthReadCheck.IsChecked = s.StealthRead;
        _fontFamilyCombo.SelectedItem = _fontFamilyCombo.Items.Contains(s.FontFamily) ? s.FontFamily : "Tahoma";
        _fontSizeCombo.SelectedItem = _fontSizeCombo.Items.Contains(s.FontSize) ? s.FontSize : 11;

        _micCombo.SelectedItem = _micCombo.Items.OfType<ChoiceItem>().FirstOrDefault(x => string.Equals(x.Key, s.AudioInputDevice, StringComparison.OrdinalIgnoreCase)) ?? _micCombo.Items[0];
        _speakerCombo.SelectedItem = _speakerCombo.Items.OfType<ChoiceItem>().FirstOrDefault(x => string.Equals(x.Key, s.AudioOutputDevice, StringComparison.OrdinalIgnoreCase)) ?? _speakerCombo.Items[0];
        _cameraCombo.SelectedItem = _cameraCombo.Items.OfType<ChoiceItem>().FirstOrDefault(x => string.Equals(x.Key, s.VideoCameraDevice, StringComparison.OrdinalIgnoreCase)) ?? _cameraCombo.Items[0];

        _proxyTypeCombo.SelectedItem = _proxyTypeCombo.Items.OfType<ChoiceItem>().FirstOrDefault(x => string.Equals(x.Key, s.ProxyType, StringComparison.OrdinalIgnoreCase)) ?? _proxyTypeCombo.Items[0];
        _proxyHostBox.Text = s.ProxyHost;
        _proxyPortBox.Text = (s.ProxyPort > 0 ? s.ProxyPort : 1080).ToString();
        _proxyUserBox.Text = s.ProxyUsername;
        _proxyPassBox.Password = s.ProxyPassword;
        _proxyMtprotoBox.Text = s.ProxyMtprotoUrl;
    }

    private void ResetDefaultsToUi() => LoadSettingsToUi(new AppSettings { Language = _settings.Language, LastPhone = _settings.LastPhone });

    private bool IsProxyConfigModified()
    {
        var snap = BuildTempSettingsSnapshot();
        return !string.Equals(snap.ProxyType, _settings.ProxyType, StringComparison.OrdinalIgnoreCase)
            || !string.Equals(snap.ProxyHost, _settings.ProxyHost, StringComparison.OrdinalIgnoreCase)
            || snap.ProxyPort != _settings.ProxyPort
            || !string.Equals(snap.ProxyUsername, _settings.ProxyUsername, StringComparison.Ordinal)
            || !string.Equals(snap.ProxyPassword, _settings.ProxyPassword, StringComparison.Ordinal)
            || !string.Equals(snap.ProxyMtprotoUrl, _settings.ProxyMtprotoUrl, StringComparison.Ordinal);
    }

    private AppSettings BuildTempSettingsSnapshot() => new()
    {
        ProxyType = (_proxyTypeCombo.SelectedItem as ChoiceItem)?.Key ?? "none",
        ProxyHost = _proxyHostBox.Text.Trim(),
        ProxyPort = int.TryParse(_proxyPortBox.Text.Trim(), out var p) && p is > 0 and <= 65535 ? p : 1080,
        ProxyUsername = _proxyUserBox.Text.Trim(),
        ProxyPassword = _proxyPassBox.Password,
        ProxyMtprotoUrl = _proxyMtprotoBox.Text.Trim()
    };

    public void ApplyUiToSettings()
    {
        _settings.AutoStart = _autoStartCheck.IsChecked == true;
        _settings.StartMinimized = _startMinimizedCheck.IsChecked == true;
        if (_dockModeCombo.SelectedItem is ChoiceItem dc) _settings.DockMode = dc.Key;

        _settings.SoundEnabled = _soundEnabledCheck.IsChecked == true;
        _settings.SoundVolume = Math.Clamp(_volumeSlider.Value / 100.0, 0.0, 1.0);
        _settings.SoundOnlyWhenUnfocused = _soundOnlyUnfocusedCheck.IsChecked == true;
        _settings.SoundIncomingMsg = _sndIncomingMsgCheck.IsChecked == true;
        _settings.SoundIncomingGroup = _sndIncomingGroupCheck.IsChecked == true;
        _settings.SoundOutgoingMsg = _sndOutgoingMsgCheck.IsChecked == true;
        _settings.SoundIncomingCall = _sndIncomingCallCheck.IsChecked == true;
        _settings.SoundSignIn = _sndSignInCheck.IsChecked == true;
        _settings.SoundFileDone = _sndFileDoneCheck.IsChecked == true;

        _settings.ToasterEnabled = _toasterEnabledCheck.IsChecked == true;
        _settings.NotifyWhenChatFocused = _notifyFocusedCheck.IsChecked == true;

        _settings.SendOnEnter = _sendOnEnterCheck.IsChecked == true;
        _settings.StealthRead = _stealthReadCheck.IsChecked == true;
        if (_fontFamilyCombo.SelectedItem is string ff) _settings.FontFamily = ff;
        if (_fontSizeCombo.SelectedItem is int fz) _settings.FontSize = fz;

        _settings.AudioInputDevice = (_micCombo.SelectedItem as ChoiceItem)?.Key ?? "";
        _settings.AudioOutputDevice = (_speakerCombo.SelectedItem as ChoiceItem)?.Key ?? "";
        _settings.VideoCameraDevice = (_cameraCombo.SelectedItem as ChoiceItem)?.Key ?? "";

        var px = BuildTempSettingsSnapshot();
        _settings.ProxyType = px.ProxyType;
        _settings.ProxyHost = px.ProxyHost;
        _settings.ProxyPort = px.ProxyPort;
        _settings.ProxyUsername = px.ProxyUsername;
        _settings.ProxyPassword = px.ProxyPassword;
        _settings.ProxyMtprotoUrl = px.ProxyMtprotoUrl;

        AutoStartHelper.SetEnabled(_settings.AutoStart, _settings.StartMinimized);
        _paths.SaveSettings(_settings);
        SettingsApplied?.Invoke();
    }

    private static WpfCheckBox MakeCheck(string text) => new()
    {
        Content = new TextBlock { Text = text, FontFamily = IcqPalette.IcqFont, FontSize = 11, TextWrapping = TextWrapping.Wrap },
        Margin = new Thickness(0, 2, 0, 4)
    };

    private static Grid MakeLabeledRow(string label)
    {
        var g = new Grid { Margin = new Thickness(0, 3, 0, 4) };
        g.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(136) });
        g.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
        g.Children.Add(new TextBlock { Text = label, FontFamily = IcqPalette.IcqFont, FontSize = 11, VerticalAlignment = VerticalAlignment.Center });
        return g;
    }

    private static Grid MakeIcqSectionHeader(string title)
    {
        var g = new Grid { Margin = new Thickness(0, 8, 0, 6) };
        g.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
        g.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });

        var lbl = new TextBlock
        {
            Text = title,
            FontFamily = IcqPalette.IcqFont,
            FontSize = 11.5,
            FontWeight = FontWeights.Bold,
            Foreground = IcqPalette.FreezeBrush(MediaColor.FromRgb(0x0B, 0x54, 0x99)),
            Margin = new Thickness(0, 0, 8, 0)
        };
        var line = new Border
        {
            Height = 1,
            Background = IcqPalette.FreezeBrush(MediaColor.FromRgb(0x8E, 0xC5, 0xCC)),
            VerticalAlignment = VerticalAlignment.Center
        };
        Grid.SetColumn(lbl, 0);
        Grid.SetColumn(line, 1);
        g.Children.Add(lbl);
        g.Children.Add(line);
        return g;
    }
}
