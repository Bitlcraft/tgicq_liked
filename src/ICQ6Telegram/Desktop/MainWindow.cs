using System.Collections.ObjectModel;
using System.IO;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Data;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using ICQ6Telegram.BoxelyRuntime;
using ICQ6Telegram.Config;
using ICQ6Telegram.Telegram;
using MediaColor = System.Windows.Media.Color;
using WpfBinding = System.Windows.Data.Binding;
using WpfButton = System.Windows.Controls.Button;
using WpfCheckBox = System.Windows.Controls.CheckBox;
using WpfComboBox = System.Windows.Controls.ComboBox;
using WpfContextMenu = System.Windows.Controls.ContextMenu;
using WpfImage = System.Windows.Controls.Image;
using WpfListBox = System.Windows.Controls.ListBox;
using WpfMenuItem = System.Windows.Controls.MenuItem;
using WpfTextBox = System.Windows.Controls.TextBox;

namespace ICQ6Telegram.Desktop;

/// <summary>
/// Pure native WPF ICQ 6 MainDlg window interpreting Boxely MainDlg.box, MainDlgPanelLogin.box,
/// MainDlgPanelOwner.box, and CL.box. Supports Phone/QR/2FA login, real Telegram bio & emoji status,
/// virtualized full contact + group + channel list, and docking.
/// </summary>
public sealed class MainWindow : Window
{
    private readonly BoxelyEngine _theme;
    private readonly AppPaths _paths;
    private readonly AppSettings _settings;
    private readonly ITelegramService _tg;

    private readonly IcqWindowFrameDecorator _frame;
    private readonly WpfImage _headerIcon;
    private readonly TextBlock _headerTitle;
    private readonly WpfButton _dockBtn;

    // Login panel controls
    private readonly Grid _loginPanel;
    private readonly SwfFlowerControl _flower;
    private readonly WpfButton _tabPhoneBtn;
    private readonly WpfButton _tabQrBtn;
    private readonly StackPanel _phoneStage;
    private readonly StackPanel _codeStage;
    private readonly StackPanel _pwdStage;
    private readonly StackPanel _qrStage;
    private readonly WpfComboBox _countryCombo;
    private readonly WpfTextBox _phoneBox;
    private readonly WpfTextBox _codeBox;
    private readonly PasswordBox _pwdBox;
    private readonly TextBlock _codePromptText;
    private readonly TextBlock _pwdHintText;
    private readonly QrMatrixControl _qrMatrix;
    private readonly TextBlock _loginStatusText;
    private readonly TextBlock _loginErrorText;

    // Owner + Contacts panel controls
    private readonly Grid _contactsPanel;
    private readonly WpfImage _ownerAvatar;
    private readonly TextBlock _ownerNameText;
    private readonly WpfImage _ownerEmojiIcon;
    private readonly LottieTgsControl _ownerEmojiLottie;
    private readonly TextBlock _ownerBioText;
    private readonly WpfComboBox _presenceCombo;
    private readonly WpfCheckBox _stealthCheck;
    private readonly WpfCheckBox _soundCheck;
    private readonly WpfTextBox _searchBox;
    private readonly WpfButton _globalSearchBtn;
    private readonly WrapPanel _folderTabPanel;
    private readonly WpfListBox _contactList;
    private readonly TextBlock _listFooterText;
    private readonly WpfCheckBox _showArchivedCheck;

    private readonly ObservableCollection<DialogDto> _visibleDialogs = new();
    private List<FolderDto> _folders = [];
    private List<DialogDto> _allDialogs = [];
    private string _globalSearchQuery = "";
    private List<DialogDto>? _globalSearchResults;
    private int _searchSeq;
    private AuthStateDto _auth = new("disconnected", new(), null);
    private string _loginMode = "phone"; // phone | qr
    private string _activeFolderId = "all";
    private bool _suppressPresenceEvent;
    private string _ownerAvatarLoadedForId = "";

    public event Action<DialogDto>? ChatActivated;
    public event Action<string, bool>? CallRequested;
    public event Action? OpenPreferencesRequested;
    public event Action? ExitAppRequested;

    internal IReadOnlyList<DialogDto> VisibleDialogsForTest => _visibleDialogs;
    internal void SetSearchTextForTest(string text) => _searchBox.Text = text;
    internal Task RunGlobalSearchForTestAsync() => DoGlobalSearchAsync();

