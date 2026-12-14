using System.Windows;
using ICQ6Telegram.BoxelyRuntime;
using ICQ6Telegram.Config;
using ICQ6Telegram.Telegram;
using WpfApp = System.Windows.Application;

namespace ICQ6Telegram.Desktop;

/// <summary>
/// Pure native WPF Desktop Coordinator linking WTelegramService events directly to
/// MainWindow, MsgSessionWindow (tabbed + detached), ToasterWindow, AvSessionWindow, and NotifyIcon tray.
/// Zero WebView2 / HTTP server dependencies.
/// </summary>
public sealed class DesktopShell : IDisposable
{
    private readonly AppPaths _paths;
    private readonly AppSettings _settings;
    private readonly BoxelyEngine _theme;
    private readonly ITelegramService _tg;
    private readonly WpfApp _app;

    private readonly DesktopTrayController _tray;
    private readonly MainWindow _mainWindow;
    private readonly MsgSessionWindow _primaryChatWindow;
    private readonly List<MsgSessionWindow> _detachedChatWindows = [];
    private readonly ToasterWindow _toaster;
    private AvSessionWindow? _avWindow;
    private PreferencesWindow? _prefsWindow;

    private List<DialogDto> _latestDialogs = [];
    private string _authState = "disconnected";
    private bool _online = true;

    public DesktopShell(AppPaths paths, AppSettings settings, BoxelyEngine theme, ITelegramService tg, WpfApp app)
    {
        _paths = paths;
        _settings = settings;
        _theme = theme;
        _tg = tg;
        _app = app;

        _tray = new DesktopTrayController(theme, settings);
        _mainWindow = new MainWindow(theme, paths, settings, tg);
        _primaryChatWindow = CreateChatWindow();
        _toaster = new ToasterWindow(theme, tg);

        _mainWindow.ChatActivated += async d => await OpenChatAsync(d);
        _mainWindow.CallRequested += async (uid, video) => await StartCallAsync(uid, video);
        _mainWindow.OpenPreferencesRequested += OpenPreferencesWindow;
        _mainWindow.ExitAppRequested += ExitApplication;

        _toaster.OpenChatRequested += async chatId =>
        {
            var dlg = _latestDialogs.FirstOrDefault(x => x.Id == chatId);
            if (dlg is not null) await OpenChatAsync(dlg);
        };

        _tray.OpenMainRequested += () => ShowMainWindow();
        _tray.ToggleMainRequested += () =>
        {
            if (_mainWindow.IsVisible) _mainWindow.Hide();
            else ShowMainWindow();
        };
        _tray.OpenPreferencesRequested += OpenPreferencesWindow;
        _tray.PresenceChangeRequested += async online =>
        {
            _online = online;
            await _tg.SetOnlineStatusAsync(online);
            RefreshTraySummary();
        };
        _tray.StealthModeToggleRequested += stealth =>
        {
            _settings.StealthRead = stealth;
            _paths.SaveSettings(_settings);
        };
        _tray.ExitRequested += ExitApplication;

        _tg.OnEvent += OnTelegramEventAsync;
    }

    public void ShowMainWindowFromExternal() => ShowMainWindow();

    public async Task StartAsync(bool startMinimized = false)
    {
        if (!startMinimized || !File.Exists(_paths.SessionPath))
            _mainWindow.Show();
        await _tg.StartAsync();
        var st = _tg.GetAuthState();
        _authState = st.State;
        _mainWindow.ApplyAuthState(st);
        if (st.State == "authorized")
        {
            await RefreshDialogsAndTrayAsync();
        }
        else if (!_mainWindow.IsVisible)
        {
            _mainWindow.Show();
        }
    }

    private MsgSessionWindow CreateChatWindow()
    {
        var w = new MsgSessionWindow(_theme, _paths, _settings, _tg);
        w.SetDialogsProvider(() => _latestDialogs);
        w.CallRequested += async (uid, video) => await StartCallAsync(uid, video);
        w.DetachTabRequested += async d => await DetachToNewWindowAsync(d);
        w.OpenDirectChatRequested += async d => await OpenChatAsync(d);
        w.JoinedChatRequested += async () => await RefreshDialogsAndTrayAsync();
        w.ChatReadLocally += (chatId, unread) =>
        {
            _mainWindow.UpdateUnreadLocal(chatId, unread);
            UpdateCachedDialogUnread(chatId, unread);
            RefreshTraySummary();
        };
        return w;
    }

    private async Task OpenChatAsync(DialogDto d)
    {
        var detached = _detachedChatWindows.FirstOrDefault(w => w.OpenChatIds.Contains(d.Id));
        if (detached is not null)
        {
            await detached.OpenChatAsync(d);
            return;
        }
        await _primaryChatWindow.OpenChatAsync(d);
    }

    private async Task DetachToNewWindowAsync(DialogDto d)
    {
        var win = CreateChatWindow();
        _detachedChatWindows.Add(win);
        win.Closed += (_, _) => _detachedChatWindows.Remove(win);
        await win.OpenChatAsync(d);
    }

    private async Task StartCallAsync(string userId, bool video)
    {
        try
        {
            var call = await _tg.StartCallAsync(userId, video);
            ShowCallWindow(call);
        }
        catch (Exception ex)
        {
            System.Windows.MessageBox.Show(_mainWindow, ex.Message, "ICQ Звонок", MessageBoxButton.OK, MessageBoxImage.Warning);
        }
    }

    private void ShowCallWindow(CallDto call)
    {
        _avWindow ??= new AvSessionWindow(_theme, _tg);
        _avWindow.ShowOrUpdateCall(call);
    }

    private IEnumerable<MsgSessionWindow> AllChatWindows()
    {
        yield return _primaryChatWindow;
        foreach (var w in _detachedChatWindows)
            yield return w;
    }

    private async Task RefreshDialogsAndTrayAsync()
    {
        var (folders, dialogs) = await _tg.RefreshDialogsAsync(2000);
        _latestDialogs = dialogs;
        _mainWindow.ApplyDialogs(folders, dialogs);
        RefreshTraySummary();
    }

    private void UpdateCachedDialogUnread(string chatId, int newUnread)
    {
        for (int i = 0; i < _latestDialogs.Count; i++)
        {
            if (_latestDialogs[i].Id == chatId)
            {
                _latestDialogs[i] = _latestDialogs[i] with { UnreadCount = Math.Max(0, newUnread) };
                break;
            }
        }
    }

    private void RefreshTraySummary()
    {
        // Only count UNMUTED unread chats on tray notification status!
        int unmutedUnread = _latestDialogs.Count(d => !d.Muted && d.UnreadCount > 0);
        _tray.UpdateState(_authState, _online, unmutedUnread);
    }

    private void ShowMainWindow()
    {
        if (!_mainWindow.IsVisible) _mainWindow.Show();
        if (_mainWindow.WindowState == WindowState.Minimized) _mainWindow.WindowState = WindowState.Normal;
        _mainWindow.Activate();
    }

    private Task OnTelegramEventAsync(string eventName, object? payload)
    {
        _ = _app.Dispatcher.BeginInvoke(async () =>
        {
            try
            {
                switch (eventName)
                {
                    case "auth_updated" when payload is AuthStateDto auth:
                    {
                        var prevState = _authState;
                        _authState = auth.State;
                        _online = auth.Me?.Status != "invisible";
                        _mainWindow.ApplyAuthState(auth);
                        if (auth.State == "authorized" && prevState != "authorized")
                        {
                            _tray.PlaySound("UserSignIn");
                            await RefreshDialogsAndTrayAsync();
                        }
                        RefreshTraySummary();
                        break;
                    }
                    case "message_new" when payload is MessageDto msg:
                    {
                        bool muted = _tg.IsChatMuted(msg.ChatId);
                        _mainWindow.HandleIncomingMessage(msg, muted);
                        foreach (var w in AllChatWindows())
                            w.OnIncomingMessage(msg);

                        if (msg.Out)
                        {
                            if (_settings.SoundOutgoingMsg)
                                _tray.PlaySound("OutgoingIM");
                            break;
                        }

                        if (!muted)
                        {
                            bool viewingNow = AllChatWindows().Any(w => w.IsVisible && w.IsActive && w.ActiveChatId == msg.ChatId);
                            var dlg = _latestDialogs.FirstOrDefault(d => d.Id == msg.ChatId);
                            bool isGroupOrChannel = dlg?.Kind is "group" or "supergroup" or "forum" or "channel";

                            if (!viewingNow || !_settings.SoundOnlyWhenUnfocused)
                                _tray.PlaySound(isGroupOrChannel ? "IncomingChat" : "IncomingIM");

                            if (!viewingNow || _settings.NotifyWhenChatFocused)
                            {
                                _tray.PulseUnread();
                                if (_settings.ToasterEnabled)
                                {
                                    var title = dlg?.Title ?? msg.SenderName;
                                    var body = string.IsNullOrWhiteSpace(msg.Text) ? $"[{msg.Media?.Kind ?? "Вложение"}]" : msg.Text;
                                    _toaster.ShowMessageToast(msg.ChatId, title, body, msg.SenderId ?? msg.ChatId);
                                }
                            }
                        }
                        break;
                    }
                    case "message_edited" when payload is MessageDto ed:
                        foreach (var w in AllChatWindows()) w.OnMessageEdited(ed);
                        break;
                    case "messages_deleted" when payload is not null:
                    {
                        var chatId = GetStrProp(payload, "chat_id");
                        if (GetProp<IEnumerable<int>>(payload, "ids") is { } ids)
                        {
                            var list = ids.ToList();
                            foreach (var w in AllChatWindows()) w.OnMessagesDeleted(chatId, list);
                        }
                        break;
                    }
                    case "reactions_updated" when payload is not null:
                    {
                        var chatId = GetStrProp(payload, "chat_id");
                        var msgId = GetIntProp(payload, "msg_id");
                        var reactions = GetProp<List<ReactionDto>>(payload, "reactions");
                        if (!string.IsNullOrEmpty(chatId) && msgId > 0 && reactions is not null)
                        {
                            foreach (var w in AllChatWindows()) w.OnReactionsUpdated(chatId, msgId, reactions);
                        }
                        break;
                    }
                    case "typing" when payload is not null:
                    {
                        var chatId = GetStrProp(payload, "chat_id");
                        var userName = GetStrProp(payload, "user_name") ?? "";
                        var action = GetStrProp(payload, "action") ?? "typing";
                        if (!string.IsNullOrEmpty(chatId))
                        {
                            var verb = action == "recording" ? "записывает голосовое..."
                                     : action == "uploading" ? "отправляет файл..."
                                     : "печатает...";
                            var label = string.IsNullOrEmpty(userName) ? verb : $"{userName} {verb}";
                            foreach (var w in AllChatWindows()) w.OnTyping(chatId, label);
                        }
                        break;
                    }
                    case "dialog_muted" when payload is not null:
                    {
                        var chatId = GetStrProp(payload, "chat_id");
                        bool muted = GetBoolProp(payload, "muted");
                        if (!string.IsNullOrEmpty(chatId))
                        {
                            _mainWindow.UpdateMutedLocal(chatId, muted);
                            for (int i = 0; i < _latestDialogs.Count; i++)
                                if (_latestDialogs[i].Id == chatId)
                                    _latestDialogs[i] = _latestDialogs[i] with { Muted = muted };
                            RefreshTraySummary();
                        }
                        break;
                    }
                    case "chat_read" when payload is not null:
                    {
                        var chatId = GetStrProp(payload, "chat_id");
                        if (!string.IsNullOrEmpty(chatId))
                        {
                            bool fullyRead = GetBoolProp(payload, "fully_read");
                            var stillUnread = payload.GetType().GetProperty("still_unread")?.GetValue(payload) as int?;
                            int nextUnread = fullyRead ? 0 : (stillUnread ?? 0);
                            _mainWindow.UpdateUnreadLocal(chatId, nextUnread);
                            UpdateCachedDialogUnread(chatId, nextUnread);
                            RefreshTraySummary();
                        }
                        break;
                    }
                    case "user_status" when payload is not null:
                    {
                        var userId = GetStrProp(payload, "user_id");
                        var status = GetStrProp(payload, "status");
                        var lastSeen = GetStrProp(payload, "last_seen");
                        if (!string.IsNullOrEmpty(userId) && !string.IsNullOrEmpty(status))
                            _mainWindow.UpdateUserStatusLocal(userId, status, lastSeen);
                        break;
                    }
                    case "call_updated" when payload is CallDto call:
                        if (!call.Outgoing && call.State == "ringing")
                            _tray.PlaySound("IncomingCall");
                        ShowCallWindow(call);
                        break;
                }
            }
            catch
            {
            }
        });
        return Task.CompletedTask;
    }