    public MainWindow(BoxelyEngine theme, AppPaths paths, AppSettings settings, ITelegramService tg)
    {
        _theme = theme;
        _paths = paths;
        _settings = settings;
        _tg = tg;

        var spec = theme.WindowSpecs.GetValueOrDefault("MainDlg")
            ?? new BoxelyWindowSpec("MainDlg", 268, 560, 210, 515, 55, 16, 12, 54, 18);

        Width = Math.Max(284, spec.Width);
        Height = Math.Max(565, spec.Height);
        MinWidth = 230;
        MinHeight = 515;
        WindowStyle = WindowStyle.None;
        AllowsTransparency = true;
        Background = System.Windows.Media.Brushes.Transparent;
        ResizeMode = ResizeMode.CanResize;
        WindowStartupLocation = WindowStartupLocation.Manual;
        Left = Math.Max(20, SystemParameters.WorkArea.Right - Width - 18);
        Top = Math.Max(20, SystemParameters.WorkArea.Top + 40);

        var icoPath = theme.ResolveImagePath("Common/IcqIcons/WindowsIcons/icq6.ico");
        if (File.Exists(icoPath))
            try { Icon = new BitmapImage(new Uri(icoPath)); } catch { }

        var mainGrid = new Grid();
        mainGrid.RowDefinitions.Add(new RowDefinition { Height = new GridLength(55) });
        mainGrid.RowDefinitions.Add(new RowDefinition { Height = new GridLength(1, GridUnitType.Star) });

        // ---- Window Title Bar (inside top 55px sign-in-cl-topimg) ----
        var topBar = new Grid { Height = 55, Background = System.Windows.Media.Brushes.Transparent };
        topBar.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
        topBar.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
        topBar.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
        topBar.MouseLeftButtonDown += (_, e) =>
        {
            if (e.ChangedButton == MouseButton.Left)
                try { DragMove(); } catch { }
        };

        _headerIcon = new WpfImage
        {
            Source = theme.GetBitmap("Common/IcqIcons/WindowsIcons/win-login-cl-defaut-icon.png"),
            Width = 54,
            Height = 21,
            Stretch = Stretch.None,
            Margin = new Thickness(6, 12, 6, 0),
            VerticalAlignment = VerticalAlignment.Top
        };
        Grid.SetColumn(_headerIcon, 0);

        _headerTitle = new TextBlock
        {
            Text = "",
            FontFamily = new System.Windows.Media.FontFamily("Tahoma"),
            FontSize = 13,
            FontWeight = FontWeights.Bold,
            Foreground = System.Windows.Media.Brushes.White,
            Margin = new Thickness(0, 12, 4, 0),
            VerticalAlignment = VerticalAlignment.Top,
            TextTrimming = TextTrimming.CharacterEllipsis
        };
        Grid.SetColumn(_headerTitle, 1);

        var capPanel = new StackPanel
        {
            Orientation = System.Windows.Controls.Orientation.Horizontal,
            Margin = new Thickness(0, 11, 8, 0),
            VerticalAlignment = VerticalAlignment.Top
        };
        capPanel.Children.Add(IcqCaptionButtonFactory.Create(theme, "min", "Свернуть", (_, _) => WindowState = WindowState.Minimized));
        capPanel.Children.Add(IcqCaptionButtonFactory.Create(theme, "close", "Свернуть в трей / Закрыть", (_, _) =>
        {
            if (_auth.State == "authorized")
                Hide();
            else
                ExitAppRequested?.Invoke();
        }));
        Grid.SetColumn(capPanel, 2);

        topBar.Children.Add(_headerIcon);
        topBar.Children.Add(_headerTitle);
        topBar.Children.Add(capPanel);
        Grid.SetRow(topBar, 0);
        mainGrid.Children.Add(topBar);

        // ---- Body Container ----
        var contentHost = new Grid { Margin = new Thickness(6, 2, 6, 4) };
        Grid.SetRow(contentHost, 1);
        mainGrid.Children.Add(contentHost);

        // ============================================================
        // 1) LOGIN PANEL (MainDlgPanelLogin)
        // ============================================================
        _loginPanel = new Grid { Visibility = Visibility.Visible };
        var loginScroll = new ScrollViewer { VerticalScrollBarVisibility = ScrollBarVisibility.Auto };
        var loginStack = new StackPanel { Margin = new Thickness(6, 0, 6, 8) };

        _flower = new SwfFlowerControl(theme)
        {
            Width = 108,
            Height = 132,
            HorizontalAlignment = System.Windows.HorizontalAlignment.Center,
            Margin = new Thickness(0, 2, 0, 4)
        };
        loginStack.Children.Add(_flower);

        var welcomeLabel = new TextBlock
        {
            Text = theme.T("MainDlgPanelLogin.Welcome", "Вход в ICQ Telegram"),
            FontFamily = new System.Windows.Media.FontFamily("Tahoma"),
            FontSize = 12,
            FontWeight = FontWeights.Bold,
            Foreground = IcqPalette.TealTextBrush,
            HorizontalAlignment = System.Windows.HorizontalAlignment.Center,
            Margin = new Thickness(0, 0, 0, 8)
        };
        loginStack.Children.Add(welcomeLabel);

        // Mode switcher (Phone vs QR)
        var modeGrid = new Grid { Margin = new Thickness(0, 0, 0, 8) };
        modeGrid.ColumnDefinitions.Add(new ColumnDefinition());
        modeGrid.ColumnDefinitions.Add(new ColumnDefinition());

        _tabPhoneBtn = new IcqButton(theme) { Content = "Телефон", Margin = new Thickness(0, 0, 3, 0) };
        _tabQrBtn = new IcqButton(theme) { Content = "QR-код", Margin = new Thickness(3, 0, 0, 0) };
        _tabPhoneBtn.Click += async (_, _) => await SwitchLoginModeAsync("phone");
        _tabQrBtn.Click += async (_, _) => await SwitchLoginModeAsync("qr");
        Grid.SetColumn(_tabPhoneBtn, 0);
        Grid.SetColumn(_tabQrBtn, 1);
        modeGrid.Children.Add(_tabPhoneBtn);
        modeGrid.Children.Add(_tabQrBtn);
        loginStack.Children.Add(modeGrid);

        // Stage: Phone input
        _phoneStage = new StackPanel { Margin = new Thickness(0, 2, 0, 4) };
        _phoneStage.Children.Add(MakeFieldLabel("Страна и номер телефона Telegram:"));

        _countryCombo = new WpfComboBox
        {
            Height = 23,
            FontFamily = new System.Windows.Media.FontFamily("Tahoma"),
            FontSize = 11,
            Margin = new Thickness(0, 2, 0, 5),
            ItemTemplate = BuildCountryItemTemplate()
        };
        PopulateCountries();
        _countryCombo.SelectionChanged += (_, _) =>
        {
            if (_countryCombo.SelectedItem is CountryDto c && !string.IsNullOrWhiteSpace(c.Code) && _phoneBox is not null)
            {
                var cur = (_phoneBox.Text ?? "").Trim();
                if (string.IsNullOrEmpty(cur) || cur.StartsWith('+'))
                {
                    if (cur.Length <= 4) _phoneBox.Text = $"+{c.Code}";
                }
            }
        };
        _phoneStage.Children.Add(_countryCombo);

        _phoneBox = new WpfTextBox
        {
            Height = 24,
            Text = string.IsNullOrWhiteSpace(_settings.LastPhone) ? "+7" : _settings.LastPhone,
            FontFamily = new System.Windows.Media.FontFamily("Tahoma"),
            FontSize = 12,
            Padding = new Thickness(5, 3, 5, 2),
            BorderBrush = IcqPalette.BorderSoftBrush,
            BorderThickness = new Thickness(1),
            Margin = new Thickness(0, 0, 0, 8)
        };
        _phoneBox.KeyDown += async (_, e) => { if (e.Key == Key.Enter) await DoSendCodeAsync(); };
        _phoneStage.Children.Add(_phoneBox);

        var sendCodeBtn = new IcqButton(theme) { Content = "Получить код", HorizontalAlignment = System.Windows.HorizontalAlignment.Center, MinWidth = 128 };
        sendCodeBtn.Click += async (_, _) => await DoSendCodeAsync();
        _phoneStage.Children.Add(sendCodeBtn);
        loginStack.Children.Add(_phoneStage);

        // Stage: Verification code
        _codeStage = new StackPanel { Visibility = Visibility.Collapsed, Margin = new Thickness(0, 2, 0, 4) };
        _codePromptText = MakeFieldLabel("Введите код из Telegram или SMS:");
        _codeStage.Children.Add(_codePromptText);
        _codeBox = new WpfTextBox
        {
            Height = 24,
            FontFamily = new System.Windows.Media.FontFamily("Tahoma"),
            FontSize = 12,
            Padding = new Thickness(5, 3, 5, 2),
            BorderBrush = IcqPalette.BorderSoftBrush,
            BorderThickness = new Thickness(1),
            Margin = new Thickness(0, 2, 0, 8)
        };
        _codeBox.KeyDown += async (_, e) => { if (e.Key == Key.Enter) await DoSignInCodeAsync(); };
        _codeStage.Children.Add(_codeBox);

        var codeBtns = new StackPanel { Orientation = System.Windows.Controls.Orientation.Horizontal, HorizontalAlignment = System.Windows.HorizontalAlignment.Center };
        var signCodeBtn = new IcqButton(theme) { Content = "Войти", MinWidth = 84, Margin = new Thickness(0, 0, 6, 0) };
        signCodeBtn.Click += async (_, _) => await DoSignInCodeAsync();
        var cancelCodeBtn = new IcqButton(theme) { Content = "Назад", MinWidth = 70 };
        cancelCodeBtn.Click += async (_, _) => await DoCancelAuthAsync();
        codeBtns.Children.Add(signCodeBtn);
        codeBtns.Children.Add(cancelCodeBtn);
        _codeStage.Children.Add(codeBtns);
        loginStack.Children.Add(_codeStage);

        // Stage: 2FA Cloud Password
        _pwdStage = new StackPanel { Visibility = Visibility.Collapsed, Margin = new Thickness(0, 2, 0, 4) };
        _pwdHintText = MakeFieldLabel("Введите облачный пароль (2FA):");
        _pwdStage.Children.Add(_pwdHintText);
        _pwdBox = new PasswordBox
        {
            Height = 24,
            FontFamily = new System.Windows.Media.FontFamily("Tahoma"),
            FontSize = 12,
            Padding = new Thickness(5, 3, 5, 2),
            BorderBrush = IcqPalette.BorderSoftBrush,
            BorderThickness = new Thickness(1),
            Margin = new Thickness(0, 2, 0, 8)
        };
        _pwdBox.KeyDown += async (_, e) => { if (e.Key == Key.Enter) await DoSignInPasswordAsync(); };
        _pwdStage.Children.Add(_pwdBox);

        var pwdBtns = new StackPanel { Orientation = System.Windows.Controls.Orientation.Horizontal, HorizontalAlignment = System.Windows.HorizontalAlignment.Center };
        var signPwdBtn = new IcqButton(theme) { Content = "Подтвердить", MinWidth = 98, Margin = new Thickness(0, 0, 6, 0) };
        signPwdBtn.Click += async (_, _) => await DoSignInPasswordAsync();
        var cancelPwdBtn = new IcqButton(theme) { Content = "Отмена", MinWidth = 66 };
        cancelPwdBtn.Click += async (_, _) => await DoCancelAuthAsync();
        pwdBtns.Children.Add(signPwdBtn);
        pwdBtns.Children.Add(cancelPwdBtn);
        _pwdStage.Children.Add(pwdBtns);
        loginStack.Children.Add(_pwdStage);

        // Stage: QR Matrix
        _qrStage = new StackPanel { Visibility = Visibility.Collapsed, Margin = new Thickness(0, 2, 0, 4) };
        var qrFrame = new Border
        {
            Width = 160,
            Height = 160,
            Background = System.Windows.Media.Brushes.White,
            BorderBrush = IcqPalette.BorderSoftBrush,
            BorderThickness = new Thickness(1),
            Padding = new Thickness(4),
            HorizontalAlignment = System.Windows.HorizontalAlignment.Center,
            Margin = new Thickness(0, 2, 0, 6)
        };
        _qrMatrix = new QrMatrixControl { Width = 150, Height = 150 };
        qrFrame.Child = _qrMatrix;
        _qrStage.Children.Add(qrFrame);

        _qrStage.Children.Add(new TextBlock
        {
            Text = "Telegram -> Настройки -> Устройства -> Подключить устройство",
            FontFamily = new System.Windows.Media.FontFamily("Tahoma"),
            FontSize = 10,
            Foreground = IcqPalette.TealTextBrush,
            TextWrapping = TextWrapping.Wrap,
            TextAlignment = TextAlignment.Center,
            Margin = new Thickness(0, 0, 0, 6)
        });
        var refreshQrBtn = new IcqButton(theme) { Content = "Обновить QR", HorizontalAlignment = System.Windows.HorizontalAlignment.Center };
        refreshQrBtn.Click += async (_, _) => await RequestQrAsync();
        _qrStage.Children.Add(refreshQrBtn);
        loginStack.Children.Add(_qrStage);

        _loginStatusText = new TextBlock
        {
            FontFamily = new System.Windows.Media.FontFamily("Tahoma"),
            FontSize = 10.5,
            Foreground = IcqPalette.TealTextBrush,
            TextAlignment = TextAlignment.Center,
            TextWrapping = TextWrapping.Wrap,
            Margin = new Thickness(2, 6, 2, 2)
        };
        loginStack.Children.Add(_loginStatusText);

        _loginErrorText = new TextBlock
        {
            FontFamily = new System.Windows.Media.FontFamily("Tahoma"),
            FontSize = 10.5,
            Foreground = IcqPalette.FreezeBrush(MediaColor.FromRgb(0xB5, 0x1A, 0x1A)),
            TextAlignment = TextAlignment.Center,
            TextWrapping = TextWrapping.Wrap,
            Margin = new Thickness(2, 2, 2, 4)
        };
        loginStack.Children.Add(_loginErrorText);

        loginScroll.Content = loginStack;
        _loginPanel.Children.Add(loginScroll);
        contentHost.Children.Add(_loginPanel);

        // ============================================================
        // 2) OWNER + CONTACTS PANEL (MainDlgPanelOwner + CL)
        // ============================================================
        _contactsPanel = new Grid { Visibility = Visibility.Collapsed };
        _contactsPanel.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto }); // Owner card
        _contactsPanel.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto }); // Action & presence bar
        _contactsPanel.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto }); // Search bar
        _contactsPanel.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto }); // Folder strip
        _contactsPanel.RowDefinitions.Add(new RowDefinition { Height = new GridLength(1, GridUnitType.Star) }); // Contact list
        _contactsPanel.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto }); // Footer + Bottom tabs

        // Owner Header Card
        var ownerCard = new Border
        {
            Background = new LinearGradientBrush(MediaColor.FromRgb(0xEA, 0xFF, 0xEC), MediaColor.FromRgb(0xC6, 0xEC, 0xD9), 90),
            BorderBrush = IcqPalette.BorderSoftBrush,
            BorderThickness = new Thickness(1),
            CornerRadius = new CornerRadius(3),
            Padding = new Thickness(6),
            Margin = new Thickness(0, 0, 0, 4)
        };
        var ownerGrid = new Grid();
        ownerGrid.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(46) });
        ownerGrid.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });

        var avBorder = new Border
        {
            Width = 42,
            Height = 42,
            BorderBrush = IcqPalette.FreezeBrush(MediaColor.FromRgb(0x41, 0xA3, 0xB4)),
            BorderThickness = new Thickness(1),
            Background = System.Windows.Media.Brushes.White,
            CornerRadius = new CornerRadius(2),
            VerticalAlignment = VerticalAlignment.Top
        };
        _ownerAvatar = new WpfImage { Source = theme.GetBitmap("ContactList/Avatars/no_avatar.png"), Stretch = Stretch.UniformToFill };
        avBorder.Child = _ownerAvatar;
        Grid.SetColumn(avBorder, 0);

        var ownerInfo = new StackPanel { Margin = new Thickness(7, 0, 0, 0) };
        var nameRow = new StackPanel { Orientation = System.Windows.Controls.Orientation.Horizontal };
        _ownerNameText = new TextBlock
        {
            Text = "Telegram",
            FontFamily = new System.Windows.Media.FontFamily("Tahoma"),
            FontSize = 12,
            FontWeight = FontWeights.Bold,
            Foreground = IcqPalette.TealTextBrush,
            TextTrimming = TextTrimming.CharacterEllipsis,
            MaxWidth = 155
        };
        _ownerEmojiIcon = new WpfImage { Width = 16, Height = 16, Margin = new Thickness(4, 0, 0, 0), Visibility = Visibility.Collapsed };
        _ownerEmojiLottie = new LottieTgsControl { Width = 18, Height = 18, Margin = new Thickness(4, 0, 0, 0), Visibility = Visibility.Collapsed };
        nameRow.Children.Add(_ownerNameText);
        nameRow.Children.Add(_ownerEmojiIcon);
        nameRow.Children.Add(_ownerEmojiLottie);
        ownerInfo.Children.Add(nameRow);

        _ownerBioText = new TextBlock
        {
            Text = "Нажмите, чтобы указать статус...",
            FontFamily = IcqPalette.IcqFont,
            FontSize = 10.5,
            Foreground = IcqPalette.DarkTextBrush,
            TextTrimming = TextTrimming.CharacterEllipsis,
            Cursor = System.Windows.Input.Cursors.Hand,
            Margin = new Thickness(0, 2, 0, 3),
            ToolTip = "Нажмите, чтобы изменить статус / о себе (Telegram bio)"
        };
        _ownerBioText.MouseLeftButtonUp += async (_, _) => await PromptEditBioAsync();
        ownerInfo.Children.Add(_ownerBioText);

        var presenceRow = new StackPanel { Orientation = System.Windows.Controls.Orientation.Horizontal };
        _presenceCombo = new WpfComboBox
        {
            Height = 20,
            Width = 104,
            FontFamily = new System.Windows.Media.FontFamily("Tahoma"),
            FontSize = 10,
            ItemTemplate = BuildPresenceTemplate()
        };
        _presenceCombo.ItemsSource = new[]
        {
            new PresenceItem("online", "В сети", theme.GetBitmap("Common/IcqIcons/StatusIcons/status_avail.png")),
            new PresenceItem("invisible", "Невидимка", theme.GetBitmap("Common/IcqIcons/StatusIcons/status_invisibleAvail.png")),
        };
        _presenceCombo.SelectedIndex = 0;
        _presenceCombo.SelectionChanged += async (_, _) =>
        {
            if (_suppressPresenceEvent) return;
            if (_presenceCombo.SelectedItem is PresenceItem p)
                await _tg.SetOnlineStatusAsync(p.Key == "online");
        };
        presenceRow.Children.Add(_presenceCombo);

        var newGroupBtn = new IcqButton(theme, "small") { Content = "+Чат", Margin = new Thickness(3, 0, 0, 0), Height = 20, FontSize = 9.5, Padding = new Thickness(4, 0, 4, 0), ToolTip = "Создать группу/канал или войти по @username" };
        newGroupBtn.Click += async (_, _) => await PromptJoinOrCreateAsync();
        presenceRow.Children.Add(newGroupBtn);

        var prefsBtn = new IcqButton(theme, "small") { Content = "Настр.", Margin = new Thickness(3, 0, 0, 0), Height = 20, FontSize = 9.5, Padding = new Thickness(4, 0, 4, 0), ToolTip = "Открыть параметры звуков, уведомлений и чата" };
        prefsBtn.Click += (_, _) => OpenPreferencesRequested?.Invoke();
        presenceRow.Children.Add(prefsBtn);
        ownerInfo.Children.Add(presenceRow);

        Grid.SetColumn(ownerInfo, 1);
        ownerGrid.Children.Add(avBorder);
        ownerGrid.Children.Add(ownerInfo);
        ownerCard.Child = ownerGrid;
        Grid.SetRow(ownerCard, 0);
        _contactsPanel.Children.Add(ownerCard);

        // Quick Toggles Row (fits cleanly on 1 line)
        var toggleRow = new StackPanel { Orientation = System.Windows.Controls.Orientation.Horizontal, Margin = new Thickness(0, 0, 0, 4) };
        _stealthCheck = new WpfCheckBox
        {
            Content = "Не читать",
            IsChecked = _settings.StealthRead,
            FontFamily = new System.Windows.Media.FontFamily("Tahoma"),
            FontSize = 9.5,
            Foreground = IcqPalette.TealTextBrush,
            VerticalAlignment = VerticalAlignment.Center,
            Margin = new Thickness(2, 0, 5, 0),
            ToolTip = "Не отмечать входящие сообщения прочитанными"
        };
        _stealthCheck.Checked += (_, _) => SaveSettingStealth(true);
        _stealthCheck.Unchecked += (_, _) => SaveSettingStealth(false);

        _soundCheck = new WpfCheckBox
        {
            Content = "Звук",
            IsChecked = _settings.SoundEnabled,
            FontFamily = new System.Windows.Media.FontFamily("Tahoma"),
            FontSize = 9.5,
            Foreground = IcqPalette.TealTextBrush,
            VerticalAlignment = VerticalAlignment.Center,
            Margin = new Thickness(0, 0, 5, 0)
        };
        _soundCheck.Checked += (_, _) => SaveSettingSound(true);
        _soundCheck.Unchecked += (_, _) => SaveSettingSound(false);

        var refreshBtn = new IcqButton(theme, "small") { Content = "Обнов.", Height = 19, FontSize = 9, Padding = new Thickness(4, 0, 4, 0), Margin = new Thickness(0, 0, 2, 0) };
        refreshBtn.Click += async (_, _) => await ReloadDialogsAsync();
        _dockBtn = new IcqButton(theme, "small")
        {
            Content = "Док",
            Height = 19,
            FontSize = 9,
            Padding = new Thickness(4, 0, 4, 0),
            Margin = new Thickness(0, 0, 2, 0),
            ToolTip = "Прикрепить окно к краю экрана (Слева / Справа / Свободно)"
        };
        _dockBtn.Click += (_, _) => CycleDockMode();
        var logoutBtn = new IcqButton(theme, "small") { Content = "Выход", Height = 19, FontSize = 9, Padding = new Thickness(4, 0, 4, 0) };
        logoutBtn.Click += async (_, _) => await _tg.LogoutAsync();

        toggleRow.Children.Add(_stealthCheck);
        toggleRow.Children.Add(_soundCheck);
        toggleRow.Children.Add(refreshBtn);
        toggleRow.Children.Add(_dockBtn);
        toggleRow.Children.Add(logoutBtn);
        Grid.SetRow(toggleRow, 1);
        _contactsPanel.Children.Add(toggleRow);

        // Search Row using authentic search-field.png
        var searchGrid = new Grid { Margin = new Thickness(0, 0, 0, 4) };
        searchGrid.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
        searchGrid.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });

        var searchWrap = new BoxelyBorderDecorator
        {
            Image = theme.GetBitmap("ContactList/Suggest/search-field.png"),
            Slice = new BoxelySlice(8, 24, 8, 10),
            InnerPadding = new Thickness(8, 3, 24, 3),
            Height = 24
        };
        _searchBox = new WpfTextBox
        {
            BorderThickness = new Thickness(0),
            Background = System.Windows.Media.Brushes.Transparent,
            FontFamily = new System.Windows.Media.FontFamily("Tahoma"),
            FontSize = 11,
            Foreground = IcqPalette.DarkTextBrush,
            VerticalContentAlignment = VerticalAlignment.Center,
            ToolTip = "Фильтр контактов и групп (Enter для глобального поиска в Telegram)"
        };
        _searchBox.TextChanged += (_, _) =>
        {
            var cur = (_searchBox.Text ?? "").Trim();
            if (!string.Equals(cur, _globalSearchQuery, StringComparison.OrdinalIgnoreCase))
            {
                _globalSearchResults = null;
                _globalSearchQuery = "";
            }
            ApplyFilter();
        };
        _searchBox.KeyDown += async (_, e) => { if (e.Key == Key.Enter) await DoGlobalSearchAsync(); };
        searchWrap.Child = _searchBox;
        Grid.SetColumn(searchWrap, 0);

        _globalSearchBtn = new IcqButton(theme, "small")
        {
            Content = "Найти",
            Height = 23,
            MinWidth = 44,
            Margin = new Thickness(4, 0, 0, 0),
            FontSize = 10
        };
        _globalSearchBtn.Click += async (_, _) => await DoGlobalSearchAsync();
        Grid.SetColumn(_globalSearchBtn, 1);

        searchGrid.Children.Add(searchWrap);
        searchGrid.Children.Add(_globalSearchBtn);
        Grid.SetRow(searchGrid, 2);
        _contactsPanel.Children.Add(searchGrid);

        // Folder / Category Chips Row
        _folderTabPanel = new WrapPanel { Margin = new Thickness(0, 0, 0, 4) };
        Grid.SetRow(_folderTabPanel, 3);
        _contactsPanel.Children.Add(_folderTabPanel);

        // Virtualized Contact List framed with cl-border-frame.png
        var listFrame = new BoxelyBorderDecorator
        {
            Image = theme.GetBitmap("ContactList/cl-border-frame.png"),
            Slice = new BoxelySlice(6, 6, 6, 6),
            InnerPadding = new Thickness(4)
        };
        _contactList = new WpfListBox
        {
            ItemsSource = _visibleDialogs,
            BorderThickness = new Thickness(0),
            Background = System.Windows.Media.Brushes.White,
            HorizontalContentAlignment = System.Windows.HorizontalAlignment.Stretch
        };
        ScrollViewer.SetHorizontalScrollBarVisibility(_contactList, ScrollBarVisibility.Disabled);
        VirtualizingPanel.SetIsVirtualizing(_contactList, true);
        VirtualizingPanel.SetVirtualizationMode(_contactList, VirtualizationMode.Recycling);
        _contactList.ItemContainerStyle = BuildContactRowContainerStyle();
        _contactList.MouseDoubleClick += (_, _) => OpenSelectedChat();
        _contactList.KeyDown += (_, e) => { if (e.Key == Key.Enter) OpenSelectedChat(); };
        listFrame.Child = _contactList;
        Grid.SetRow(listFrame, 4);
        _contactsPanel.Children.Add(listFrame);

        // Footer bar (Archived toggle + Counts)
        var footerBar = new Grid { Margin = new Thickness(2, 4, 2, 2) };
        footerBar.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
        footerBar.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });

        _listFooterText = new TextBlock
        {
            Text = "Контактов: 0",
            FontFamily = new System.Windows.Media.FontFamily("Tahoma"),
            FontSize = 10,
            Foreground = IcqPalette.TealTextBrush,
            VerticalAlignment = VerticalAlignment.Center
        };
        Grid.SetColumn(_listFooterText, 0);

        _showArchivedCheck = new WpfCheckBox
        {
            Content = "Архив",
            FontFamily = new System.Windows.Media.FontFamily("Tahoma"),
            FontSize = 10,
            Foreground = IcqPalette.TealTextBrush
        };
        _showArchivedCheck.Checked += (_, _) => ApplyFilter();
        _showArchivedCheck.Unchecked += (_, _) => ApplyFilter();
        Grid.SetColumn(_showArchivedCheck, 1);

        footerBar.Children.Add(_listFooterText);
        footerBar.Children.Add(_showArchivedCheck);
        Grid.SetRow(footerBar, 5);
        _contactsPanel.Children.Add(footerBar);

        contentHost.Children.Add(_contactsPanel);

        _frame = new IcqWindowFrameDecorator
        {
            Theme = theme,
            ChromeKind = IcqChromeKind.MainSignIn,
            Child = mainGrid
        };
        Content = _frame;
        Activated += (_, _) => { _frame.IsWindowActive = true; _frame.InvalidateVisual(); };
        Deactivated += (_, _) => { _frame.IsWindowActive = false; _frame.InvalidateVisual(); };
        Win32WindowHelper.AttachResizeBehavior(this, 8);
    }

    private void PopulateCountries()
    {
        var countries = IcqAssetCatalog.LoadCountries(_theme.FrontendDir);
        _countryCombo.ItemsSource = countries;
        var ru = countries.FirstOrDefault(c => c.Code == "7");
        if (ru is not null) _countryCombo.SelectedItem = ru;
    }

    private DataTemplate BuildCountryItemTemplate()
    {
        var tpl = new DataTemplate(typeof(CountryDto));
        var sp = new FrameworkElementFactory(typeof(StackPanel));
        sp.SetValue(StackPanel.OrientationProperty, System.Windows.Controls.Orientation.Horizontal);

        var tbName = new FrameworkElementFactory(typeof(TextBlock));
        tbName.SetBinding(TextBlock.TextProperty, new WpfBinding(nameof(CountryDto.Name)));
        tbName.SetValue(MarginProperty, new Thickness(0, 0, 6, 0));

        var tbCode = new FrameworkElementFactory(typeof(TextBlock));
        tbCode.SetBinding(TextBlock.TextProperty, new WpfBinding(nameof(CountryDto.Code)) { StringFormat = "+{0}" });
        tbCode.SetValue(TextBlock.ForegroundProperty, IcqPalette.TealTextBrush);

        sp.AppendChild(tbName);
        sp.AppendChild(tbCode);
        tpl.VisualTree = sp;
        return tpl;
    }

    private sealed record PresenceItem(string Key, string Label, BitmapSource? Icon);

    private DataTemplate BuildPresenceTemplate()
    {
        var tpl = new DataTemplate(typeof(PresenceItem));
        var sp = new FrameworkElementFactory(typeof(StackPanel));
        sp.SetValue(StackPanel.OrientationProperty, System.Windows.Controls.Orientation.Horizontal);

        var img = new FrameworkElementFactory(typeof(WpfImage));
        img.SetBinding(WpfImage.SourceProperty, new WpfBinding(nameof(PresenceItem.Icon)));
        img.SetValue(WidthProperty, 13.0);
        img.SetValue(HeightProperty, 13.0);
        img.SetValue(MarginProperty, new Thickness(0, 0, 4, 0));

        var tb = new FrameworkElementFactory(typeof(TextBlock));
        tb.SetBinding(TextBlock.TextProperty, new WpfBinding(nameof(PresenceItem.Label)));
        tb.SetValue(VerticalAlignmentProperty, VerticalAlignment.Center);

        sp.AppendChild(img);
        sp.AppendChild(tb);
        tpl.VisualTree = sp;
        return tpl;
    }

    private Style BuildContactRowContainerStyle()
    {
        var st = new Style(typeof(ListBoxItem));
        st.Setters.Add(new Setter(PaddingProperty, new Thickness(2)));
        st.Setters.Add(new Setter(BorderThicknessProperty, new Thickness(0)));
        st.Setters.Add(new Setter(MarginProperty, new Thickness(0, 0, 0, 1)));

        var tpl = new ControlTemplate(typeof(ListBoxItem));
        var bgBorder = new FrameworkElementFactory(typeof(Border), "RowBorder");
        bgBorder.SetValue(Border.BackgroundProperty, System.Windows.Media.Brushes.Transparent);
        bgBorder.SetValue(Border.CornerRadiusProperty, new CornerRadius(2));
        bgBorder.SetValue(Border.PaddingProperty, new Thickness(3, 3, 4, 3));

        var row = new FrameworkElementFactory(typeof(DialogRowView));
        row.SetValue(DialogRowView.ThemeProperty, _theme);
        row.SetValue(DialogRowView.TelegramServiceProperty, _tg);
        row.SetBinding(DialogRowView.DialogProperty, new WpfBinding("."));

        bgBorder.AppendChild(row);
        tpl.VisualTree = bgBorder;

        var hoverTr = new Trigger { Property = UIElement.IsMouseOverProperty, Value = true };
        hoverTr.Setters.Add(new Setter(Border.BackgroundProperty, IcqPalette.HoverRowBrush, "RowBorder"));
        tpl.Triggers.Add(hoverTr);

        var selTr = new Trigger { Property = ListBoxItem.IsSelectedProperty, Value = true };
        selTr.Setters.Add(new Setter(Border.BackgroundProperty, IcqPalette.SelectedRowBrush, "RowBorder"));
        tpl.Triggers.Add(selTr);

        st.Setters.Add(new Setter(TemplateProperty, tpl));

        // Attach Context Menu handler cleanly per item click
        st.Setters.Add(new EventSetter(PreviewMouseRightButtonDownEvent, new MouseButtonEventHandler((_, e) =>
        {
            if (e.Source is FrameworkElement fe && fe.DataContext is DialogDto dto)
            {
                _contactList.SelectedItem = dto;
                ShowDialogContextMenu(dto);
            }
        })));
        return st;
    }

    private void ShowDialogContextMenu(DialogDto d)
    {
        var cm = new WpfContextMenu();
        var openItem = new WpfMenuItem { Header = "Открыть чат" };
        openItem.Click += (_, _) => ChatActivated?.Invoke(d);
        cm.Items.Add(openItem);

        var infoItem = new WpfMenuItem { Header = d.Kind is "group" or "supergroup" or "forum" or "channel" ? "Участники и инфо..." : "Информация..." };
        infoItem.Click += (_, _) =>
        {
            var win = new ChatInfoWindow(_theme, _tg, d.Id, d.Title);
            win.OpenDirectChatRequested += direct => ChatActivated?.Invoke(direct);
            win.Show();
        };
        cm.Items.Add(infoItem);

        if (d.Kind == "user")
        {
            var callItem = new WpfMenuItem { Header = "Аудиозвонок" };
            callItem.Click += (_, _) => CallRequested?.Invoke(d.Id, false);
            cm.Items.Add(callItem);

            var vidItem = new WpfMenuItem { Header = "Видеозвонок" };
            vidItem.Click += (_, _) => CallRequested?.Invoke(d.Id, true);
            cm.Items.Add(vidItem);
        }

        cm.Items.Add(new Separator());

        var muteItem = new WpfMenuItem { Header = d.Muted ? "Включить уведомления" : "Отключить уведомления" };
        muteItem.Click += async (_, _) =>
        {
            try { await _tg.SetChatMutedAsync(d.Id, !d.Muted); await ReloadDialogsAsync(); } catch { }
        };
        cm.Items.Add(muteItem);

        var pinItem = new WpfMenuItem { Header = d.Pinned ? "Открепить" : "Закрепить наверху" };
        pinItem.Click += async (_, _) =>
        {
            try { await _tg.SetChatPinnedAsync(d.Id, !d.Pinned); await ReloadDialogsAsync(); } catch { }
        };
        cm.Items.Add(pinItem);

        var archItem = new WpfMenuItem { Header = d.Archived ? "Убрать из архива" : "Убрать в архив" };
        archItem.Click += async (_, _) =>
        {
            try { await _tg.SetChatArchivedAsync(d.Id, !d.Archived); await ReloadDialogsAsync(); } catch { }
        };
        cm.Items.Add(archItem);

        if (d.UnreadCount > 0)
        {
            var readItem = new WpfMenuItem { Header = "Отметить прочитанным" };
            readItem.Click += async (_, _) =>
            {
                try { await _tg.MarkReadAsync(d.Id, null); await ReloadDialogsAsync(); } catch { }
            };
            cm.Items.Add(readItem);
        }

        cm.IsOpen = true;
    }

    private void OpenSelectedChat()
    {
        if (_contactList.SelectedItem is DialogDto d)
            ChatActivated?.Invoke(d);
    }

    public void ApplyAuthState(AuthStateDto auth)
    {
        _auth = auth;
        bool authed = auth.State == "authorized";
        _loginPanel.Visibility = authed ? Visibility.Collapsed : Visibility.Visible;
        _contactsPanel.Visibility = authed ? Visibility.Visible : Visibility.Collapsed;

        if (authed && auth.Me is { } me)
        {
            _headerIcon.Source = _theme.GetBitmap("Common/IcqIcons/WindowsIcons/win-icon-default.png");
            _headerIcon.Width = 18;
            _headerIcon.Height = 18;
            _headerIcon.Stretch = Stretch.Uniform;
            _headerTitle.Text = "ICQ";
            _flower.State = "active";

            _ownerNameText.Text = me.Name;
            _ownerBioText.Text = !string.IsNullOrWhiteSpace(me.Bio)
                ? me.Bio
                : (!string.IsNullOrWhiteSpace(me.EmojiStatusTitle) ? me.EmojiStatusTitle : "Нажмите, чтобы задать статус...");
            if (_ownerAvatarLoadedForId != me.Id)
            {
                _ownerAvatarLoadedForId = me.Id;
                var meId = me.Id;
                WpfMediaCache.AttachAvatarAsync(_ownerAvatar, meId, () => _tg.ResolveAvatarAsync(meId), 64, _theme.GetBitmap("ContactList/Avatars/no_avatar.png"), () => _auth.Me?.Id == meId);
            }

            // Render user's real Telegram EmojiStatus icon if present
            _ownerEmojiIcon.Visibility = Visibility.Collapsed;
            _ownerEmojiLottie.Visibility = Visibility.Collapsed;
            if (long.TryParse(me.EmojiStatusDocId, out var esDocId) && esDocId != 0)
            {
                _ = Task.Run(async () =>
                {
                    var lottie = await _tg.ResolveCustomEmojiAsync(esDocId, preferLottieJson: true);
                    if (lottie is not null && lottie.ContentType == "application/json")
                    {
                        await Dispatcher.InvokeAsync(() =>
                        {
                            if (_ownerEmojiLottie.LoadJsonFile(lottie.FilePath))
                            {
                                _ownerEmojiLottie.Visibility = Visibility.Visible;
                                _ownerEmojiIcon.Visibility = Visibility.Collapsed;
                            }
                        });
                        return;
                    }
                    var thumb = await _tg.ResolveCustomEmojiAsync(esDocId, preferLottieJson: false);
                    if (thumb is not null)
                    {
                        var bmp = WpfMediaCache.LoadFile(thumb.FilePath, 24);
                        if (bmp is not null)
                        {
                            await Dispatcher.InvokeAsync(() =>
                            {
                                _ownerEmojiIcon.Source = bmp;
                                _ownerEmojiIcon.Visibility = Visibility.Visible;
                            });
                        }
                    }
                });
            }

            _suppressPresenceEvent = true;
            _presenceCombo.SelectedIndex = me.Status == "invisible" ? 1 : 0;
            _suppressPresenceEvent = false;
            return;
        }

        // Login views
        _headerIcon.Source = _theme.GetBitmap("Common/IcqIcons/WindowsIcons/win-login-cl-defaut-icon.png");
        _headerIcon.Width = 54;
        _headerIcon.Height = 21;
        _headerIcon.Stretch = Stretch.None;
        _headerTitle.Text = "";

        var metaErr = auth.Meta.GetValueOrDefault("error")?.ToString() ?? "";
        var metaHint = auth.Meta.GetValueOrDefault("hint")?.ToString() ?? "";
        _loginErrorText.Text = metaErr;

        _phoneStage.Visibility = Visibility.Collapsed;
        _codeStage.Visibility = Visibility.Collapsed;
        _pwdStage.Visibility = Visibility.Collapsed;
        _qrStage.Visibility = Visibility.Collapsed;

        switch (auth.State)
        {
            case "waiting_qr":
                _loginMode = "qr";
                _qrStage.Visibility = Visibility.Visible;
                _flower.State = "connecting";
                _loginStatusText.Text = "Сканируйте QR в Telegram";
                var qrUrl = auth.Meta.GetValueOrDefault("qr_url")?.ToString() ?? "";
                _qrMatrix.SetPayload(qrUrl);
                break;

            case "waiting_code":
                _codeStage.Visibility = Visibility.Visible;
                _flower.State = "connecting";
                _loginStatusText.Text = "Ожидание кода подтверждения";
                break;

            case "waiting_password":
                _pwdStage.Visibility = Visibility.Visible;
                _flower.State = "connecting";
                _pwdHintText.Text = string.IsNullOrWhiteSpace(metaHint)
                    ? "Введите облачный пароль (2FA):"
                    : $"Пароль 2FA (подсказка: {metaHint}):";
                _loginStatusText.Text = "Требуется двухфакторная аутентификация";
                break;

            default:
                if (auth.Meta?.GetValueOrDefault("resuming") is true && auth.State == "disconnected")
                {
                    _flower.State = "connecting";
                    _loginStatusText.Text = "Восстановление сохранённой сессии Telegram...";
                    break;
                }
                _flower.State = "idle";
                if (_loginMode == "qr")
                {
                    _qrStage.Visibility = Visibility.Visible;
                    _loginStatusText.Text = "Нажмите 'Обновить QR' или переключитесь на телефон";
                }
                else
                {
                    _phoneStage.Visibility = Visibility.Visible;
                    _loginStatusText.Text = auth.State == "disconnected" ? "Подключение к серверам Telegram..." : "Готов к подключению";
                }
                break;
        }
    }

    public async Task ReloadDialogsAsync()
    {
        try
        {
            var (folders, dialogs) = await _tg.RefreshDialogsAsync(2000);
            ApplyDialogs(folders, dialogs);
        }
        catch (Exception ex)
        {
            _listFooterText.Text = $"Ошибка: {ex.Message}";
        }
    }

    public void ApplyDialogs(List<FolderDto> folders, List<DialogDto> dialogs)
    {
        _folders = folders;
        _allDialogs = dialogs;
        RebuildFolderTabs();
        ApplyFilter();
    }

    public void UpdateUnreadLocal(string chatId, int newUnread)
    {
        for (int i = 0; i < _allDialogs.Count; i++)
        {
            if (_allDialogs[i].Id == chatId)
            {
                _allDialogs[i] = _allDialogs[i] with { UnreadCount = Math.Max(0, newUnread) };
                break;
            }
        }
        ApplyFilter();
    }

    public void UpdateMutedLocal(string chatId, bool muted)
    {
        for (int i = 0; i < _allDialogs.Count; i++)
        {
            if (_allDialogs[i].Id == chatId)
            {
                _allDialogs[i] = _allDialogs[i] with { Muted = muted };
                break;
            }
        }
        ApplyFilter();
    }

    public void UpdateUserStatusLocal(string userId, string status, string? lastSeen)
    {
        bool changed = false;
        for (int i = 0; i < _allDialogs.Count; i++)
        {
            if (_allDialogs[i].Id == userId)
            {
                _allDialogs[i] = _allDialogs[i] with { Status = status, LastSeen = lastSeen };
                changed = true;
            }
        }
        if (changed) ApplyFilter();
    }

    public void HandleIncomingMessage(MessageDto msg, bool muted)
    {
        bool found = false;
        var preview = string.IsNullOrWhiteSpace(msg.Text) ? $"[{msg.Media?.Kind ?? "Сообщение"}]" : msg.Text;
        for (int i = 0; i < _allDialogs.Count; i++)
        {
            if (_allDialogs[i].Id == msg.ChatId)
            {
                var d = _allDialogs[i];
                _allDialogs[i] = d with
                {
                    UnreadCount = msg.Out ? d.UnreadCount : d.UnreadCount + 1,
                    TopMessageId = Math.Max(d.TopMessageId, msg.Id),
                    Muted = muted,
                    Date = msg.Date,
                    LastMessage = new LastMessageDto(msg.Id, preview, msg.SenderName, msg.Date, msg.Out)
                };
                found = true;
                break;
            }
        }
        if (found)
        {
            _allDialogs = _allDialogs.OrderByDescending(d => d.Pinned).ThenByDescending(d => d.Date ?? "").ThenBy(d => d.Title, StringComparer.OrdinalIgnoreCase).ToList();
            ApplyFilter();
        }
    }

    private void RebuildFolderTabs()
    {
        _folderTabPanel.Children.Clear();
        if (_folders.Count == 0)
        {
            _folders =
            [
                new("all", "Все", "builtin"),
                new("personal", "Личные", "builtin"),
                new("contacts", "Контакты", "builtin"),
                new("groups", "Группы", "builtin"),
                new("channels", "Каналы", "builtin")
            ];
        }

        foreach (var f in _folders)
        {
            bool active = f.Id == _activeFolderId;
            var b = new WpfButton
            {
                Content = f.Title,
                Padding = new Thickness(7, 2, 7, 2),
                Margin = new Thickness(0, 0, 3, 3),
                FontFamily = new System.Windows.Media.FontFamily("Tahoma"),
                FontSize = 10.5,
                FontWeight = active ? FontWeights.Bold : FontWeights.Normal,
                Background = active ? IcqPalette.SelectedRowBrush : IcqPalette.CardBgBrush,
                BorderBrush = active ? IcqPalette.FreezeBrush(IcqPalette.BlueFrame) : IcqPalette.BorderSoftBrush,
                BorderThickness = new Thickness(1),
                Foreground = IcqPalette.TealTextBrush,
                Cursor = System.Windows.Input.Cursors.Hand
            };
            var fid = f.Id;
            b.Click += (_, _) =>
            {
                _activeFolderId = fid;
                RebuildFolderTabs();
                ApplyFilter();
            };
            _folderTabPanel.Children.Add(b);
        }
    }

    private void ApplyFilter()
    {
        var q = (_searchBox.Text ?? "").Trim();
        bool showArch = _showArchivedCheck.IsChecked == true;
        int archCount = _allDialogs.Count(d => d.Archived);
        _showArchivedCheck.Content = archCount > 0 ? $"Архив ({archCount})" : "Архив";

        if (_globalSearchResults is not null && !string.IsNullOrEmpty(q) && string.Equals(q, _globalSearchQuery, StringComparison.OrdinalIgnoreCase))
        {
            var liveMap = _allDialogs.ToDictionary(d => d.Id, d => d);
            var merged = _globalSearchResults
                .Select(d => liveMap.TryGetValue(d.Id, out var live) ? live : d)
                .Where(d => _activeFolderId == "all" || d.FolderIds.Contains(_activeFolderId))
                .ToList();
            SyncObservableDialogs(_visibleDialogs, merged);
            int globalOnly = merged.Count(d => !liveMap.ContainsKey(d.Id));
            _listFooterText.Text = globalOnly > 0
                ? $"Найдено: {merged.Count} (новых в поиске: {globalOnly})"
                : $"Найдено: {merged.Count}";
            return;
        }

        var rawQ = q.TrimStart('@');
        var filtered = _allDialogs.Where(d =>
        {
            if (!showArch && d.Archived && string.IsNullOrEmpty(q)) return false;
            if (!string.IsNullOrEmpty(q))
            {
                return d.Title.Contains(q, StringComparison.OrdinalIgnoreCase)
                    || (!string.IsNullOrEmpty(d.Username) && d.Username.Contains(rawQ, StringComparison.OrdinalIgnoreCase))
                    || (!string.IsNullOrEmpty(d.Phone) && d.Phone.Contains(rawQ, StringComparison.OrdinalIgnoreCase));
            }
            if (_activeFolderId == "all") return true;
            return d.FolderIds.Contains(_activeFolderId);
        }).ToList();

        SyncObservableDialogs(_visibleDialogs, filtered);
        _listFooterText.Text = $"Показано: {filtered.Count} из {_allDialogs.Count}";
    }

    private static void SyncObservableDialogs(ObservableCollection<DialogDto> target, List<DialogDto> desired)
    {
        var desiredIds = desired.Select(d => d.Id).ToHashSet();
        for (int i = target.Count - 1; i >= 0; i--)
        {
            if (!desiredIds.Contains(target[i].Id))
                target.RemoveAt(i);
        }

        for (int i = 0; i < desired.Count; i++)
        {
            var item = desired[i];
            int curIdx = -1;
            for (int j = i; j < target.Count; j++)
            {
                if (target[j].Id == item.Id)
                {
                    curIdx = j;
                    break;
                }
            }
            if (curIdx < 0)
            {
                target.Insert(i, item);
            }
            else
            {
                if (curIdx != i)
                    target.Move(curIdx, i);
                if (!Equals(target[i], item))
                    target[i] = item;
            }
        }
    }

    private async Task SwitchLoginModeAsync(string mode)
    {
        _loginMode = mode;
        if (mode == "qr")
            await RequestQrAsync();
        else
            ApplyAuthState(_auth);
    }

    private async Task RequestQrAsync()
    {
        try
        {
            _loginErrorText.Text = "";
            _loginStatusText.Text = "Генерация QR-кода...";
            _flower.State = "connecting";
            var st = await _tg.StartQrLoginAsync();
            ApplyAuthState(st);
        }
        catch (Exception ex)
        {
            _loginErrorText.Text = ex.Message;
            _flower.State = "active";
        }
    }

    private async Task DoSendCodeAsync()
    {
        var raw = (_phoneBox.Text ?? "").Trim();
        if (string.IsNullOrWhiteSpace(raw))
        {
            _loginErrorText.Text = "Введите номер телефона";
            return;
        }
        try
        {
            _loginErrorText.Text = "";
            _loginStatusText.Text = "Отправка кода подтверждения...";
            _flower.State = "connecting";
            _settings.LastPhone = raw;
            _paths.SaveSettings(_settings);
            var st = await _tg.SendCodeAsync(raw);
            ApplyAuthState(st);
        }
        catch (Exception ex)
        {
            _loginErrorText.Text = ex.Message;
            _flower.State = "active";
        }
    }

    private async Task DoSignInCodeAsync()
    {
        try
        {
            _loginErrorText.Text = "";
            _flower.State = "connecting";
            var st = await _tg.SignInCodeAsync(_codeBox.Text.Trim());
            _codeBox.Clear();
            ApplyAuthState(st);
        }
        catch (Exception ex)
        {
            _loginErrorText.Text = ex.Message;
            _flower.State = "active";
        }
    }

    private async Task DoSignInPasswordAsync()
    {
        try
        {
            _loginErrorText.Text = "";
            _flower.State = "connecting";
            var st = await _tg.SignInPasswordAsync(_pwdBox.Password);
            _pwdBox.Clear();
            ApplyAuthState(st);
        }
        catch (Exception ex)
        {
            _loginErrorText.Text = ex.Message;
            _flower.State = "active";
        }
    }

    private async Task DoCancelAuthAsync()
    {
        try
        {
            var st = await _tg.CancelAuthStepAsync();
            ApplyAuthState(st);
        }
        catch { }
    }

    private async Task DoGlobalSearchAsync()
    {
        var q = (_searchBox.Text ?? "").Trim();
        if (q.Length < 2) return;
        int seq = ++_searchSeq;
        try
        {
            _listFooterText.Text = "Поиск в Telegram...";
            var res = await _tg.SearchGlobalAsync(q);
            if (seq != _searchSeq || !string.Equals((_searchBox.Text ?? "").Trim(), q, StringComparison.OrdinalIgnoreCase))
                return;
            _globalSearchQuery = q;
            _globalSearchResults = res;
            ApplyFilter();
        }
        catch (Exception ex)
        {
            _listFooterText.Text = ex.Message;
        }
    }

    private async Task PromptEditBioAsync()
    {
        if (_auth.Me is not { } me) return;
        var res = PromptInput("Изменить статус (Telegram О себе)", "Новый текст статуса:", me.Bio);
        if (res is null) return;
        try
        {
            await _tg.UpdateProfileAsync(me.FirstName, me.LastName, res);
        }
        catch (Exception ex)
        {
            System.Windows.MessageBox.Show(this, ex.Message, "ICQ 6", MessageBoxButton.OK, MessageBoxImage.Warning);
        }
    }

    private async Task PromptJoinOrCreateAsync()
    {
        var q = PromptInput("Вступить по @username или создать чат", "Введите @username, ссылку t.me/... или название новой группы:", "");
        if (string.IsNullOrWhiteSpace(q)) return;
        try
        {
            if (q.StartsWith('@') || q.Contains("t.me/", StringComparison.OrdinalIgnoreCase))
            {
                var (id, _) = await _tg.JoinChatAsync(q);
                await ReloadDialogsAsync();
                var d = _allDialogs.FirstOrDefault(x => x.Id == id);
                if (d is not null) ChatActivated?.Invoke(d);
            }
            else
            {
                var (id, _) = await _tg.CreateChannelAsync(q, "ICQ Group Chat", megagroup: true);
                await ReloadDialogsAsync();
                var d = _allDialogs.FirstOrDefault(x => x.Id == id);
                if (d is not null) ChatActivated?.Invoke(d);
            }
        }
        catch (Exception ex)
        {
            System.Windows.MessageBox.Show(this, ex.Message, "ICQ 6", MessageBoxButton.OK, MessageBoxImage.Warning);
        }
    }

    private string? PromptInput(string title, string prompt, string initial)
    {
        var dlg = new Window
        {
            Title = title,
            Width = 340,
            Height = 140,
            WindowStartupLocation = WindowStartupLocation.CenterOwner,
            Owner = this,
            ResizeMode = ResizeMode.NoResize,
            Background = IcqPalette.FreezeBrush(IcqPalette.WindowBg)
        };
        var sp = new StackPanel { Margin = new Thickness(12) };
        sp.Children.Add(MakeFieldLabel(prompt));
        var tb = new WpfTextBox { Text = initial, Height = 24, Margin = new Thickness(0, 6, 0, 10) };
        sp.Children.Add(tb);
        var btns = new StackPanel { Orientation = System.Windows.Controls.Orientation.Horizontal, HorizontalAlignment = System.Windows.HorizontalAlignment.Right };
        string? answer = null;
        var ok = new IcqButton(_theme) { Content = "ОК", Margin = new Thickness(0, 0, 6, 0) };
        ok.Click += (_, _) => { answer = tb.Text; dlg.DialogResult = true; };
        var cancel = new IcqButton(_theme) { Content = "Отмена" };
        cancel.Click += (_, _) => { dlg.DialogResult = false; };
        btns.Children.Add(ok);
        btns.Children.Add(cancel);
        sp.Children.Add(btns);
        dlg.Content = sp;
        return dlg.ShowDialog() == true ? answer : null;
    }

    private void CycleDockMode()
    {
        _settings.DockMode = _settings.DockMode switch
        {
            "none" => "right",
            "right" => "left",
            _ => "none"
        };
        _paths.SaveSettings(_settings);
        ApplyDockGeometry();
    }

    public void ApplyLiveSettings()
    {
        _stealthCheck.IsChecked = _settings.StealthRead;
        _soundCheck.IsChecked = _settings.SoundEnabled;
        ApplyDockGeometry();
    }

    private void ApplyDockGeometry()
    {
        var wa = SystemParameters.WorkArea;
        if (_settings.DockMode == "right")
        {
            Left = wa.Right - Width;
            Top = wa.Top;
            Height = wa.Height;
        }
        else if (_settings.DockMode == "left")
        {
            Left = wa.Left;
            Top = wa.Top;
            Height = wa.Height;
        }
        else
        {
            Height = 565;
            Top = wa.Top + 40;
            Left = wa.Right - Width - 18;
        }
    }

    private void SaveSettingStealth(bool v) { _settings.StealthRead = v; _paths.SaveSettings(_settings); }
    private void SaveSettingSound(bool v) { _settings.SoundEnabled = v; _paths.SaveSettings(_settings); }

    private static TextBlock MakeFieldLabel(string txt) => new()
    {
        Text = txt,
        FontFamily = new System.Windows.Media.FontFamily("Tahoma"),
        FontSize = 11,
        Foreground = IcqPalette.TealTextBrush,
        TextWrapping = TextWrapping.Wrap
    };

    /// <summary>
    /// Pooled virtualized visual row for each Telegram dialog/contact inside ICQ Contact List.
    /// </summary>
    private sealed class DialogRowView : Grid
    {
        public static readonly DependencyProperty DialogProperty = DependencyProperty.Register(nameof(Dialog), typeof(DialogDto), typeof(DialogRowView), new PropertyMetadata(null, OnAnyChanged));
        public static readonly DependencyProperty ThemeProperty = DependencyProperty.Register(nameof(Theme), typeof(BoxelyEngine), typeof(DialogRowView), new PropertyMetadata(null, OnAnyChanged));
        public static readonly DependencyProperty TelegramServiceProperty = DependencyProperty.Register(nameof(TelegramService), typeof(ITelegramService), typeof(DialogRowView), new PropertyMetadata(null, OnAnyChanged));

        public DialogDto? Dialog { get => (DialogDto?)GetValue(DialogProperty); set => SetValue(DialogProperty, value); }
        public BoxelyEngine? Theme { get => (BoxelyEngine?)GetValue(ThemeProperty); set => SetValue(ThemeProperty, value); }
        public ITelegramService? TelegramService { get => (ITelegramService?)GetValue(TelegramServiceProperty); set => SetValue(TelegramServiceProperty, value); }

        private readonly WpfImage _statusIcon;
        private readonly WpfImage _avatarImg;
        private readonly TextBlock _titleText;
        private readonly StackPanel _badgesPanel;
        private readonly TextBlock _subText;
        private readonly TextBlock _timeText;
        private readonly Border _unreadPill;
        private readonly TextBlock _unreadCountText;
        private string _boundId = "";
        private string _avatarRequestedForId = "";
        private bool _hasBadgesInitialized;
        private bool _lastVerified;
        private bool _lastMuted;

        public DialogRowView()
        {
            HorizontalAlignment = System.Windows.HorizontalAlignment.Stretch;
            Loaded += (_, _) => { if (Dialog is { } d && Theme is not null && _boundId != d.Id) Bind(d); };
            ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(18) });
            ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(32) });
            ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
            ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });

            _statusIcon = new WpfImage { Width = 14, Height = 14, Stretch = Stretch.Uniform, VerticalAlignment = VerticalAlignment.Center, Margin = new Thickness(0, 0, 2, 0) };
            SetColumn(_statusIcon, 0);

            var avBox = new Border
            {
                Width = 28,
                Height = 28,
                BorderBrush = IcqPalette.BorderSoftBrush,
                BorderThickness = new Thickness(1),
                CornerRadius = new CornerRadius(2),
                Background = System.Windows.Media.Brushes.White,
                VerticalAlignment = VerticalAlignment.Center
            };
            _avatarImg = new WpfImage { Stretch = Stretch.UniformToFill };
            avBox.Child = _avatarImg;
            SetColumn(avBox, 1);

            var mid = new StackPanel { Margin = new Thickness(4, 0, 4, 0), VerticalAlignment = VerticalAlignment.Center };
            var topLine = new Grid();
            topLine.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
            topLine.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
            _titleText = new TextBlock
            {
                FontFamily = IcqPalette.IcqFont,
                FontSize = 11.5,
                FontWeight = FontWeights.Bold,
                Foreground = IcqPalette.DarkTextBrush,
                TextTrimming = TextTrimming.CharacterEllipsis
            };
            SetColumn(_titleText, 0);
            _badgesPanel = new StackPanel { Orientation = System.Windows.Controls.Orientation.Horizontal, VerticalAlignment = VerticalAlignment.Center };
            SetColumn(_badgesPanel, 1);
            topLine.Children.Add(_titleText);
            topLine.Children.Add(_badgesPanel);
            mid.Children.Add(topLine);

            _subText = new TextBlock
            {
                FontFamily = IcqPalette.IcqFont,
                FontSize = 10,
                Foreground = IcqPalette.MutedTextBrush,
                TextTrimming = TextTrimming.CharacterEllipsis
            };
            mid.Children.Add(_subText);
            SetColumn(mid, 2);

            var right = new StackPanel { HorizontalAlignment = System.Windows.HorizontalAlignment.Right, VerticalAlignment = VerticalAlignment.Center };
            _timeText = new TextBlock
            {
                FontFamily = IcqPalette.IcqFont,
                FontSize = 9.5,
                Foreground = IcqPalette.MutedTextBrush,
                HorizontalAlignment = System.Windows.HorizontalAlignment.Right
            };
            _unreadPill = new Border
            {
                CornerRadius = new CornerRadius(7),
                Padding = new Thickness(5, 1, 5, 1),
                Margin = new Thickness(0, 2, 0, 0),
                HorizontalAlignment = System.Windows.HorizontalAlignment.Right,
                Visibility = Visibility.Collapsed
            };
            _unreadCountText = new TextBlock
            {
                FontFamily = IcqPalette.IcqFont,
                FontSize = 9.5,
                FontWeight = FontWeights.Bold,
                Foreground = System.Windows.Media.Brushes.White
            };
            _unreadPill.Child = _unreadCountText;
            right.Children.Add(_timeText);
            right.Children.Add(_unreadPill);
            SetColumn(right, 3);

            Children.Add(_statusIcon);
            Children.Add(avBox);
            Children.Add(mid);
            Children.Add(right);
        }

        private static void OnAnyChanged(DependencyObject d, DependencyPropertyChangedEventArgs e)
        {
            if (d is DialogRowView v && v.Dialog is { } dto && v.Theme is not null)
                v.Bind(dto);
        }

        private void Bind(DialogDto dto)
        {
            if (Theme is null) return;
            var statusBmp = WpfMediaCache.GetStatusBitmap(Theme, dto);
            if (!ReferenceEquals(_statusIcon.Source, statusBmp))
                _statusIcon.Source = statusBmp;

            if (_titleText.Text != dto.Title)
                _titleText.Text = dto.Title;

            if (!_hasBadgesInitialized || _lastVerified != dto.Verified || _lastMuted != dto.Muted)
            {
                _hasBadgesInitialized = true;
                _lastVerified = dto.Verified;
                _lastMuted = dto.Muted;
                _badgesPanel.Children.Clear();
                if (dto.Verified) _badgesPanel.Children.Add(WpfMediaCache.CreateVerifiedBadge());
                if (dto.Muted) _badgesPanel.Children.Add(WpfMediaCache.CreateMutedBadge());
            }

            string sub = dto.LastMessage?.Text
                ?? (dto.Kind == "saved" ? "Сохраненные сообщения"
                : dto.Status == "online" ? "в сети"
                : dto.Status == "recently" ? "был(а) недавно"
                : dto.Kind == "bot" && !string.IsNullOrEmpty(dto.Username) ? $"@{dto.Username} • бот"
                : !string.IsNullOrEmpty(dto.Username) && dto.ParticipantsCount is > 0 ? $"@{dto.Username} • {dto.ParticipantsCount} подп."
                : !string.IsNullOrEmpty(dto.Username) ? $"@{dto.Username}"
                : dto.Kind == "channel" ? "Канал Telegram"
                : dto.Kind is "group" or "supergroup" or "forum" ? "Группа Telegram"
                : "Telegram контакт");
            var cleanSub = sub.Replace("\r", " ").Replace("\n", " ");
            if (_subText.Text != cleanSub)
                _subText.Text = cleanSub;

            string timeStr = "";
            if (DateTime.TryParse(dto.Date, out var dt))
            {
                var local = dt.ToLocalTime();
                timeStr = local.Date == DateTime.Today ? local.ToString("HH:mm") : local.ToString("dd.MM");
            }
            if (_timeText.Text != timeStr)
                _timeText.Text = timeStr;

            if (dto.UnreadCount > 0)
            {
                var unreadStr = dto.UnreadCount > 999 ? "999+" : dto.UnreadCount.ToString();
                if (_unreadCountText.Text != unreadStr) _unreadCountText.Text = unreadStr;
                var nextBg = dto.Muted ? IcqPalette.BorderSoftBrush : IcqPalette.UnreadGreenBrush;
                if (!ReferenceEquals(_unreadPill.Background, nextBg)) _unreadPill.Background = nextBg;
                if (_unreadPill.Visibility != Visibility.Visible) _unreadPill.Visibility = Visibility.Visible;
            }
            else
            {
                if (_unreadPill.Visibility != Visibility.Collapsed) _unreadPill.Visibility = Visibility.Collapsed;
            }

            var noAvatarBmp = Theme.GetBitmap("ContactList/Avatars/no_avatar.png");
            if (_boundId != dto.Id)
            {
                _boundId = dto.Id;
                _avatarRequestedForId = "";
            }

            // First check synchronous in-memory avatar cache so scroll/reorder NEVER flashes no_avatar.png
            if (WpfMediaCache.TryGetAvatarBitmap(dto.Id, 48, out var memBmp))
            {
                var targetBmp = memBmp ?? noAvatarBmp;
                if (!ReferenceEquals(_avatarImg.Source, targetBmp))
                    _avatarImg.Source = targetBmp;
                _avatarRequestedForId = dto.Id;
            }
            else if (TelegramService is not null && _avatarRequestedForId != dto.Id)
            {
                _avatarRequestedForId = dto.Id;
                var captureId = dto.Id;
                var tgSvc = TelegramService;
                WpfMediaCache.AttachAvatarAsync(_avatarImg, captureId, () => tgSvc.ResolveAvatarAsync(captureId), 48, noAvatarBmp, () => _boundId == captureId);
            }
            else if (_avatarImg.Source is null)
            {
                _avatarImg.Source = noAvatarBmp;
            }
        }
    }
}