    private static string? GetStrProp(object obj, string name) => obj.GetType().GetProperty(name)?.GetValue(obj) as string;
    private static int GetIntProp(object obj, string name) => obj.GetType().GetProperty(name)?.GetValue(obj) is int v ? v : 0;
    private static bool GetBoolProp(object obj, string name) => obj.GetType().GetProperty(name)?.GetValue(obj) is bool v && v;
    private static T? GetProp<T>(object obj, string name) where T : class => obj.GetType().GetProperty(name)?.GetValue(obj) as T;

    private async void ExitApplication()
    {
        try
        {
            _tg.OnEvent -= OnTelegramEventAsync;
            await _tg.StopAsync();
        }
        catch { }
        Dispose();
        _app.Shutdown(0);
    }

    private void OpenPreferencesWindow()
    {
        if (_prefsWindow is { IsLoaded: true })
        {
            if (_prefsWindow.WindowState == WindowState.Minimized)
                _prefsWindow.WindowState = WindowState.Normal;
            _prefsWindow.Activate();
            return;
        }

        _prefsWindow = new PreferencesWindow(
            _theme,
            _paths,
            _settings,
            (soundKey, volOverride) =>
            {
                if (volOverride is double v)
                    _settings.SoundVolume = Math.Clamp(v, 0.0, 1.0);
                _tray.PlaySound(soundKey, forcePreview: true);
            },
            () =>
            {
                _tray.PlaySound("IncomingIM", forcePreview: true);
                _toaster.ShowMessageToast("", "ICQ 6 Telegram", "Тестовое уведомление — звук и оповещение настроены!");
            },
            () => _tg.ReconnectWithProxyAsync()
        );
        _prefsWindow.SettingsApplied += () =>
        {
            _mainWindow.ApplyLiveSettings();
            foreach (var w in AllChatWindows())
                w.ApplyLiveSettings();
        };
        _prefsWindow.Closed += (_, _) => _prefsWindow = null;
        _prefsWindow.Show();
    }

    public void Dispose()
    {
        _tray.Dispose();
        try { _prefsWindow?.Close(); } catch { }
        try { _toaster.Close(); } catch { }
        try { _avWindow?.Close(); } catch { }
        foreach (var w in _detachedChatWindows.ToList())
            try { w.Close(); } catch { }
        try { _primaryChatWindow.Close(); } catch { }
        try { _mainWindow.Close(); } catch { }
    }
}
