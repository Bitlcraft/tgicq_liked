using System.Collections.Concurrent;
using System.IO;
using System.Text;
using ICQ6Telegram.Config;
using TL;
using WTelegram;
using Message = TL.Message;

namespace ICQ6Telegram.Telegram;

/// <summary>
/// Full native C# Telegram MTProto engine powered by WTelegramClient 4.x + UpdateManager.
/// Supports Phone/SMS/2FA/QR auth, dialogs/folders, groups/channels/forums, parallel media,
/// instant cached stickers (.webp/.tgs/.webm), and 1:1 MTProto call signaling.
/// </summary>
public sealed class TelegramService : ITelegramService, IDisposable
{
    private const long ChannelOffset = 1_000_000_000_000L;

    private readonly AppPaths _paths;
    private readonly AppSettings _settings;
    private readonly MediaPipeline _media;
    private readonly CallService _calls;

    private readonly ConcurrentDictionary<long, User> _users = new();
    private readonly ConcurrentDictionary<long, ChatBase> _chats = new();
    private readonly ConcurrentDictionary<long, InputPeer> _inputPeers = new();

    private readonly ConcurrentDictionary<string, List<StickerItemDto>> _stickerSetCache = new();
    private List<StickerSetSummaryDto>? _stickerSetsSummaryCache;
    private List<GifItemDto>? _savedGifsCache;
    private List<DialogDto> _dialogsCache = [];
    private List<FolderDto> _foldersCache = [];

    private readonly ConcurrentDictionary<string, PeerNotifySettings> _notifySettingsCache = new();
    private readonly ConcurrentDictionary<string, (int ReadInboxMaxId, int TopMessageId, int UnreadCount)> _dialogReadState = new();
    private PeerNotifySettings? _globalNotifyUsers;
    private PeerNotifySettings? _globalNotifyChats;
    private PeerNotifySettings? _globalNotifyBroadcasts;

    private Client? _client;
    private UpdateManager? _updateManager;
    private User? _me;
    private string _myBio = "";
    private bool _isOnline = true;
    private CancellationTokenSource? _qrCts;
    private StreamWriter? _wlogWriter;

    private string _authState = "disconnected";
    private Dictionary<string, object?> _authMeta = new();
    private string _pendingPhone = "";
    private string _pendingLoginPrompt = ""; // verification_code | password | name
    private bool _qrFlowActive;
    private int _qrPasswordAttempts;
    private TaskCompletionSource<string>? _qrPasswordTcs;
    private TaskCompletionSource<AuthStateDto>? _qrStepWaiterTcs;

    public event Func<string, object?, Task>? OnEvent;

    public TelegramService(AppPaths paths, AppSettings settings)
    {
        _paths = paths;
        _settings = settings;
        _media = new MediaPipeline(paths);
        _calls = new CallService(EmitAsync);

        var logPath = Path.Combine(_paths.DataDir, "wtelegram.log");
        _wlogWriter = new StreamWriter(logPath, append: true, Encoding.UTF8) { AutoFlush = true };
        WTelegram.Helpers.Log = (lvl, str) =>
        {
            if (lvl >= 2) // Session resume info + warnings + errors
            {
                try { _wlogWriter?.WriteLine($"[{DateTime.Now:HH:mm:ss} L{lvl}] {str}"); } catch { }
            }
        };
    }

    public MediaPipeline Media => _media;

    private async Task EmitAsync(string eventName, object? payload)
    {
        var handlers = OnEvent;
        if (handlers is null) return;
        foreach (var d in handlers.GetInvocationList())
        {
            try
            {
                await ((Func<string, object?, Task>)d)(eventName, payload);
            }
            catch
            {
            }
        }
    }

    private Client CreateClient()
    {
        var (apiId, apiHash) = _paths.LoadApiCredentials();
        string? ConfigProvider(string what) => what switch
        {
            "api_id" => apiId.ToString(),
            "api_hash" => apiHash,
            "session_pathname" => _paths.SessionPath,
            "phone_number" => string.IsNullOrEmpty(_pendingPhone) ? null : _pendingPhone,
            "password" => WaitForQrPasswordSync(),
            "device_model" => "ICQ 6 Telegram Desktop",
            "system_version" => "Windows 11",
            "app_version" => "6.0.7015",
            "lang_code" => "ru",
            "system_lang_code" => "ru-RU",
            _ => Client.DefaultConfig(what)
        };

        var c = new Client(ConfigProvider)
        {
            MaxAutoReconnects = 12,
            FloodRetryThreshold = 60,
        };
        ProxyConnector.ApplyToClient(c, _settings);
        return c;
    }

    private string? WaitForQrPasswordSync()
    {
        if (!_qrFlowActive)
            return null;
        var ct = _qrCts?.Token ?? CancellationToken.None;
        if (ct.IsCancellationRequested)
            return null;

        var attempt = _qrPasswordAttempts++;
        var tcs = new TaskCompletionSource<string>(TaskCreationOptions.RunContinuationsAsynchronously);
        _qrPasswordTcs = tcs;
        _authState = "waiting_password";
        _authMeta = new()
        {
            ["via_qr"] = true,
            ["hint"] = "",
            ["error"] = attempt > 0 ? "Неверный облачный пароль (2FA). Попробуйте ещё раз." : null
        };
        var dto = GetAuthState();
        _qrStepWaiterTcs?.TrySetResult(dto);
        _ = EmitAsync("auth_updated", dto);

        try
        {
            return tcs.Task.GetAwaiter().GetResult();
        }
        catch
        {
            return null;
        }
    }

    private async Task ResetUnauthenticatedClientAsync()
    {
        _qrCts?.Cancel();
        _qrFlowActive = false;
        _qrPasswordAttempts = 0;
        _qrPasswordTcs?.TrySetCanceled();
        _qrPasswordTcs = null;
        _qrStepWaiterTcs?.TrySetCanceled();
        _qrStepWaiterTcs = null;

        if (_client is not null && _client.UserId == 0)
        {
            try { await _client.DisposeAsync(); } catch { }
            _client = null;
        }
        _client ??= CreateClient();
        if (_client.Disconnected)
            await _client.ConnectAsync();
    }

    public AuthStateDto GetAuthState() =>
        new(_authState, new Dictionary<string, object?>(_authMeta), SerializeUserAsMe(_me, _myBio));

    public async Task StartAsync()
    {
        _client ??= CreateClient();
        bool hasSavedUser = _client.UserId != 0;
        if (hasSavedUser)
        {
            _authState = "disconnected";
            _authMeta = new() { ["resuming"] = true, ["last_phone"] = _settings.LastPhone };
            await EmitAsync("auth_updated", GetAuthState());
        }

        Exception? lastErr = null;
        int attempts = hasSavedUser ? 3 : 1;
        for (int attempt = 0; attempt < attempts; attempt++)
        {
            try
            {
                if (_client.Disconnected)
                    await _client.ConnectAsync();

                if (_client.UserId != 0)
                {
                    var me = await _client.LoginUserIfNeeded(null, false);
                    if (me is not null)
                    {
                        await OnAuthorizedAsync(me);
                        return;
                    }
                }
                break;
            }
            catch (RpcException rpc) when (rpc.Message.Contains("AUTH_KEY", StringComparison.OrdinalIgnoreCase)
                                           || rpc.Message.Contains("SESSION_REVOKED", StringComparison.OrdinalIgnoreCase)
                                           || rpc.Message.Contains("USER_DEACTIVATED", StringComparison.OrdinalIgnoreCase))
            {
                lastErr = rpc;
                hasSavedUser = false;
                break;
            }
            catch (Exception ex)
            {
                lastErr = ex;
                if (attempt + 1 < attempts)
                    await Task.Delay(1200 * (attempt + 1));
            }
        }

        // Only prompt login if session truly absent/revoked or unrecoverable; preserve session file on network errors!
        _authState = "waiting_phone";
        _authMeta = lastErr is null
            ? new() { ["last_phone"] = _settings.LastPhone }
            : new()
            {
                ["last_phone"] = _settings.LastPhone,
                ["error"] = $"Нет соединения с Telegram: {lastErr.Message}"
            };
        await EmitAsync("auth_updated", GetAuthState());
    }

    public async Task ReconnectWithProxyAsync()
    {
        try
        {
            _updateManager = null;
            if (_client is not null)
            {
                await _client.DisposeAsync();
                _client = null;
            }
        }
        catch
        {
            _client = null;
        }
        await StartAsync();
    }

    public async Task StopAsync()
    {
        _qrCts?.Cancel();
        if (_client is not null)
        {
            await _client.DisposeAsync();
            _client = null;
        }
    }

    public void Dispose()
    {
        _qrCts?.Cancel();
        _client?.Dispose();
        _wlogWriter?.Dispose();
    }

    private async Task OnAuthorizedAsync(User me)
    {
        _me = me;
        _users[me.id] = me;
        _inputPeers[me.id] = new InputPeerSelf();
        _media.RegisterPeer(me.id, me);

        if (_client is not null && _updateManager is null)
        {
            _updateManager = _client.WithUpdateManager(OnUpdateAsync, _paths.UpdateStatePath);
        }

        string bio = "";
        try
        {
            if (_client is not null)
            {
                var full = await _client.Users_GetFullUser(new InputUserSelf());
                bio = full.full_user.about ?? "";
            }
        }
        catch
        {
        }

        _myBio = bio;
        _isOnline = true;
        var (esDocId, _) = ExtractEmojiStatus(me.emoji_status);
        if (long.TryParse(esDocId, out var customDocId) && customDocId != 0)
        {
            _ = Task.Run(async () => { try { await ResolveCustomEmojiAsync(customDocId, preferLottieJson: false); } catch { } });
        }

        _authState = "authorized";
        _authMeta = new() { ["bio"] = _myBio };
        _qrFlowActive = false;
        _qrPasswordTcs = null;
        var st = GetAuthState();
        _qrStepWaiterTcs?.TrySetResult(st);
        await EmitAsync("auth_updated", st);
    }

    private async Task<string> TryGetPasswordHintAsync()
    {
        try
        {
            if (_client is null) return "";
            var pwd = await _client.Account_GetPassword();
            return pwd.hint ?? "";
        }
        catch
        {
            return "";
        }
    }

    // ---- Auth Flows ----

    public async Task<AuthStateDto> SendCodeAsync(string phone)
    {
        var clean = (phone ?? "").Trim();
        if (string.IsNullOrEmpty(clean))
            throw new ArgumentException("Введите номер телефона");
        if (!clean.StartsWith('+'))
            clean = "+" + clean;

        _pendingPhone = clean;
        await ResetUnauthenticatedClientAsync();

        var next = await _client!.Login(clean);
        return await HandleLoginStepResultAsync(next);
    }

    public async Task<AuthStateDto> ResendCodeAsync()
    {
        if (string.IsNullOrEmpty(_pendingPhone))
            throw new InvalidOperationException("Сначала отправьте код на номер телефона");
        return await SendCodeAsync(_pendingPhone);
    }

    public async Task<AuthStateDto> CancelAuthStepAsync()
    {
        await ResetUnauthenticatedClientAsync();
        _pendingLoginPrompt = "";
        _authState = "waiting_phone";
        _authMeta = new() { ["last_phone"] = string.IsNullOrEmpty(_pendingPhone) ? _settings.LastPhone : _pendingPhone };
        var st = GetAuthState();
        await EmitAsync("auth_updated", st);
        return st;
    }

    public async Task<AuthStateDto> SignInCodeAsync(string code)
    {
        if (_client is null) throw new InvalidOperationException("Клиент не подключён");
        var clean = new string((code ?? "").Where(char.IsDigit).ToArray());
        if (string.IsNullOrEmpty(clean))
            throw new ArgumentException("Введите код подтверждения из Telegram или SMS");
        var next = await _client.Login(clean);
        return await HandleLoginStepResultAsync(next);
    }

    public async Task<AuthStateDto> SignInPasswordAsync(string password)
    {
        if (_client is null) throw new InvalidOperationException("Клиент не подключён");
        if (string.IsNullOrEmpty(password))
            throw new ArgumentException("Введите облачный пароль (2FA)");
        if (_qrFlowActive && _qrPasswordTcs is not null)
        {
            var waiter = new TaskCompletionSource<AuthStateDto>(TaskCreationOptions.RunContinuationsAsynchronously);
            _qrStepWaiterTcs = waiter;
            _qrPasswordTcs.TrySetResult(password);
            return await waiter.Task.WaitAsync(TimeSpan.FromSeconds(15));
        }
        var next = await _client.Login(password);
        return await HandleLoginStepResultAsync(next);
    }

    private async Task<AuthStateDto> HandleLoginStepResultAsync(string? next)
    {
        if (next is null && _client?.User is not null)
        {
            await OnAuthorizedAsync(_client.User);
            return GetAuthState();
        }
        _pendingLoginPrompt = next ?? "";
        if (next == "verification_code")
        {
            _authState = "waiting_code";
            _authMeta = new()
            {
                ["phone"] = _pendingPhone,
                ["delivery"] = "app",
                ["length"] = 5
            };
        }
        else if (next == "password")
        {
            _authState = "waiting_password";
            _authMeta = new()
            {
                ["phone"] = _pendingPhone,
                ["hint"] = await TryGetPasswordHintAsync()
            };
        }
        else if (next == "name")
        {
            throw new InvalidOperationException("Этот номер не зарегистрирован в Telegram. Сначала создайте аккаунт в мобильном клиенте.");
        }
        else
        {
            _authState = "waiting_phone";
            _authMeta = new() { ["last_phone"] = _pendingPhone, ["prompt"] = next };
        }
        var st = GetAuthState();
        await EmitAsync("auth_updated", st);
        return st;
    }

    public async Task<AuthStateDto> StartQrLoginAsync()
    {
        await ResetUnauthenticatedClientAsync();

        _qrCts = new CancellationTokenSource();
        var ct = _qrCts.Token;
        _qrFlowActive = true;
        _qrPasswordAttempts = 0;

        var firstQr = new TaskCompletionSource<AuthStateDto>(TaskCreationOptions.RunContinuationsAsynchronously);
        _ = Task.Run(async () =>
        {
            try
            {
                var user = await _client!.LoginWithQRCode(async (url, expires) =>
                {
                    _authState = "waiting_qr";
                    _authMeta = new()
                    {
                        ["qr_url"] = url,
                        ["expires"] = expires.ToString("O")
                    };
                    var dto = GetAuthState();
                    firstQr.TrySetResult(dto);
                    await EmitAsync("auth_updated", dto);
                }, logoutFirst: false, ct: ct);

                if (user is not null)
                    await OnAuthorizedAsync(user);
            }
            catch (RpcException rpc) when (rpc.Message.Contains("SESSION_PASSWORD_NEEDED", StringComparison.OrdinalIgnoreCase))
            {
                _authState = "waiting_password";
                _authMeta = new() { ["via_qr"] = true, ["hint"] = await TryGetPasswordHintAsync() };
                var dto = GetAuthState();
                firstQr.TrySetResult(dto);
                _qrStepWaiterTcs?.TrySetResult(dto);
                await EmitAsync("auth_updated", dto);
            }
            catch (OperationCanceledException)
            {
                _qrFlowActive = false;
                firstQr.TrySetCanceled(ct);
                _qrStepWaiterTcs?.TrySetCanceled(ct);
            }
            catch (Exception ex)
            {
                _qrFlowActive = false;
                _authState = "waiting_phone";
                _authMeta = new()
                {
                    ["last_phone"] = string.IsNullOrEmpty(_pendingPhone) ? _settings.LastPhone : _pendingPhone,
                    ["error"] = ex.Message
                };
                var dto = GetAuthState();
                firstQr.TrySetResult(dto);
                _qrStepWaiterTcs?.TrySetResult(dto);
                await EmitAsync("auth_updated", dto);
            }
        }, ct);

        return await firstQr.Task.WaitAsync(TimeSpan.FromSeconds(10), ct);
    }

    public async Task<object> GetSecurityInfoAsync()
    {
        if (_client is null || _authState != "authorized")
            return new { has_password = false, hint = "", has_recovery = false };
        try
        {
            var info = await _client.Account_GetPassword();
            return new
            {
                has_password = info.flags.HasFlag(Account_Password.Flags.has_recovery) || info.current_algo is not null,
                hint = info.hint ?? "",
                has_recovery = info.flags.HasFlag(Account_Password.Flags.has_recovery)
            };
        }
        catch
        {
            return new { has_password = false, hint = "", has_recovery = false };
        }
    }

    public async Task<AuthStateDto> LogoutAsync()
    {
        _qrCts?.Cancel();
        if (_client is not null && _authState == "authorized")
        {
            try { await _client.Auth_LogOut(); } catch { }
        }
        _me = null;
        _myBio = "";
        _isOnline = true;
        _updateManager = null;
        _dialogsCache.Clear();
        _foldersCache.Clear();
        _notifySettingsCache.Clear();
        _dialogReadState.Clear();
        _globalNotifyUsers = null;
        _globalNotifyChats = null;
        _globalNotifyBroadcasts = null;
        _stickerSetsSummaryCache = null;
        _stickerSetCache.Clear();
        _savedGifsCache = null;
        if (_client is not null)
        {
            await _client.DisposeAsync();
            _client = null;
        }
        if (File.Exists(_paths.SessionPath))
            File.Delete(_paths.SessionPath);
        _client = CreateClient();
        await _client.ConnectAsync();
        _authState = "waiting_phone";
        _authMeta = new();
        var st = GetAuthState();
        await EmitAsync("auth_updated", st);
        return st;
    }

    // ---- Profile & Presence ----

    public async Task<UserDto> UpdateProfileAsync(string firstName, string lastName, string bio)
    {
        var client = RequireAuthorizedClient();
        var cleanBio = (bio ?? "").Trim();
        var updatedBase = await client.Account_UpdateProfile(firstName.Trim(), lastName.Trim(), cleanBio);
        if (updatedBase is User updated)
        {
            _me = updated;
            _users[updated.id] = updated;
        }
        _myBio = cleanBio;
        _authMeta["bio"] = cleanBio;
        await EmitAsync("auth_updated", GetAuthState());
        return SerializeUserAsMe(_me, _myBio)!;
    }

    public async Task SetOnlineStatusAsync(bool online)
    {
        _isOnline = online;
        if (_client is null || _authState != "authorized") return;
        try
        {
            await _client.Account_UpdateStatus(!online);
            await EmitAsync("auth_updated", GetAuthState());
        }
        catch { }
    }

    // ---- Peer Resolution ----

    private static string PeerToKey(Peer? peer) => peer switch
    {
        PeerUser pu => pu.user_id.ToString(),
        PeerChat pc => (-pc.chat_id).ToString(),
        PeerChannel pch => (-ChannelOffset - pch.channel_id).ToString(),
        _ => "0"
    };

    private static string ChatBaseToKey(ChatBase cb) => cb switch
    {
        Channel ch => (-ChannelOffset - ch.id).ToString(),
        ChannelForbidden cf => (-ChannelOffset - cf.id).ToString(),
        _ => (-cb.ID).ToString()
    };

    private (bool IsChannel, bool IsChat, long RawId) ParseKey(string chatKey)
    {
        if (!long.TryParse(chatKey, out var signedId))
            throw new ArgumentException($"Некорректный ID чата: {chatKey}");
        if (signedId <= -ChannelOffset)
            return (true, false, -ChannelOffset - signedId);
        if (signedId < 0)
            return (false, true, -signedId);
        return (false, false, signedId);
    }

    private void CacheUsersAndChats(IDictionary<long, User>? users, IDictionary<long, ChatBase>? chats)
    {
        if (users is not null)
        {
            foreach (var (id, u) in users)
            {
                if (u is null) continue;
                _users[id] = u;
                _inputPeers[id] = u.ToInputPeer();
                _media.RegisterPeer(id, u);
            }
        }
        if (chats is not null)
        {
            foreach (var (id, c) in chats)
            {
                if (c is null) continue;
                _chats[id] = c;
                var signed = long.Parse(ChatBaseToKey(c));
                _inputPeers[signed] = c.ToInputPeer();
                _media.RegisterPeer(signed, c);
            }
        }
    }

    private void CacheMessagesBase(Messages_MessagesBase res)
    {
        switch (res)
        {
            case Messages_ChannelMessages mcm:
                CacheUsersAndChats(mcm.users, mcm.chats);
                break;
            case Messages_Messages mm:
                CacheUsersAndChats(mm.users, mm.chats);
                break;
        }
    }

    private async Task<InputUserBase> ResolveInputUserAsync(string userKey)
    {
        var (_, _, rawId) = ParseKey(userKey);
        if (_me?.id == rawId)
            return new InputUserSelf();
        if (!_users.TryGetValue(rawId, out var u))
        {
            await RefreshDialogsAsync(150);
            _users.TryGetValue(rawId, out u);
        }
        if (u is null)
            throw new KeyNotFoundException($"Пользователь {userKey} не найден");
        return new InputUser(u.id, u.access_hash);
    }

    private async Task<InputPeer> ResolveInputPeerAsync(string chatKey)
    {
        var signed = long.Parse(chatKey);
        if (_inputPeers.TryGetValue(signed, out var cached))
            return cached;

        var (isChannel, isChat, rawId) = ParseKey(chatKey);
        if (isChannel || isChat)
        {
            if (_chats.TryGetValue(rawId, out var c))
            {
                var ip = c.ToInputPeer();
                _inputPeers[signed] = ip;
                return ip;
            }
        }
        else if (_users.TryGetValue(rawId, out var u))
        {
            var ip = _me?.id == rawId ? new InputPeerSelf() : u.ToInputPeer();
            _inputPeers[signed] = ip;
            return ip;
        }

        // Refresh dialogs once if entity missing
        await RefreshDialogsAsync(150);
        if (_inputPeers.TryGetValue(signed, out var afterRefresh))
            return afterRefresh;

        throw new KeyNotFoundException($"Чат {chatKey} не найден в кэше. Попробуйте обновить список диалогов.");
    }

    private async Task<IPeerInfo?> ResolvePeerInfoAsync(long signedId)
    {
        var key = signedId.ToString();
        var (isChannel, isChat, rawId) = ParseKey(key);
        if (isChannel || isChat)
        {
            if (_chats.TryGetValue(rawId, out var c)) return c;
        }
        else if (_users.TryGetValue(rawId, out var u))
        {
            return u;
        }
        await RefreshDialogsAsync(100);
        if (isChannel || isChat) return _chats.GetValueOrDefault(rawId);
        return _users.GetValueOrDefault(rawId);
    }

    private (string Name, string Avatar) LookupPeerSummary(long rawUserId)
    {
        if (_users.TryGetValue(rawUserId, out var u))
            return (DisplayName(u), $"/api/avatar/{rawUserId}");
        return ($"User {rawUserId}", $"/api/avatar/{rawUserId}");
    }

    // ---- Dialogs, Folders & Global Search ----

    public async Task<(List<FolderDto> Folders, List<DialogDto> Dialogs)> RefreshDialogsAsync(int limit = 2000)
    {
        if (_client is null || _authState != "authorized")
            return ([], []);

        // 1) Global notification defaults (Users / Groups / Channels) so category-level mutes are respected
        try { _globalNotifyUsers = await _client.Account_GetNotifySettings(new InputNotifyUsers()); } catch { }
        try { _globalNotifyChats = await _client.Account_GetNotifySettings(new InputNotifyChats()); } catch { }
        try { _globalNotifyBroadcasts = await _client.Account_GetNotifySettings(new InputNotifyBroadcasts()); } catch { }

        var allDialogsByKey = new Dictionary<string, Dialog>();
        var topMessages = new Dictionary<long, MessageBase>();

        void AbsorbParts(DialogBase[]? dialogs, MessageBase[]? messages, IDictionary<long, User>? users, IDictionary<long, ChatBase>? chats)
        {
            CacheUsersAndChats(users, chats);
            foreach (var msg in messages ?? [])
            {
                if (msg is null) continue;
                var peerKey = long.Parse(PeerToKey(msg.Peer));
                if (!topMessages.TryGetValue(peerKey, out var existingMsg) || msg.ID > existingMsg.ID)
                    topMessages[peerKey] = msg;
            }
            foreach (var db in dialogs ?? [])
            {
                if (db is not Dialog d) continue;
                var k = PeerToKey(d.peer);
                if (!allDialogsByKey.ContainsKey(k))
                    allDialogsByKey[k] = d;
            }
        }

        void AbsorbDialogs(Messages_DialogsBase dBaseResp)
        {
            if (dBaseResp is Messages_Dialogs md)
                AbsorbParts(md.dialogs, md.messages, md.users, md.chats);
        }

        // 2) Full WTelegram GetAllDialogs + explicit per-folder pagination safety net
        var allRes = await _client.Messages_GetAllDialogs();
        AbsorbDialogs(allRes);
        _updateManager?.LoadDialogs(allRes);

        foreach (int fid in new[] { 0, 1 })
        {
            try
            {
                if (await _client.Messages_GetPinnedDialogs(fid) is { } pinnedRes)
                    AbsorbParts(pinnedRes.dialogs, pinnedRes.messages, pinnedRes.users, pinnedRes.chats);
            }
            catch { }

            DateTime offsetDate = default;
            int offsetId = 0;
            InputPeer offsetPeer = InputPeer.Self;
            for (int page = 0; page < 15; page++)
            {
                Messages_DialogsBase pageResp;
                try
                {
                    pageResp = await _client.Messages_GetDialogs(offsetDate, offsetId, offsetPeer, limit: 100, folder_id: fid, exclude_pinned: true);
                }
                catch { break; }
                if (pageResp is not Messages_Dialogs md || md.dialogs is null || md.dialogs.Length == 0)
                    break;
                int before = allDialogsByKey.Count;
                AbsorbDialogs(md);

                Dialog? lastDlg = md.dialogs.OfType<Dialog>().LastOrDefault();
                if (lastDlg is null || md.dialogs.Length < 100 || allDialogsByKey.Count == before)
                    break;
                offsetId = lastDlg.top_message;
                var lpKey = long.Parse(PeerToKey(lastDlg.peer));
                offsetDate = topMessages.TryGetValue(lpKey, out var lm) ? lm.Date : DateTime.UtcNow;
                offsetPeer = ResolveDialogInputPeer(lastDlg.peer);
                if (offsetPeer is InputPeerSelf)
                    break;
            }
        }

        // 3) Address book contacts (ensures ALL Telegram contacts appear, even without recent dialogs)
        var contactUserIds = new HashSet<long>();
        try
        {
            if (await _client.Contacts_GetContacts(0) is Contacts_Contacts cc)
            {
                CacheUsersAndChats(cc.users, null);
                foreach (var c in cc.contacts ?? [])
                    contactUserIds.Add(c.user_id);
                foreach (var u in cc.users.Values)
                    contactUserIds.Add(u.id);
            }
        }
        catch { }

        DialogFilterBase[] rawFilters = [];
        try
        {
            var df = await _client.Messages_GetDialogFilters();
            rawFilters = df.filters ?? [];
        }
        catch
        {
        }

        var folders = new List<FolderDto>
        {
            new("all", "Все", "builtin"),
            new("personal", "Личные", "builtin"),
            new("contacts", "Контакты", "builtin"),
            new("groups", "Группы", "builtin"),
            new("channels", "Каналы", "builtin"),
        };
        var customFilters = new List<(string Id, DialogFilterBase Filter)>();
        foreach (var f in rawFilters)
        {
            if (f is DialogFilter df)
            {
                var fid = $"tg_{df.id}";
                customFilters.Add((fid, df));
                folders.Add(new FolderDto(fid, df.title?.text ?? $"Папка {df.id}", "telegram", df.emoticon ?? ""));
            }
            else if (f is DialogFilterChatlist dcl)
            {
                var fid = $"tg_{dcl.id}";
                customFilters.Add((fid, dcl));
                folders.Add(new FolderDto(fid, dcl.title?.text ?? $"Папка {dcl.id}", "telegram", dcl.emoticon ?? ""));
            }
        }

        var now = DateTime.UtcNow;
        var outDialogs = new List<DialogDto>();
        var seenPeerKeys = new HashSet<string>();

        foreach (var (key, d) in allDialogsByKey)
        {
            if (!seenPeerKeys.Add(key)) continue;
            var signedId = long.Parse(key);

            User? user = d.peer is PeerUser pu ? _users.GetValueOrDefault(pu.user_id) : null;
            ChatBase? chat = d.peer is PeerChat pc ? _chats.GetValueOrDefault(pc.chat_id)
                           : d.peer is PeerChannel pch ? _chats.GetValueOrDefault(pch.channel_id)
                           : null;
            if (user is null && chat is null) continue;

            var kind = ClassifyPeer(user, chat);
            var (status, lastSeen) = user is not null ? MapUserStatus(user) : ("offline", null);
            if (kind == "saved") status = "online";

            var title = kind == "saved"
                ? "Избранное"
                : user is not null ? DisplayName(user) : (chat?.Title ?? $"Chat {signedId}");

            if (d.notify_settings is not null)
                _notifySettingsCache[key] = d.notify_settings;
            var muted = EvaluateMuted(d.notify_settings, kind, now);
            var archived = d.folder_id == 1;
            var pinned = d.flags.HasFlag(Dialog.Flags.pinned);
            bool isContact = user is not null && (user.flags.HasFlag(User.Flags.contact) || contactUserIds.Contains(user.id));

            _dialogReadState[key] = (d.read_inbox_max_id, d.top_message, d.unread_count);

            LastMessageDto? lastMsg = null;
            DateTime? sortDate = null;
            if (topMessages.TryGetValue(signedId, out var topMb))
            {
                lastMsg = SerializeLastMessage(topMb);
                sortDate = topMb.Date;
            }

            var folderIds = new List<string> { "all" };
            if (kind is "user" or "bot" or "saved") folderIds.Add("personal");
            else if (kind is "group" or "supergroup" or "forum") folderIds.Add("groups");
            else if (kind == "channel") folderIds.Add("channels");
            if (isContact) folderIds.Add("contacts");

            var (esDocId, esTitle) = ExtractEmojiStatus(user?.emoji_status);

            var dto = new DialogDto(
                Id: key,
                Kind: kind,
                Title: title,
                Username: user?.username ?? (chat as Channel)?.username ?? "",
                Phone: user?.phone ?? "",
                Status: status,
                LastSeen: lastSeen,
                Pinned: pinned,
                Archived: archived,
                UnreadCount: d.unread_count,
                UnreadMentionsCount: d.unread_mentions_count,
                Muted: muted,
                Verified: user?.flags.HasFlag(User.Flags.verified) == true || (chat as Channel)?.flags.HasFlag(Channel.Flags.verified) == true,
                Scam: user?.flags.HasFlag(User.Flags.scam) == true || (chat as Channel)?.flags.HasFlag(Channel.Flags.scam) == true,
                IsContact: isContact,
                IsMutualContact: user?.flags.HasFlag(User.Flags.mutual_contact) == true,
                ParticipantsCount: (chat as Channel)?.participants_count ?? (chat as Chat)?.participants_count,
                CanSend: CanSendTo(user, chat),
                AvatarUrl: key,
                LastMessage: lastMsg,
                Date: sortDate?.ToString("O"),
                FolderIds: folderIds,
                ReadInboxMaxId: d.read_inbox_max_id,
                TopMessageId: d.top_message,
                EmojiStatusDocId: esDocId,
                EmojiStatusTitle: esTitle
            );

            foreach (var (fid, rf) in customFilters)
            {
                if (DialogMatchesFilter(dto, rf))
                    folderIds.Add(fid);
            }
            outDialogs.Add(dto);
        }

        // 4) Append remaining contacts from Telegram address book (people with no active dialog yet)
        foreach (var uid in contactUserIds)
        {
            var key = uid.ToString();
            if (!seenPeerKeys.Add(key)) continue;
            if (!_users.TryGetValue(uid, out var user) || user is null || user.flags.HasFlag(User.Flags.deleted))
                continue;

            var kind = ClassifyPeer(user, null);
            var (status, lastSeen) = MapUserStatus(user);
            var muted = EvaluateMuted(_notifySettingsCache.GetValueOrDefault(key), kind, now);
            var (esDocId, esTitle) = ExtractEmojiStatus(user.emoji_status);
            var folderIds = new List<string> { "all", "personal", "contacts" };

            var dto = new DialogDto(
                Id: key,
                Kind: kind,
                Title: kind == "saved" ? "Избранное" : DisplayName(user),
                Username: user.username ?? "",
                Phone: user.phone ?? "",
                Status: status,
                LastSeen: lastSeen,
                Pinned: false,
                Archived: false,
                UnreadCount: 0,
                UnreadMentionsCount: 0,
                Muted: muted,
                Verified: user.flags.HasFlag(User.Flags.verified),
                Scam: user.flags.HasFlag(User.Flags.scam),
                IsContact: true,
                IsMutualContact: user.flags.HasFlag(User.Flags.mutual_contact),
                ParticipantsCount: null,
                CanSend: true,
                AvatarUrl: key,
                LastMessage: null,
                Date: null,
                FolderIds: folderIds,
                ReadInboxMaxId: 0,
                TopMessageId: 0,
                EmojiStatusDocId: esDocId,
                EmojiStatusTitle: esTitle
            );

            foreach (var (fid, rf) in customFilters)
            {
                if (DialogMatchesFilter(dto, rf))
                    folderIds.Add(fid);
            }
            outDialogs.Add(dto);
        }

        var ordered = outDialogs
            .OrderByDescending(d => d.Pinned)
            .ThenByDescending(d => d.Date ?? "")
            .ThenBy(d => d.Title, StringComparer.OrdinalIgnoreCase);

        _dialogsCache = (limit > 0 && limit < outDialogs.Count ? ordered.Take(limit) : ordered).ToList();
        _foldersCache = folders;
        return (_foldersCache, _dialogsCache);
    }

    public bool IsChatMuted(string chatId)
    {
        var now = DateTime.UtcNow;
        if (_notifySettingsCache.TryGetValue(chatId, out var pns))
        {
            var kind = _dialogsCache.FirstOrDefault(d => d.Id == chatId)?.Kind
                ?? (long.TryParse(chatId, out var sid) && sid <= -ChannelOffset ? "channel" : sid < 0 ? "group" : "user");
            return EvaluateMuted(pns, kind, now);
        }
        var cached = _dialogsCache.FirstOrDefault(d => d.Id == chatId);
        if (cached is not null)
            return cached.Muted;
        var fallbackKind = long.TryParse(chatId, out var idVal) && idVal <= -ChannelOffset ? "channel" : idVal < 0 ? "group" : "user";
        return EvaluateMuted(null, fallbackKind, now);
    }

    private InputPeer ResolveDialogInputPeer(Peer peer)
    {
        var k = long.Parse(PeerToKey(peer));
        if (_inputPeers.TryGetValue(k, out var ip))
            return ip;
        return peer switch
        {
            PeerUser pu => _users.TryGetValue(pu.user_id, out var u) ? u.ToInputPeer() : new InputPeerUser(pu.user_id, 0),
            PeerChat pc => new InputPeerChat(pc.chat_id),
            PeerChannel pch => _chats.TryGetValue(pch.channel_id, out var ch) ? ch.ToInputPeer() : new InputPeerChannel(pch.channel_id, 0),
            _ => InputPeer.Self
        };
    }

    private bool EvaluateMuted(PeerNotifySettings? pns, string kind, DateTime utcNow)
    {
        if (pns is not null)
        {
            if (pns.flags.HasFlag(PeerNotifySettings.Flags.has_silent) && pns.silent)
                return true;
            if (pns.flags.HasFlag(PeerNotifySettings.Flags.has_mute_until))
                return pns.mute_until > utcNow;
        }

        var category = kind switch
        {
            "user" or "bot" or "saved" => _globalNotifyUsers,
            "channel" => _globalNotifyBroadcasts,
            _ => _globalNotifyChats
        };
        if (category is not null)
        {
            if (category.flags.HasFlag(PeerNotifySettings.Flags.has_silent) && category.silent)
                return true;
            if (category.flags.HasFlag(PeerNotifySettings.Flags.has_mute_until) && category.mute_until > utcNow)
                return true;
        }
        return false;
    }

    public async Task<List<DialogDto>> SearchGlobalAsync(string query)
    {
        if (_client is null || _authState != "authorized") return [];
        var q = (query ?? "").Trim();
        var rawQ = q.TrimStart('@');
        if (string.IsNullOrEmpty(rawQ)) return [];

        var local = _dialogsCache
            .Where(d => d.Title.Contains(q, StringComparison.OrdinalIgnoreCase)
                     || (!string.IsNullOrEmpty(d.Username) && d.Username.Contains(rawQ, StringComparison.OrdinalIgnoreCase)))
            .ToList();
        var seen = local.Select(d => d.Id).ToHashSet();

        void AddFoundUser(User u)
        {
            var key = u.id.ToString();
            if (!seen.Add(key)) return;
            var (st, ls) = MapUserStatus(u);
            var kind = u.IsBot ? "bot" : "user";
            local.Add(new DialogDto(
                key, kind, DisplayName(u), u.username ?? "", u.phone ?? "",
                st, ls, false, false, 0, 0, false,
                u.flags.HasFlag(User.Flags.verified), u.flags.HasFlag(User.Flags.scam),
                u.flags.HasFlag(User.Flags.contact), u.flags.HasFlag(User.Flags.mutual_contact),
                null, true, $"/api/avatar/{key}", null, null, ["all", "personal"]
            ));
        }

        void AddFoundChat(ChatBase c)
        {
            var key = ChatBaseToKey(c);
            if (!seen.Add(key)) return;
            var kind = ClassifyPeer(null, c);
            var folder = kind == "channel" ? "channels" : "groups";
            local.Add(new DialogDto(
                key, kind, c.Title, (c as Channel)?.username ?? "", "",
                "offline", null, false, false, 0, 0, false,
                (c as Channel)?.flags.HasFlag(Channel.Flags.verified) == true,
                (c as Channel)?.flags.HasFlag(Channel.Flags.scam) == true,
                false, false,
                (c as Channel)?.participants_count ?? (c as Chat)?.participants_count,
                CanSendTo(null, c), $"/api/avatar/{key}", null, null, ["all", folder]
            ));
        }

        try
        {
            var res = await _client.Contacts_Search(rawQ, limit: 35);
            CacheUsersAndChats(res.users, res.chats);

            foreach (var peer in (res.my_results ?? []).Concat(res.results ?? []))
            {
                if (peer is PeerUser pu && res.users.TryGetValue(pu.user_id, out var u)) AddFoundUser(u);
                else if (peer is PeerChat pc && res.chats.TryGetValue(pc.chat_id, out var ch)) AddFoundChat(ch);
                else if (peer is PeerChannel pch && res.chats.TryGetValue(pch.channel_id, out var ch2)) AddFoundChat(ch2);
            }
            foreach (var u in res.users.Values) AddFoundUser(u);
            foreach (var c in res.chats.Values) AddFoundChat(c);
        }
        catch
        {
        }

        // Exact @username fallback (finds bots/channels missed by substring search)
        if (rawQ.Length >= 4 && !rawQ.Contains(' '))
        {
            try
            {
                var resolved = await _client.Contacts_ResolveUsername(rawQ);
                CacheUsersAndChats(resolved.users, resolved.chats);
                if (resolved.User is User ru) AddFoundUser(ru);
                if (resolved.Chat is ChatBase rc) AddFoundChat(rc);
            }
            catch
            {
            }
        }
        return local;
    }

    public async Task<List<ForumTopicDto>> GetForumTopicsAsync(string chatId)
    {
        if (_client is null) return [];
        var (isChannel, _, rawId) = ParseKey(chatId);
        if (!isChannel || !_chats.TryGetValue(rawId, out var cb) || cb is not Channel ch || !ch.flags.HasFlag(Channel.Flags.forum))
            return [];

        var res = await _client.Channels_GetAllForumTopics(ch);
        var outTopics = new List<ForumTopicDto>();
        foreach (var tb in res.topics ?? [])
        {
            if (tb is ForumTopic ft)
            {
                outTopics.Add(new ForumTopicDto(
                    ft.id,
                    ft.title,
                    ft.unread_count,
                    ft.flags.HasFlag(ForumTopic.Flags.pinned),
                    ft.flags.HasFlag(ForumTopic.Flags.closed),
                    $"#{ft.icon_color:x6}"
                ));
            }
        }
        return outTopics;
    }

    public async Task<ChatInfoDto> GetChatInfoAsync(string chatId)
    {
        var client = RequireAuthorizedClient();
        var ip = await ResolveInputPeerAsync(chatId);
        var (isChannel, isChat, rawId) = ParseKey(chatId);

        User? user = (!isChannel && !isChat) ? _users.GetValueOrDefault(rawId) : null;
        ChatBase? chat = (isChannel || isChat) ? _chats.GetValueOrDefault(rawId) : null;

        var kind = ClassifyPeer(user, chat);
        var title = kind == "saved" ? "Избранное" : user is not null ? DisplayName(user) : (chat?.Title ?? chatId);
        var username = user?.username ?? (chat as Channel)?.username ?? "";
        var phone = user?.phone ?? "";
        var verified = user?.flags.HasFlag(User.Flags.verified) == true || (chat as Channel)?.flags.HasFlag(Channel.Flags.verified) == true;
        var bio = "";
        string? st = null, ls = null;
        int? participants = (chat as Channel)?.participants_count ?? (chat as Chat)?.participants_count;
        bool blocked = false, activeCall = false;
        var members = new List<MemberDto>();
        var topics = new List<ForumTopicDto>();

        if (user is not null)
        {
            (st, ls) = MapUserStatus(user);
            try
            {
                var iu = await ResolveInputUserAsync(chatId);
                var full = await client.Users_GetFullUser(iu);
                bio = full.full_user.about ?? "";
                blocked = full.full_user.flags.HasFlag(UserFull.Flags.blocked);
            }
            catch
            {
            }
        }
        else if (chat is Channel ch)
        {
            try
            {
                var full = await client.Channels_GetFullChannel(ch);
                CacheUsersAndChats(full.users, full.chats);
                if (full.full_chat is ChannelFull cf)
                {
                    bio = cf.about ?? "";
                    if (cf.participants_count > 0) participants = cf.participants_count;
                    activeCall = cf.call is not null;
                }
            }
            catch
            {
            }

            if (ch.IsGroup)
            {
                try
                {
                    var p = await client.Channels_GetParticipants(ch, new ChannelParticipantsRecent(), 0, 100);
                    CacheUsersAndChats(p.users, p.chats);
                    foreach (var u in p.users.Values)
                    {
                        var (ust, uls) = MapUserStatus(u);
                        members.Add(new MemberDto(u.id.ToString(), DisplayName(u), u.username ?? "", ust, uls, $"/api/avatar/{u.id}"));
                    }
                }
                catch
                {
                }
                if (ch.flags.HasFlag(Channel.Flags.forum))
                    topics = await GetForumTopicsAsync(chatId);
            }
        }
        else if (chat is Chat basic)
        {
            try
            {
                var full = await client.Messages_GetFullChat(basic.id);
                CacheUsersAndChats(full.users, full.chats);
                if (full.full_chat is ChatFull cf)
                {
                    bio = cf.about ?? "";
                    activeCall = cf.call is not null;
                }
                foreach (var u in full.users.Values)
                {
                    var (ust, uls) = MapUserStatus(u);
                    members.Add(new MemberDto(u.id.ToString(), DisplayName(u), u.username ?? "", ust, uls, $"/api/avatar/{u.id}"));
                }
            }
            catch
            {
            }
        }

        return new ChatInfoDto(
            chatId, kind, title, username, phone, verified, CanSendTo(user, chat),
            $"/api/avatar/{chatId}", bio, st, ls, participants,
            user?.flags.HasFlag(User.Flags.contact) == true, blocked, activeCall, members, topics
        );
    }

    // ---- Messages, Channels & History ----

    public async Task<MessagesPageDto> GetMessagesAsync(string chatId, int limit = 50, int offsetId = 0, int? topicId = null, int addOffset = 0, bool jumpToUnread = false)
    {
        var client = RequireAuthorizedClient();
        var ip = await ResolveInputPeerAsync(chatId);

        _dialogReadState.TryGetValue(chatId, out var readState);
        bool anchoredAtUnread = false;
        int effectiveOffsetId = offsetId;
        int effectiveAddOffset = addOffset;

        if (jumpToUnread && topicId is null && offsetId == 0 && readState.UnreadCount > 0 && readState.ReadInboxMaxId > 0)
        {
            anchoredAtUnread = true;
            effectiveOffsetId = readState.ReadInboxMaxId;
            effectiveAddOffset = -Math.Max(15, limit / 2);
        }

        Messages_MessagesBase res;
        if (topicId is int tid && tid > 0)
        {
            res = await client.Messages_GetReplies(ip, tid, offset_id: effectiveOffsetId, add_offset: effectiveAddOffset, limit: limit);
        }
        else
        {
            res = await client.Messages_GetHistory(ip, offset_id: effectiveOffsetId, add_offset: effectiveAddOffset, limit: limit);
        }

        CacheMessagesBase(res);

        var msgLookup = new Dictionary<int, Message>();
        var rawMsgs = new List<MessageBase>();
        var seenIds = new HashSet<int>();
        foreach (var mb in res.Messages)
        {
            if (mb is null or MessageEmpty || !seenIds.Add(mb.ID)) continue;
            rawMsgs.Add(mb);
            if (mb is Message m)
                msgLookup[m.id] = m;
        }

        // Batch-fetch missing reply previews cleanly without crashing on deleted messages
        var missingReplies = rawMsgs
            .OfType<Message>()
            .Select(m => m.reply_to is MessageReplyHeader r ? r.reply_to_msg_id : 0)
            .Where(id => id > 0 && !msgLookup.ContainsKey(id))
            .Distinct()
            .Take(25)
            .ToArray();

        if (missingReplies.Length > 0)
        {
            try
            {
                var inputs = missingReplies.Select(id => (InputMessage)new InputMessageID { id = id }).ToArray();
                var repRes = await client.GetMessages(ip, inputs);
                CacheMessagesBase(repRes);
                foreach (var rm in repRes.Messages.OfType<Message>())
                    msgLookup[rm.id] = rm;
            }
            catch
            {
            }
        }

        var serialized = rawMsgs
            .Select(mb => SerializeMessage(chatId, mb, msgLookup))
            .Where(dto => dto is not null)
            .Select(dto => dto!)
            .OrderBy(m => m.Id)
            .ToList();

        MessageDto? pinnedMsg = null;
        if (offsetId == 0)
        {
            try
            {
                var pinRes = await client.Messages_Search(ip, "", filter: new InputMessagesFilterPinned(), limit: 1);
                CacheMessagesBase(pinRes);
                var pm = pinRes.Messages.FirstOrDefault(m => m is not MessageEmpty);
                if (pm is not null)
                    pinnedMsg = SerializeMessage(chatId, pm, msgLookup);
            }
            catch
            {
            }
        }

        int newestLoadedId = serialized.LastOrDefault()?.Id ?? 0;
        bool hasMoreNewer = newestLoadedId > 0 && readState.TopMessageId > 0 && newestLoadedId < readState.TopMessageId;
        bool hasMoreOlder = rawMsgs.Count >= Math.Max(10, limit - 2) && (effectiveAddOffset >= 0 || anchoredAtUnread);

        return new MessagesPageDto(
            chatId,
            serialized,
            pinnedMsg,
            hasMoreOlder,
            readState.ReadInboxMaxId,
            hasMoreNewer,
            anchoredAtUnread
        );
    }

    public async Task<List<MessageDto>> SearchMessagesAsync(string chatId, string query, int limit = 40)
    {
        var client = RequireAuthorizedClient();
        var ip = await ResolveInputPeerAsync(chatId);
        var res = await client.Messages_Search(ip, query, limit: limit);
        CacheMessagesBase(res);
        return res.Messages
            .Select(m => SerializeMessage(chatId, m, null))
            .Where(d => d is not null)
            .Select(d => d!)
            .ToList();
    }

    public async Task<MessageDto> SendMessageAsync(string chatId, string text, int? replyToId = null, int? topicId = null, string? parseMode = null)
    {
        var client = RequireAuthorizedClient();
        var ip = await ResolveInputPeerAsync(chatId);
        var sent = await client.SendMessageAsync(ip, text, reply_to_msg_id: replyToId ?? topicId ?? 0);
        var dto = SerializeMessage(chatId, sent, null)!;
        await EmitAsync("message_new", dto);
        return dto;
    }

    private static (int DurationSec, byte[]? Waveform) ComputeVoiceMetadata(string filePath)
    {
        try
        {
            if (filePath.EndsWith(".wav", StringComparison.OrdinalIgnoreCase))
            {
                using var fs = File.OpenRead(filePath);
                using var br = new BinaryReader(fs);
                if (fs.Length > 44 && new string(br.ReadChars(4)) == "RIFF")
                {
                    fs.Position = 28;
                    int byteRate = Math.Max(1, br.ReadInt32());
                    fs.Position = 40;
                    int dataSize = Math.Max(0, br.ReadInt32());
                    int sec = Math.Max(1, (int)Math.Round(dataSize / (double)byteRate));

                    var peaks = new byte[100];
                    int bytesPerSample = 2;
                    int totalSamples = Math.Min(dataSize, (int)(fs.Length - 44)) / bytesPerSample;
                    int step = Math.Max(1, totalSamples / 100);
                    for (int i = 0; i < 100 && i * step < totalSamples; i++)
                    {
                        fs.Position = 44 + (long)i * step * bytesPerSample;
                        int sampleMax = 0;
                        int probeCount = Math.Min(step, 128);
                        for (int j = 0; j < probeCount && fs.Position + 2 <= fs.Length; j++)
                        {
                            short s = br.ReadInt16();
                            int abs = Math.Abs((int)s);
                            if (abs > sampleMax) sampleMax = abs;
                        }
                        peaks[i] = (byte)Math.Clamp(sampleMax * 31 / 32768, 0, 31);
                    }
                    // Pack 100 5-bit samples -> 63 bytes per Telegram spec
                    var packed = new byte[63];
                    for (int i = 0; i < 100; i++)
                    {
                        int bitPos = i * 5;
                        int byteIdx = bitPos / 8;
                        int bitOff = bitPos % 8;
                        int val = peaks[i] & 0x1F;
                        packed[byteIdx] |= (byte)(val << bitOff);
                        if (bitOff > 3 && byteIdx + 1 < packed.Length)
                            packed[byteIdx + 1] |= (byte)(val >> (8 - bitOff));
                    }
                    return (sec, packed);
                }
            }
        }
        catch { }
        return (1, null);
    }

    public async Task<MessageDto> SendFileAsync(
        string chatId,
        string filePath,
        string filename,
        string caption,
        int? replyToId,
        int? topicId,
        bool voiceNote,
        bool videoNote,
        bool forceDocument,
        string? transferId)
    {
        var client = RequireAuthorizedClient();
        var ip = await ResolveInputPeerAsync(chatId);

        void Progress(long transmitted, long totalSize)
        {
            if (string.IsNullOrEmpty(transferId)) return;
            _ = EmitAsync("transfer_progress", new
            {
                transfer_id = transferId,
                chat_id = chatId,
                filename,
                current = transmitted,
                total = totalSize,
                done = transmitted >= totalSize
            });
        }

        await using var fs = File.OpenRead(filePath);
        var uploaded = await client.UploadFileAsync(fs, filename, Progress);
        var ext = Path.GetExtension(filename).ToLowerInvariant();
        var mime = MediaPipeline.GuessMime(filename, null);

        Message sent;
        if (!forceDocument && !voiceNote && !videoNote && ext is ".jpg" or ".jpeg" or ".png" or ".webp" && uploaded is not null)
        {
            var media = new InputMediaUploadedPhoto { file = uploaded };
            sent = await client.SendMessageAsync(ip, caption ?? "", media: media, reply_to_msg_id: replyToId ?? topicId ?? 0);
        }
        else
        {
            var attrs = new List<DocumentAttribute>
            {
                new DocumentAttributeFilename { file_name = filename }
            };
            if (voiceNote)
            {
                var (durSec, waveform) = ComputeVoiceMetadata(filePath);
                attrs.Add(new DocumentAttributeAudio
                {
                    flags = DocumentAttributeAudio.Flags.voice | (waveform is not null ? DocumentAttributeAudio.Flags.has_waveform : 0),
                    duration = Math.Max(1, durSec),
                    waveform = waveform
                });
            }
            if (videoNote)
                attrs.Add(new DocumentAttributeVideo { flags = DocumentAttributeVideo.Flags.round_message | DocumentAttributeVideo.Flags.supports_streaming, w = 360, h = 360, duration = 1 });

            var docMedia = new InputMediaUploadedDocument
            {
                flags = forceDocument ? InputMediaUploadedDocument.Flags.force_file : 0,
                file = uploaded,
                mime_type = mime,
                attributes = attrs.ToArray()
            };
            sent = await client.SendMessageAsync(ip, caption ?? "", media: docMedia, reply_to_msg_id: replyToId ?? topicId ?? 0);
        }

        var dto = SerializeMessage(chatId, sent, null)!;
        await EmitAsync("message_new", dto);
        return dto;
    }

    public async Task<MessageDto> SendCachedDocumentAsync(string chatId, string docId, string accessHash, string fileReferenceB64, int? replyToId, int? topicId)
    {
        var client = RequireAuthorizedClient();
        var ip = await ResolveInputPeerAsync(chatId);
        var inputDoc = new InputDocument
        {
            id = long.Parse(docId),
            access_hash = long.Parse(accessHash),
            file_reference = Convert.FromBase64String(fileReferenceB64)
        };
        var sent = await client.SendMessageAsync(ip, "", media: new InputMediaDocument { id = inputDoc }, reply_to_msg_id: replyToId ?? topicId ?? 0);
        var dto = SerializeMessage(chatId, sent, null)!;
        await EmitAsync("message_new", dto);
        return dto;
    }

    public async Task<MessageDto> EditMessageAsync(string chatId, int msgId, string text)
    {
        var client = RequireAuthorizedClient();
        var ip = await ResolveInputPeerAsync(chatId);
        var upd = await client.Messages_EditMessage(ip, msgId, message: text);
        // Fetch edited message to get fresh entities cleanly
        var fetched = await FetchSingleMessageAsync(chatId, msgId);
        var dto = fetched is not null
            ? SerializeMessage(chatId, fetched, null)!
            : new MessageDto(msgId, chatId, DateTime.UtcNow.ToString("O"), DateTime.UtcNow.ToString("O"), true, _me?.id.ToString(), DisplayName(_me), null, text, [], null, null, false, null, null, null, [], null, null);
        await EmitAsync("message_edited", dto);
        return dto;
    }

    public async Task DeleteMessagesAsync(string chatId, List<int> msgIds, bool revoke = true)
    {
        var client = RequireAuthorizedClient();
        var ip = await ResolveInputPeerAsync(chatId);
        await client.DeleteMessages(ip, msgIds.ToArray());
        await EmitAsync("messages_deleted", new { chat_id = chatId, ids = msgIds });
    }

    public async Task<List<MessageDto>> ForwardMessagesAsync(string fromChatId, string toChatId, List<int> msgIds)
    {
        var client = RequireAuthorizedClient();
        var fromIp = await ResolveInputPeerAsync(fromChatId);
        var toIp = await ResolveInputPeerAsync(toChatId);
        var msgs = await client.ForwardMessagesAsync(fromIp, msgIds.ToArray(), toIp);
        var outList = new List<MessageDto>();
        foreach (var m in msgs)
        {
            var dto = SerializeMessage(toChatId, m, null);
            if (dto is not null)
            {
                outList.Add(dto);
                await EmitAsync("message_new", dto);
            }
        }
        return outList;
    }

    public async Task SendReactionAsync(string chatId, int msgId, string? emoji)
    {
        var client = RequireAuthorizedClient();
        var ip = await ResolveInputPeerAsync(chatId);
        Reaction[] reaction = string.IsNullOrEmpty(emoji) ? [] : [new ReactionEmoji { emoticon = emoji }];
        await client.Messages_SendReaction(ip, msgId, reaction, add_to_recent: true);
        try
        {
            var updated = await FetchSingleMessageAsync(chatId, msgId);
            if (updated is not null && SerializeMessage(chatId, updated, null) is { } dto)
                await EmitAsync("message_edited", dto);
        }
        catch { }
    }

    public async Task<string?> ClickInlineButtonAsync(string chatId, int msgId, KeyboardButtonDto button)
    {
        if (button.Kind != "callback" || string.IsNullOrEmpty(button.DataB64))
            return null;
        var client = RequireAuthorizedClient();
        var ip = await ResolveInputPeerAsync(chatId);
        var data = Convert.FromBase64String(button.DataB64);
        var ans = await client.Messages_GetBotCallbackAnswer(ip, msgId, data);
        return ans?.message;
    }

    public async Task ToggleTodoItemAsync(string chatId, int msgId, int todoId, bool completed)
    {
        var client = RequireAuthorizedClient();
        var ip = await ResolveInputPeerAsync(chatId);
        await client.Messages_ToggleTodoCompleted(ip, msgId,
            completed ? [todoId] : [],
            completed ? [] : [todoId]);
        var updated = await FetchSingleMessageAsync(chatId, msgId);
        if (updated is not null && SerializeMessage(chatId, updated, null) is { } dto)
            await EmitAsync("message_edited", dto);
    }

    public async Task<MessageDto> VotePollAsync(string chatId, int msgId, List<string> optionsB64)
    {
        var client = RequireAuthorizedClient();
        var ip = await ResolveInputPeerAsync(chatId);
        var opts = optionsB64.Select(b => Encoding.UTF8.GetString(Convert.FromBase64String(b))).ToArray();
        await client.Messages_SendVote(ip, msgId, opts);
        var updated = await FetchSingleMessageAsync(chatId, msgId);
        var dto = SerializeMessage(chatId, updated!, null)!;
        await EmitAsync("message_edited", dto);
        return dto;
    }

    public async Task PinMessageAsync(string chatId, int msgId, bool unpin = false)
    {
        var client = RequireAuthorizedClient();
        var ip = await ResolveInputPeerAsync(chatId);
        await client.Messages_UpdatePinnedMessage(ip, msgId, unpin: unpin);
    }

    public async Task MarkReadAsync(string chatId, int? maxId = null)
    {
        if (_client is null || _settings.StealthRead || _authState != "authorized") return;
        try
        {
            var ip = await ResolveInputPeerAsync(chatId);
            int targetMaxId = maxId ?? 0;
            if (_dialogReadState.TryGetValue(chatId, out var prev))
            {
                if (targetMaxId > 0 && targetMaxId <= prev.ReadInboxMaxId)
                    return;
            }
            await _client.ReadHistory(ip, targetMaxId);

            bool fullyRead = targetMaxId == 0 || (prev.TopMessageId > 0 && targetMaxId >= prev.TopMessageId);
            int nextReadMax = Math.Max(prev.ReadInboxMaxId, targetMaxId > 0 ? targetMaxId : prev.TopMessageId);
            int nextUnread = fullyRead ? 0 : Math.Max(0, prev.UnreadCount);
            _dialogReadState[chatId] = (nextReadMax, prev.TopMessageId, nextUnread);

            await EmitAsync("chat_read", new { chat_id = chatId, max_id = nextReadMax, fully_read = fullyRead });
        }
        catch
        {
        }
    }

    public async Task SendTypingAsync(string chatId, string action = "typing")
    {
        if (_client is null || _authState != "authorized") return;
        try
        {
            var ip = await ResolveInputPeerAsync(chatId);
            SendMessageAction act = action switch
            {
                "recording" => new SendMessageRecordAudioAction(),
                "uploading" => new SendMessageUploadDocumentAction(),
                _ => new SendMessageTypingAction()
            };
            await _client.Messages_SetTyping(ip, act);
        }
        catch
        {
        }
    }

    // ---- Chat & Contact Management ----

    public async Task SetChatPinnedAsync(string chatId, bool pinned)
    {
        var client = RequireAuthorizedClient();
        var ip = await ResolveInputPeerAsync(chatId);
        await client.Messages_ToggleDialogPin(new InputDialogPeer { peer = ip }, pinned);
    }

    public async Task SetChatMutedAsync(string chatId, bool muted)
    {
        var client = RequireAuthorizedClient();
        var ip = await ResolveInputPeerAsync(chatId);
        var until = muted ? DateTime.UtcNow.AddYears(10) : DateTime.MinValue;
        var pns = new PeerNotifySettings
        {
            mute_until = until,
            flags = PeerNotifySettings.Flags.has_mute_until
        };
        await client.Account_UpdateNotifySettings(new InputNotifyPeer { peer = ip }, new InputPeerNotifySettings { mute_until = until, flags = InputPeerNotifySettings.Flags.has_mute_until });
        _notifySettingsCache[chatId] = pns;
        _dialogsCache = _dialogsCache.Select(d => d.Id == chatId ? d with { Muted = muted } : d).ToList();
        await EmitAsync("dialog_muted", new { chat_id = chatId, muted });
    }

    public async Task SetChatArchivedAsync(string chatId, bool archived)
    {
        var client = RequireAuthorizedClient();
        var ip = await ResolveInputPeerAsync(chatId);
        await client.Folders_EditPeerFolders([new InputFolderPeer { peer = ip, folder_id = archived ? 1 : 0 }]);
    }

    public async Task<(string ChatId, string Title)> CreateGroupAsync(string title, List<string> userIds)
    {
        var client = RequireAuthorizedClient();
        var users = new List<InputUserBase>();
        foreach (var uid in userIds)
            users.Add(await ResolveInputUserAsync(uid));
        var inv = await client.Messages_CreateChat(users.ToArray(), title.Trim());
        if (inv.updates is UpdatesBase ub) CacheUsersAndChats(ub.Users, ub.Chats);
        var created = inv.updates is Updates u ? u.chats.Values.FirstOrDefault() : null;
        return created is not null ? (ChatBaseToKey(created), created.Title) : ("0", title.Trim());
    }

    public async Task<(string ChatId, string Title)> CreateChannelAsync(string title, string about, bool megagroup)
    {
        var client = RequireAuthorizedClient();
        var ub = await client.Channels_CreateChannel(title.Trim(), about.Trim(), broadcast: !megagroup, megagroup: megagroup);
        CacheUsersAndChats(ub.Users, ub.Chats);
        var ch = ub.Chats.Values.FirstOrDefault();
        return ch is not null ? (ChatBaseToKey(ch), ch.Title) : ("0", title.Trim());
    }

    public async Task<(string ChatId, string Title)> JoinChatAsync(string query)
    {
        var client = RequireAuthorizedClient();
        var q = query.Trim();
        if (long.TryParse(q, out _))
        {
            var (_, _, rawId) = ParseKey(q);
            if (_chats.TryGetValue(rawId, out var cb) && cb is Channel targetCh)
            {
                await client.Channels_JoinChannel(targetCh);
                return (q, targetCh.Title);
            }
        }
        if (q.Contains("t.me/+") || q.Contains("joinchat/"))
        {
            var joined = await client.AnalyzeInviteLink(q, join: true);
            if (joined is not null)
            {
                _chats[joined.ID] = joined;
                return (ChatBaseToKey(joined), joined.Title);
            }
            return ("0", q);
        }
        var uname = q.Replace("https://t.me/", "").TrimStart('@').Trim('/');
        var resolved = await client.Contacts_ResolveUsername(uname);
        CacheUsersAndChats(resolved.users, resolved.chats);
        if (resolved.Chat is Channel ch)
        {
            await client.Channels_JoinChannel(ch);
            return (ChatBaseToKey(ch), ch.Title);
        }
        if (resolved.User is User u)
            return (u.id.ToString(), DisplayName(u));
        throw new InvalidOperationException("Не удалось найти чат или канал по ссылке");
    }

    public async Task LeaveChatAsync(string chatId)
    {
        var client = RequireAuthorizedClient();
        var ip = await ResolveInputPeerAsync(chatId);
        await client.LeaveChat(ip);
    }

    public async Task AddGroupUsersAsync(string chatId, List<string> userIds)
    {
        var client = RequireAuthorizedClient();
        var ip = await ResolveInputPeerAsync(chatId);
        foreach (var uid in userIds)
            await client.AddChatUser(ip, await ResolveInputUserAsync(uid));
    }

    public async Task AddContactAsync(string userId, string firstName, string lastName)
    {
        var client = RequireAuthorizedClient();
        var iu = await ResolveInputUserAsync(userId);
        var raw = long.Parse(userId);
        var phone = _users.GetValueOrDefault(raw)?.phone ?? "";
        await client.Contacts_AddContact(iu, firstName, lastName, phone);
    }

    public async Task SetUserBlockedAsync(string userId, bool blocked)
    {
        var client = RequireAuthorizedClient();
        var ip = await ResolveInputPeerAsync(userId);
        if (blocked) await client.Contacts_Block(ip);
        else await client.Contacts_Unblock(ip);
    }

    // ---- Stickers & Saved GIFs (Fast Non-Blocking Batch) ----

    public async Task<List<StickerSetSummaryDto>> GetStickerSetsAsync()
    {
        if (_client is null || _authState != "authorized") return [];
        if (_stickerSetsSummaryCache is { Count: > 0 })
            return _stickerSetsSummaryCache;

        var res = await _client.Messages_GetAllStickers(0);
        if (res is not Messages_AllStickers all) return _stickerSetsSummaryCache ?? [];

        var list = new List<StickerSetSummaryDto>();
        foreach (var s in all.sets ?? [])
        {
            if (s.flags.HasFlag(StickerSet.Flags.masks) || s.flags.HasFlag(StickerSet.Flags.emojis))
                continue;
            string? thumbUrl = s.thumb_document_id != 0
                ? $"/api/sticker/{s.id}/{s.access_hash}/{s.thumb_document_id}?thumb=1"
                : null;
            list.Add(new StickerSetSummaryDto(
                s.id.ToString(),
                s.access_hash.ToString(),
                s.title,
                s.short_name,
                s.count,
                s.thumbs?.Any(t => t.Type == "a") == true,
                s.thumbs?.Any(t => t.Type == "v") == true,
                thumbUrl
            ));
        }
        _stickerSetsSummaryCache = list;
        return list;
    }

    public async Task<List<StickerItemDto>> GetStickerSetItemsAsync(string setId, string accessHash)
    {
        if (_client is null || _authState != "authorized") return [];
        if (_stickerSetCache.TryGetValue(setId, out var cached))
            return cached;

        var full = await _client.Messages_GetStickerSet(
            new InputStickerSetID { id = long.Parse(setId), access_hash = long.Parse(accessHash) },
            0
        );

        var items = new List<StickerItemDto>();
        foreach (var db in full.documents ?? [])
        {
            if (db is not Document doc) continue;
            _media.RegisterDocument(doc);
            var alt = doc.attributes.OfType<DocumentAttributeSticker>().FirstOrDefault()?.alt ?? "";
            var mime = doc.mime_type ?? "";
            var kind = mime.Contains("tgsticker", StringComparison.OrdinalIgnoreCase) ? "tgs"
                     : mime.Contains("webm", StringComparison.OrdinalIgnoreCase) ? "webm"
                     : "webp";
            var stripped = StrippedThumbDecoder.ToDataUrl(doc.thumbs?.OfType<PhotoStrippedSize>().FirstOrDefault()?.bytes);

            items.Add(new StickerItemDto(
                doc.id.ToString(),
                setId,
                doc.access_hash.ToString(),
                Convert.ToBase64String(doc.file_reference ?? []),
                alt,
                kind,
                $"/api/sticker/{setId}/{accessHash}/{doc.id}",
                $"/api/sticker/{setId}/{accessHash}/{doc.id}?thumb=1",
                stripped
            ));
        }
        _stickerSetCache[setId] = items;
        return items;
    }

    public async Task<List<GifItemDto>> GetSavedGifsAsync()
    {
        if (_client is null || _authState != "authorized") return [];
        if (_savedGifsCache is not null) return _savedGifsCache;

        var res = await _client.Messages_GetSavedGifs(0);
        if (res is not Messages_SavedGifs sg) return [];

        var list = new List<GifItemDto>();
        foreach (var db in sg.gifs ?? [])
        {
            if (db is not Document doc) continue;
            _media.RegisterDocument(doc);
            var stripped = StrippedThumbDecoder.ToDataUrl(doc.thumbs?.OfType<PhotoStrippedSize>().FirstOrDefault()?.bytes);
            list.Add(new GifItemDto(
                doc.id.ToString(),
                doc.access_hash.ToString(),
                Convert.ToBase64String(doc.file_reference ?? []),
                doc.mime_type ?? "video/mp4",
                $"/api/gif/{doc.id}",
                stripped
            ));
        }
        _savedGifsCache = list;
        return list;
    }

    // ---- Binary Resolution ----

    public async Task<CachedMedia?> ResolveAvatarAsync(string peerId)
    {
        if (_client is null || _authState != "authorized") return null;
        if (!long.TryParse(peerId, out var signedId)) return null;
        return await _media.ResolveAvatarAsync(_client, signedId, ResolvePeerInfoAsync);
    }

    public async Task<CachedMedia?> ResolveMessageMediaAsync(string chatId, int msgId, bool thumb, IProgress<(long Downloaded, long Total)>? progress = null)
    {
        if (_client is null || _authState != "authorized") return null;
        return await _media.ResolveMessageMediaAsync(_client, chatId, msgId, thumb, FetchSingleMessageAsync, progress);
    }

    public async Task<CachedMedia?> ResolveStickerFileAsync(string setId, string accessHash, string docId, bool thumb, bool lottieJson)
    {
        if (_client is null || _authState != "authorized") return null;
        var parsedDocId = long.Parse(docId);

        async Task<Document?> Refetch()
        {
            _stickerSetCache.TryRemove(setId, out _);
            var full = await _client.Messages_GetStickerSet(
                new InputStickerSetID { id = long.Parse(setId), access_hash = long.Parse(accessHash) },
                0
            );
            foreach (var d in (full.documents ?? []).OfType<Document>())
                _media.RegisterDocument(d);
            return (full.documents ?? []).OfType<Document>().FirstOrDefault(d => d.id == parsedDocId);
        }

        return await _media.ResolveDocumentAsync(_client, parsedDocId, thumb, lottieJson, Refetch);
    }

    public async Task<CachedMedia?> ResolveGifFileAsync(string docId, bool thumb = false)
    {
        if (_client is null || _authState != "authorized") return null;
        var parsedDocId = long.Parse(docId);

        async Task<Document?> Refetch()
        {
            _savedGifsCache = null;
            var res = await _client.Messages_GetSavedGifs(0);
            if (res is not Messages_SavedGifs sg) return null;
            foreach (var d in (sg.gifs ?? []).OfType<Document>())
                _media.RegisterDocument(d);
            return (sg.gifs ?? []).OfType<Document>().FirstOrDefault(d => d.id == parsedDocId);
        }

        return await _media.ResolveDocumentAsync(_client, parsedDocId, wantThumb: thumb, wantLottieJson: false, Refetch);
    }

    public async Task<CachedMedia?> ResolveRichMediaAsync(long mediaId, bool isPhoto, bool thumb, IProgress<(long Downloaded, long Total)>? progress = null)
    {
        if (_client is null || _authState != "authorized" || mediaId == 0) return null;
        if (isPhoto)
            return await _media.ResolvePhotoByIdAsync(_client, mediaId, thumb, progress);
        return await _media.ResolveDocumentAsync(_client, mediaId, wantThumb: thumb, wantLottieJson: false, progress: progress);
    }

    public async Task<CachedMedia?> ResolveCustomEmojiAsync(long documentId, bool preferLottieJson = false)
    {
        if (_client is null || _authState != "authorized" || documentId == 0) return null;

        async Task<Document?> Refetch()
        {
            var docs = await _client.Messages_GetCustomEmojiDocuments([documentId]);
            var doc = docs.OfType<Document>().FirstOrDefault(d => d.id == documentId)
                      ?? docs.OfType<Document>().FirstOrDefault();
            if (doc is not null)
                _media.RegisterDocument(doc);
            return doc;
        }

        return await _media.ResolveDocumentAsync(_client, documentId, wantThumb: !preferLottieJson, wantLottieJson: preferLottieJson, Refetch);
    }

    private async Task<Message?> FetchSingleMessageAsync(string chatId, int msgId)
    {
        if (_client is null) return null;
        var ip = await ResolveInputPeerAsync(chatId);
        var res = await _client.GetMessages(ip, new InputMessageID { id = msgId });
        CacheMessagesBase(res);
        return res.Messages.OfType<Message>().FirstOrDefault();
    }

    // ---- Calls ----

    public CallDto? GetActiveCall() => _calls.GetActiveCall();
    public object GetCallCapabilities() => CallService.Capabilities();

    public async Task<CallDto> StartCallAsync(string userId, bool video)
    {
        var client = RequireAuthorizedClient();
        var iu = await ResolveInputUserAsync(userId);
        var rawId = long.Parse(userId);
        var (name, _) = LookupPeerSummary(rawId);
        return await _calls.StartCallAsync(client, iu, userId, name, video);
    }

    public Task<CallDto> AcceptCallAsync(string callId, bool video) =>
        _calls.AcceptCallAsync(RequireAuthorizedClient(), long.Parse(callId), video);

    public Task<CallDto> DiscardCallAsync(string callId, string reason) =>
        _calls.DiscardCallAsync(_client, long.Parse(callId), reason);

    public Task<CallDto> ToggleVideoAsync(string callId, bool enabled) =>
        _calls.ToggleVideoAsync(long.Parse(callId), enabled);

    public Task SendSignalingAsync(string callId, object data) =>
        _calls.SendSignalingAsync(_client, long.Parse(callId), data);

    public object JoinGroupCall(string chatId, bool video) =>
        _calls.JoinGroupCall(chatId, video);

    public void LeaveGroupCall() => _calls.LeaveGroupCall();

    // ---- Realtime UpdateManager Handler ----

    private async Task OnUpdateAsync(Update update)
    {
        try
        {
            switch (update)
            {
                case UpdateNewMessage unm when unm.message is not MessageEmpty:
                {
                    var key = PeerToKey(unm.message.Peer);
                    if (_dialogReadState.TryGetValue(key, out var st))
                        _dialogReadState[key] = (st.ReadInboxMaxId, Math.Max(st.TopMessageId, unm.message.ID), st.UnreadCount + (unm.message is Message m && m.flags.HasFlag(Message.Flags.out_) ? 0 : 1));
                    var dto = SerializeMessage(key, unm.message, null);
                    if (dto is not null) await EmitAsync("message_new", dto);
                    break;
                }
                case UpdateNewChannelMessage uncm when uncm.message is not MessageEmpty:
                {
                    var key = PeerToKey(uncm.message.Peer);
                    if (_dialogReadState.TryGetValue(key, out var st))
                        _dialogReadState[key] = (st.ReadInboxMaxId, Math.Max(st.TopMessageId, uncm.message.ID), st.UnreadCount + (uncm.message is Message m && m.flags.HasFlag(Message.Flags.out_) ? 0 : 1));
                    var dto = SerializeMessage(key, uncm.message, null);
                    if (dto is not null) await EmitAsync("message_new", dto);
                    break;
                }
                case UpdateNotifySettings uns:
                {
                    if (uns.peer is NotifyPeer np)
                    {
                        var key = PeerToKey(np.peer);
                        if (uns.notify_settings is not null)
                            _notifySettingsCache[key] = uns.notify_settings;
                        var m = IsChatMuted(key);
                        _dialogsCache = _dialogsCache.Select(d => d.Id == key ? d with { Muted = m } : d).ToList();
                        await EmitAsync("dialog_muted", new { chat_id = key, muted = m });
                    }
                    else if (uns.peer is NotifyUsers)
                    {
                        _globalNotifyUsers = uns.notify_settings;
                    }
                    else if (uns.peer is NotifyChats)
                    {
                        _globalNotifyChats = uns.notify_settings;
                    }
                    else if (uns.peer is NotifyBroadcasts)
                    {
                        _globalNotifyBroadcasts = uns.notify_settings;
                    }
                    break;
                }
                case UpdateEditMessage uem when uem.message is not MessageEmpty:
                {
                    var key = PeerToKey(uem.message.Peer);
                    var dto = SerializeMessage(key, uem.message, null);
                    if (dto is not null) await EmitAsync("message_edited", dto);
                    break;
                }
                case UpdateEditChannelMessage uecm when uecm.message is not MessageEmpty:
                {
                    var key = PeerToKey(uecm.message.Peer);
                    var dto = SerializeMessage(key, uecm.message, null);
                    if (dto is not null) await EmitAsync("message_edited", dto);
                    break;
                }
                case UpdateDeleteChannelMessages udcm:
                    await EmitAsync("messages_deleted", new { chat_id = (-ChannelOffset - udcm.channel_id).ToString(), ids = udcm.messages });
                    break;
                case UpdateDeleteMessages udm:
                    await EmitAsync("messages_deleted", new { chat_id = (string?)null, ids = udm.messages });
                    break;
                case UpdateReadHistoryInbox urhi:
                {
                    var key = PeerToKey(urhi.peer);
                    if (_dialogReadState.TryGetValue(key, out var st))
                        _dialogReadState[key] = (Math.Max(st.ReadInboxMaxId, urhi.max_id), st.TopMessageId, Math.Max(0, urhi.still_unread_count));
                    await EmitAsync("chat_read", new { chat_id = key, max_id = urhi.max_id, still_unread = urhi.still_unread_count });
                    break;
                }
                case UpdateReadChannelInbox urci:
                {
                    var key = (-ChannelOffset - urci.channel_id).ToString();
                    if (_dialogReadState.TryGetValue(key, out var st))
                        _dialogReadState[key] = (Math.Max(st.ReadInboxMaxId, urci.max_id), st.TopMessageId, Math.Max(0, urci.still_unread_count));
                    await EmitAsync("chat_read", new { chat_id = key, max_id = urci.max_id, still_unread = urci.still_unread_count });
                    break;
                }
                case UpdateUserTyping ut:
                {
                    var (name, _) = LookupPeerSummary(ut.user_id);
                    await EmitAsync("typing", new { chat_id = ut.user_id.ToString(), user_id = ut.user_id.ToString(), user_name = name, action = ActionName(ut.action) });
                    break;
                }
                case UpdateChatUserTyping ucut:
                {
                    var uid = ucut.from_id is PeerUser pu ? pu.user_id : 0;
                    var (name, _) = LookupPeerSummary(uid);
                    await EmitAsync("typing", new { chat_id = (-ucut.chat_id).ToString(), user_id = uid.ToString(), user_name = name, action = ActionName(ucut.action) });
                    break;
                }
                case UpdateChannelUserTyping uchut:
                {
                    var uid = uchut.from_id is PeerUser pu ? pu.user_id : 0;
                    var (name, _) = LookupPeerSummary(uid);
                    await EmitAsync("typing", new { chat_id = (-ChannelOffset - uchut.channel_id).ToString(), user_id = uid.ToString(), user_name = name, action = ActionName(uchut.action) });
                    break;
                }
                case UpdateUserStatus uus:
                {
                    var u = _users.GetValueOrDefault(uus.user_id);
                    if (u is not null) u.status = uus.status;
                    var (st, ls) = MapStatusObj(uus.status);
                    await EmitAsync("user_status", new { user_id = uus.user_id.ToString(), status = st, last_seen = ls });
                    break;
                }
                case UpdateMessageReactions umr:
                {
                    var reactions = SerializeReactions(umr.reactions);
                    await EmitAsync("reactions_updated", new { chat_id = PeerToKey(umr.peer), msg_id = umr.msg_id, reactions });
                    break;
                }
                case UpdateMessageExtendedMedia umea:
                {
                    var key = PeerToKey(umea.peer);
                    var fetched = await FetchSingleMessageAsync(key, umea.msg_id);
                    if (fetched is not null && SerializeMessage(key, fetched, null) is { } dto)
                        await EmitAsync("message_edited", dto);
                    break;
                }
                case UpdatePhoneCall:
                case UpdatePhoneCallSignalingData:
                    await _calls.HandleUpdateAsync(update, LookupPeerSummary);
                    break;
            }
        }
        catch
        {
        }
    }

    // ---- Serialization Helpers ----

    private Client RequireAuthorizedClient()
    {
        if (_client is null || _authState != "authorized")
            throw new InvalidOperationException("Сначала выполните вход в аккаунт Telegram");
        return _client;
    }

    private UserDto? SerializeUserAsMe(User? user, string bio = "")
    {
        if (user is null) return null;
        var (esDocId, esTitle) = ExtractEmojiStatus(user.emoji_status);
        var presence = (_client is not null && !_client.Disconnected)
            ? (_isOnline ? "online" : "invisible")
            : "offline";
        return new UserDto(
            user.id.ToString(),
            user.first_name ?? "",
            user.last_name ?? "",
            DisplayName(user),
            user.username ?? "",
            user.phone ?? "",
            bio,
            presence,
            user.id.ToString(),
            esDocId,
            esTitle
        );
    }

    private static (string? DocId, string? Title) ExtractEmojiStatus(EmojiStatusBase? es) => es switch
    {
        EmojiStatus s when s.document_id != 0 => (s.document_id.ToString(), null),
        EmojiStatusCollectible c when c.document_id != 0 => (c.document_id.ToString(), c.title),
        _ => (null, null)
    };

    private static string DisplayName(User? u)
    {
        if (u is null) return "Telegram";
        var full = $"{u.first_name} {u.last_name}".Trim();
        if (!string.IsNullOrEmpty(full)) return full;
        if (!string.IsNullOrEmpty(u.username)) return $"@{u.username}";
        return $"User {u.id}";
    }

    private static string ClassifyPeer(User? user, ChatBase? chat)
    {
        if (user is not null)
        {
            if (user.flags.HasFlag(User.Flags.self)) return "saved";
            return user.IsBot ? "bot" : "user";
        }
        if (chat is Channel ch)
        {
            if (ch.flags.HasFlag(Channel.Flags.megagroup))
                return ch.flags.HasFlag(Channel.Flags.forum) ? "forum" : "supergroup";
            return "channel";
        }
        return chat is not null ? "group" : "user";
    }

    private static bool CanSendTo(User? user, ChatBase? chat)
    {
        if (chat is Channel ch)
        {
            if (!ch.IsActive) return false;
            if (ch.flags.HasFlag(Channel.Flags.broadcast) && !ch.flags.HasFlag(Channel.Flags.megagroup))
                return ch.flags.HasFlag(Channel.Flags.creator) || ch.admin_rights?.flags.HasFlag(ChatAdminRights.Flags.post_messages) == true;
            if (ch.banned_rights?.flags.HasFlag(ChatBannedRights.Flags.send_messages) == true && !ch.flags.HasFlag(Channel.Flags.creator) && ch.admin_rights is null)
                return false;
            return true;
        }
        if (chat is Chat c)
        {
            if (!c.IsActive) return false;
            if (c.default_banned_rights?.flags.HasFlag(ChatBannedRights.Flags.send_messages) == true) return false;
            return true;
        }
        return true;
    }

    private static (string Status, string? LastSeen) MapUserStatus(User u)
    {
        if (u.IsBot) return ("bot", null);
        if (u.id == 777000) return ("service", null);
        return MapStatusObj(u.status);
    }

    private static (string Status, string? LastSeen) MapStatusObj(UserStatus? st) => st switch
    {
        UserStatusOnline o => (o.expires > DateTime.UtcNow ? "online" : "offline", o.expires.ToString("O")),
        UserStatusOffline off => ("offline", off.was_online.ToString("O")),
        UserStatusRecently => ("recently", null),
        UserStatusLastWeek => ("last_week", null),
        UserStatusLastMonth => ("last_month", null),
        _ => ("offline", null)
    };

    private static string ActionName(SendMessageAction? act) => act switch
    {
        SendMessageRecordAudioAction or SendMessageRecordRoundAction => "recording",
        SendMessageUploadDocumentAction or SendMessageUploadPhotoAction or SendMessageUploadVideoAction => "uploading",
        _ => "typing"
    };

    private static bool DialogMatchesFilter(DialogDto dto, DialogFilterBase rawFilter)
    {
        var pid = dto.Id;
        var inc = rawFilter is DialogFilter df ? df.include_peers : ((DialogFilterChatlist)rawFilter).include_peers;
        var exc = rawFilter is DialogFilter df2 ? df2.exclude_peers : [];
        if (exc.Any(p => PeerToInputKey(p) == pid)) return false;
        if (inc.Any(p => PeerToInputKey(p) == pid)) return true;
        if (rawFilter is not DialogFilter f) return false;

        if (f.flags.HasFlag(DialogFilter.Flags.exclude_archived) && dto.Archived) return false;
        if (f.flags.HasFlag(DialogFilter.Flags.exclude_muted) && dto.Muted && dto.UnreadMentionsCount == 0) return false;
        if (f.flags.HasFlag(DialogFilter.Flags.exclude_read) && dto.UnreadCount == 0 && dto.UnreadMentionsCount == 0) return false;

        if (dto.Kind is "user" or "saved")
        {
            if (dto.IsContact && f.flags.HasFlag(DialogFilter.Flags.contacts)) return true;
            if (!dto.IsContact && f.flags.HasFlag(DialogFilter.Flags.non_contacts)) return true;
        }
        else if (dto.Kind == "bot" && f.flags.HasFlag(DialogFilter.Flags.bots)) return true;
        else if (dto.Kind is "group" or "supergroup" or "forum" && f.flags.HasFlag(DialogFilter.Flags.groups)) return true;
        else if (dto.Kind == "channel" && f.flags.HasFlag(DialogFilter.Flags.broadcasts)) return true;
        return false;
    }

    private static string PeerToInputKey(InputPeer ip) => ip switch
    {
        InputPeerUser ipu => ipu.user_id.ToString(),
        InputPeerChat ipc => (-ipc.chat_id).ToString(),
        InputPeerChannel ipch => (-ChannelOffset - ipch.channel_id).ToString(),
        InputPeerSelf => "0",
        _ => "0"
    };

    private LastMessageDto? SerializeLastMessage(MessageBase mb)
    {
        if (mb is Message m)
        {
            string? tag = m.media switch
            {
                MessageMediaPhoto => "Фото",
                MessageMediaDocument md when md.document is Document doc => ClassifyDocumentKind(doc) switch
                {
                    "sticker_tgs" or "sticker_webm" or "sticker_webp" => "Стикер",
                    "gif" => "GIF",
                    "voice" => "Голосовое",
                    "video_note" => "Кружок",
                    "video" => "Видео",
                    "audio" => "Аудио",
                    _ => "Файл"
                },
                MessageMediaPoll => "Опрос",
                MessageMediaGeo or MessageMediaGeoLive => "Геопозиция",
                _ => null
            };
            var preview = (m.message ?? "").Trim();
            if (tag is not null) preview = string.IsNullOrEmpty(preview) ? $"[{tag}]" : $"[{tag}] {preview}";
            if (preview.Length > 140) preview = preview[..140];

            string sender = "";
            if (!m.flags.HasFlag(Message.Flags.out_) && m.from_id is PeerUser pu && _users.TryGetValue(pu.user_id, out var su))
                sender = DisplayName(su);

            return new LastMessageDto(m.id, preview, sender, m.date.ToString("O"), m.flags.HasFlag(Message.Flags.out_));
        }
        if (mb is MessageService ms)
        {
            var sa = SerializeServiceAction(ms.action);
            return new LastMessageDto(ms.id, sa is not null ? $"[{sa.Text}]" : "[Событие]", "", ms.date.ToString("O"), ms.flags.HasFlag(MessageService.Flags.out_));
        }
        return null;
    }

    private MessageDto? SerializeMessage(string chatKey, MessageBase mb, Dictionary<int, Message>? msgLookup)
    {
        if (mb is MessageService ms)
        {
            var isOut = ms.flags.HasFlag(MessageService.Flags.out_);
            var (sid, sname, savatar) = ResolveSenderInfo(chatKey, ms.from_id, null, isOut);
            return new MessageDto(
                ms.id, chatKey, ms.date.ToString("O"), null, isOut,
                sid, sname, savatar, "", [], null, null, false, null, null, null, [], null, SerializeServiceAction(ms.action)
            );
        }
        if (mb is not Message m) return null;

        var mOut = m.flags.HasFlag(Message.Flags.out_);
        var (senderId, senderName, senderAvatar) = ResolveSenderInfo(chatKey, m.from_id, m.post_author, mOut);

        ReplyInfoDto? replyInfo = null;
        if (m.reply_to is MessageReplyHeader r && r.reply_to_msg_id > 0)
        {
            if (msgLookup is not null && msgLookup.TryGetValue(r.reply_to_msg_id, out var rm))
            {
                var (_, rsName, _) = ResolveSenderInfo(chatKey, rm.from_id, rm.post_author, rm.flags.HasFlag(Message.Flags.out_));
                var snippet = string.IsNullOrEmpty(rm.message) ? "[Медиа]" : rm.message;
                if (snippet.Length > 110) snippet = snippet[..110];
                replyInfo = new ReplyInfoDto(r.reply_to_msg_id, rsName, snippet);
            }
            else
            {
                replyInfo = new ReplyInfoDto(r.reply_to_msg_id, "", $"Сообщение #{r.reply_to_msg_id}");
            }
        }

        string? fwdFrom = null;
        if (m.fwd_from is MessageFwdHeader fwd)
        {
            if (!string.IsNullOrEmpty(fwd.from_name)) fwdFrom = fwd.from_name;
            else if (fwd.from_id is PeerUser fpu && _users.TryGetValue(fpu.user_id, out var fu)) fwdFrom = DisplayName(fu);
            else if (fwd.from_id is PeerChannel fpch && _chats.TryGetValue(fpch.channel_id, out var fc)) fwdFrom = fc.Title;
            else fwdFrom = "Пересланное сообщение";
        }

        MediaPipeline.ExtractPhotoOrDoc(m, out var photo, out var doc);
        _media.RegisterMessageMedia(chatKey, m.id, photo, doc);

        var replyMarkup = SerializeReplyMarkup(m.reply_markup);
        var richBlocks = SerializeRichMessage(m.rich_message, out var richFallbackText);
        var text = !string.IsNullOrEmpty(m.message) ? m.message : richFallbackText;

        return new MessageDto(
            m.id,
            chatKey,
            m.date.ToString("O"),
            m.flags.HasFlag(Message.Flags.has_edit_date) ? m.edit_date.ToString("O") : null,
            mOut,
            senderId,
            senderName,
            senderAvatar,
            text,
            SerializeEntities(m.entities),
            replyInfo,
            fwdFrom,
            m.flags.HasFlag(Message.Flags.pinned),
            m.flags.HasFlag(Message.Flags.has_views) ? m.views : null,
            m.forwards > 0 ? m.forwards : null,
            m.grouped_id != 0 ? m.grouped_id.ToString() : null,
            SerializeReactions(m.reactions),
            SerializeMedia(chatKey, m),
            null,
            replyMarkup,
            richBlocks
        );
    }

    private (string? Id, string Name, string? Avatar) ResolveSenderInfo(string chatKey, Peer? fromPeer, string? postAuthor, bool isOut)
    {
        if (fromPeer is PeerUser pu)
        {
            var u = _users.GetValueOrDefault(pu.user_id);
            return (pu.user_id.ToString(), u is not null ? DisplayName(u) : (isOut ? "Вы" : $"User {pu.user_id}"), pu.user_id.ToString());
        }
        if (fromPeer is PeerChannel pch)
        {
            var key = (-ChannelOffset - pch.channel_id).ToString();
            var c = _chats.GetValueOrDefault(pch.channel_id);
            var title = c?.Title ?? "Канал";
            if (!string.IsNullOrEmpty(postAuthor)) title = $"{title} ({postAuthor})";
            return (key, title, key);
        }
        var (_, _, rawChatId) = ParseKey(chatKey);
        if (_chats.TryGetValue(rawChatId, out var ch))
        {
            var title = string.IsNullOrEmpty(postAuthor) ? ch.Title : $"{ch.Title} — {postAuthor}";
            return (chatKey, title, chatKey);
        }
        if (!isOut && _users.TryGetValue(rawChatId, out var dmUser))
        {
            return (chatKey, DisplayName(dmUser), chatKey);
        }
        return (null, isOut ? "Вы" : "Telegram", null);
    }

    private static List<EntityDto> SerializeEntities(MessageEntity[]? entities)
    {
        var outList = new List<EntityDto>();
        foreach (var e in entities ?? [])
        {
            switch (e)
            {
                case MessageEntityBold: outList.Add(new("bold", e.offset, e.length)); break;
                case MessageEntityItalic: outList.Add(new("italic", e.offset, e.length)); break;
                case MessageEntityUnderline: outList.Add(new("underline", e.offset, e.length)); break;
                case MessageEntityStrike: outList.Add(new("strike", e.offset, e.length)); break;
                case MessageEntityCode: outList.Add(new("code", e.offset, e.length)); break;
                case MessageEntityPre pre: outList.Add(new("pre", e.offset, e.length, Language: pre.language)); break;
                case MessageEntitySpoiler: outList.Add(new("spoiler", e.offset, e.length)); break;
                case MessageEntityBlockquote: outList.Add(new("blockquote", e.offset, e.length)); break;
                case MessageEntityUrl: outList.Add(new("url", e.offset, e.length)); break;
                case MessageEntityTextUrl tu: outList.Add(new("text_url", e.offset, e.length, Url: tu.url)); break;
                case MessageEntityMention: outList.Add(new("mention", e.offset, e.length)); break;
                case MessageEntityMentionName mn: outList.Add(new("mention_name", e.offset, e.length, UserId: mn.user_id.ToString())); break;
                case MessageEntityCustomEmoji ce: outList.Add(new("custom_emoji", e.offset, e.length, Url: ce.document_id.ToString())); break;
                case MessageEntityHashtag: outList.Add(new("hashtag", e.offset, e.length)); break;
                case MessageEntityBotCommand: outList.Add(new("bot_command", e.offset, e.length)); break;
            }
        }
        return outList;
    }

    private static string ClassifyDocumentKind(Document doc)
    {
        bool isSticker = false, isGif = false, isVoice = false, isVideoNote = false, isVideo = false;
        string fname = "";
        foreach (var attr in doc.attributes ?? [])
        {
            switch (attr)
            {
                case DocumentAttributeFilename fn: fname = fn.file_name ?? ""; break;
                case DocumentAttributeSticker: isSticker = true; break;
                case DocumentAttributeAnimated: isGif = true; break;
                case DocumentAttributeVideo dv:
                    isVideo = true;
                    isVideoNote = dv.flags.HasFlag(DocumentAttributeVideo.Flags.round_message);
                    break;
                case DocumentAttributeAudio da:
                    isVoice = da.flags.HasFlag(DocumentAttributeAudio.Flags.voice);
                    break;
            }
        }
        var mime = (doc.mime_type ?? "").ToLowerInvariant();
        if (isSticker)
            return mime.Contains("tgsticker") || fname.EndsWith(".tgs", StringComparison.OrdinalIgnoreCase) ? "sticker_tgs"
                 : mime.Contains("webm") ? "sticker_webm"
                 : "sticker_webp";
        if (isGif) return "gif";
        if (isVideoNote) return "video_note";
        if (isVoice) return "voice";
        if (isVideo) return "video";
        if (mime.StartsWith("audio/")) return "audio";
        return "document";
    }

    private MediaDto? SerializeMedia(string chatKey, Message m)
    {
        switch (m.media)
        {
            case MessageMediaPhoto mp when mp.photo is Photo photo:
            {
                int w = 0, h = 0;
                foreach (var sz in photo.sizes ?? [])
                {
                    if (sz is PhotoSize ps) { w = Math.Max(w, ps.w); h = Math.Max(h, ps.h); }
                    else if (sz is PhotoSizeProgressive psp) { w = Math.Max(w, psp.w); h = Math.Max(h, psp.h); }
                }
                var stripped = StrippedThumbDecoder.ToDataUrl(photo.sizes?.OfType<PhotoStrippedSize>().FirstOrDefault()?.bytes);
                return new MediaDto(
                    Kind: "photo",
                    Mime: "image/jpeg",
                    Width: w,
                    Height: h,
                    Url: $"/api/media/{chatKey}/{m.id}",
                    ThumbUrl: $"/api/media/{chatKey}/{m.id}?thumb=1",
                    StrippedThumb: stripped
                );
            }
            case MessageMediaDocument md when md.document is Document doc:
            {
                var kind = ClassifyDocumentKind(doc);
                var fname = doc.attributes.OfType<DocumentAttributeFilename>().FirstOrDefault()?.file_name ?? "";
                var alt = doc.attributes.OfType<DocumentAttributeSticker>().FirstOrDefault()?.alt ?? "";
                int duration = 0, w = 0, h = 0;
                foreach (var a in doc.attributes ?? [])
                {
                    if (a is DocumentAttributeVideo dv) { duration = (int)dv.duration; w = dv.w; h = dv.h; }
                    else if (a is DocumentAttributeAudio da) { duration = (int)da.duration; }
                    else if (a is DocumentAttributeImageSize dis) { w = dis.w; h = dis.h; }
                }
                if (string.IsNullOrEmpty(fname))
                    fname = $"{kind}_{m.id}{MediaPipeline.ExtFromMime(doc.mime_type, ".bin")}";
                var stripped = StrippedThumbDecoder.ToDataUrl(doc.thumbs?.OfType<PhotoStrippedSize>().FirstOrDefault()?.bytes);

                return new MediaDto(
                    Kind: kind,
                    Mime: doc.mime_type ?? "",
                    Filename: fname,
                    Size: doc.size,
                    Duration: duration,
                    Width: w,
                    Height: h,
                    Alt: alt,
                    Url: $"/api/media/{chatKey}/{m.id}",
                    ThumbUrl: $"/api/media/{chatKey}/{m.id}?thumb=1",
                    StrippedThumb: stripped,
                    DocId: doc.id.ToString()
                );
            }
            case MessageMediaPoll mp when mp.poll is Poll poll:
            {
                var counts = new Dictionary<string, (int Voters, bool Chosen)>();
                if (mp.results?.results is { } vrs)
                {
                    foreach (var vr in vrs)
                    {
                        var vkey = Convert.ToBase64String(Encoding.UTF8.GetBytes(vr.option ?? ""));
                        counts[vkey] = (vr.voters, vr.flags.HasFlag(PollAnswerVoters.Flags.chosen));
                    }
                }
                var options = (poll.answers ?? []).OfType<PollAnswer>().Select(ans =>
                {
                    var key = Convert.ToBase64String(Encoding.UTF8.GetBytes(ans.option ?? ""));
                    var (v, c) = counts.GetValueOrDefault(key);
                    return new PollOptionDto(ans.text?.text ?? "", key, v, c);
                }).ToList();
                return new MediaDto(
                    Kind: "poll",
                    Question: poll.question?.text ?? "",
                    Closed: poll.flags.HasFlag(Poll.Flags.closed),
                    MultipleChoice: poll.flags.HasFlag(Poll.Flags.multiple_choice),
                    Quiz: poll.flags.HasFlag(Poll.Flags.quiz),
                    TotalVoters: mp.results?.total_voters ?? 0,
                    Options: options
                );
            }
            case MessageMediaGeo mg when mg.geo is GeoPoint gp:
                return new MediaDto(Kind: "geo", Lat: gp.lat, Lon: gp.lon);
            case MessageMediaGeoLive mgl when mgl.geo is GeoPoint gpl:
                return new MediaDto(Kind: "geo", Lat: gpl.lat, Lon: gpl.lon);
            case MessageMediaContact mc:
                return new MediaDto(Kind: "contact", Name: $"{mc.first_name} {mc.last_name}".Trim(), Phone: mc.phone_number);
            case MessageMediaWebPage mw when mw.webpage is WebPage wp:
            {
                bool hasMedia = wp.photo is Photo || wp.document is Document;
                string? stripped = null;
                int w = 0, h = 0, dur = wp.duration;
                if (wp.photo is Photo wpPhoto)
                {
                    foreach (var sz in wpPhoto.sizes ?? [])
                    {
                        if (sz is PhotoSize ps) { w = Math.Max(w, ps.w); h = Math.Max(h, ps.h); }
                        else if (sz is PhotoSizeProgressive psp) { w = Math.Max(w, psp.w); h = Math.Max(h, psp.h); }
                    }
                    stripped = StrippedThumbDecoder.ToDataUrl(wpPhoto.sizes?.OfType<PhotoStrippedSize>().FirstOrDefault()?.bytes);
                }
                else if (wp.document is Document wpDoc)
                {
                    stripped = StrippedThumbDecoder.ToDataUrl(wpDoc.thumbs?.OfType<PhotoStrippedSize>().FirstOrDefault()?.bytes);
                }
                return new MediaDto(
                    Kind: "webpage",
                    Width: w,
                    Height: h,
                    Duration: dur,
                    Url: wp.url,
                    StrippedThumb: stripped,
                    SiteName: wp.site_name ?? "",
                    Title: wp.title ?? "",
                    Description: (wp.description ?? "") is var d && d.Length > 240 ? d[..240] : d,
                    HasPreviewMedia: hasMedia
                );
            }
            case MessageMediaPaidMedia mpm:
            {
                bool unlocked = (mpm.extended_media ?? []).Any(x => x is MessageExtendedMedia);
                return new MediaDto(
                    Kind: unlocked ? "photo" : "paid_media",
                    Title: $"Платный контент ({mpm.stars_amount} ★)",
                    StarsAmount: mpm.stars_amount,
                    HasPreviewMedia: unlocked
                );
            }
            case MessageMediaToDo mtd when mtd.todo is { } todo:
            {
                var completedIds = (mtd.completions ?? []).Select(c => c.id).ToHashSet();
                var items = (todo.list ?? []).Select(it => new TodoItemDto(it.id, it.title?.text ?? "", completedIds.Contains(it.id))).ToList();
                return new MediaDto(Kind: "todo", Title: todo.title?.text ?? "Список задач", TodoItems: items);
            }
            case MessageMediaStory mms:
            {
                var stCaption = (mms.story as StoryItem)?.caption ?? "";
                return new MediaDto(Kind: "story", Title: "История Telegram", Description: stCaption, HasPreviewMedia: (mms.story as StoryItem)?.media is not null);
            }
            case MessageMediaDice mdice:
                return new MediaDto(Kind: "dice", Alt: mdice.emoticon, Title: $"{mdice.emoticon} Результат: {mdice.value}");
            case MessageMediaVenue mven:
                return new MediaDto(Kind: "geo", Lat: (mven.geo as GeoPoint)?.lat, Lon: (mven.geo as GeoPoint)?.lon, Title: mven.title, Description: mven.address);
            case MessageMediaGiveaway mgiv:
                return new MediaDto(Kind: "giveaway", Title: $"Розыгрыш {mgiv.quantity} призов", Description: mgiv.prize_description ?? "");
            case MessageMediaGiveawayResults mgres:
                return new MediaDto(Kind: "giveaway", Title: $"Итоги розыгрыша: победителей {mgres.winners_count}");
            case MessageMediaInvoice minv:
                return new MediaDto(Kind: "invoice", Title: minv.title, Description: minv.description);
            case MessageMediaGame mgame when mgame.game is { } g:
                return new MediaDto(Kind: "game", Title: g.title, Description: g.description);
            case MessageMediaUnsupported:
                return new MediaDto(Kind: "unsupported", Title: "Сообщение нового формата Telegram");
            default:
                return null;
        }
    }

    private static ReplyMarkupDto? SerializeReplyMarkup(ReplyMarkup? rm)
    {
        if (rm is ReplyInlineMarkup rim && rim.rows is { Length: > 0 })
        {
            var rows = new List<List<KeyboardButtonDto>>();
            foreach (var r in rim.rows)
            {
                var rowBtns = new List<KeyboardButtonDto>();
                foreach (var b in r.buttons ?? [])
                {
                    if (b is null) continue;
                    string styleKind = "default";
                    string? iconDoc = null;
                    if (b.style is { } st)
                    {
                        if (st.flags.HasFlag(KeyboardButtonStyle.Flags.bg_success)) styleKind = "success";
                        else if (st.flags.HasFlag(KeyboardButtonStyle.Flags.bg_danger)) styleKind = "danger";
                        else if (st.flags.HasFlag(KeyboardButtonStyle.Flags.bg_primary)) styleKind = "primary";
                        if (st.flags.HasFlag(KeyboardButtonStyle.Flags.has_icon) && st.icon != 0)
                            iconDoc = st.icon.ToString();
                    }

                    rowBtns.Add(b.type switch
                    {
                        InlineButtonTypeCallback cb => new(b.text, "callback", DataB64: Convert.ToBase64String(cb.data ?? []), StyleKind: styleKind, IconEmojiDocId: iconDoc),
                        InlineButtonTypeUrl u => new(b.text, "url", Url: u.url, StyleKind: styleKind, IconEmojiDocId: iconDoc),
                        InlineButtonTypeCopy cp => new(b.text, "copy", CopyText: cp.copy_text, StyleKind: styleKind, IconEmojiDocId: iconDoc),
                        InlineButtonTypeWebView wv => new(b.text, "webview", Url: wv.url, StyleKind: styleKind, IconEmojiDocId: iconDoc),
                        InlineButtonTypeSwitchInline sw => new(b.text, "switch_inline", CopyText: sw.query, StyleKind: styleKind, IconEmojiDocId: iconDoc),
                        InlineButtonTypeUrlAuth ua => new(b.text, "url", Url: ua.url, StyleKind: styleKind, IconEmojiDocId: iconDoc),
                        InlineButtonTypeDisabled => new(b.text, "disabled", StyleKind: styleKind, IconEmojiDocId: iconDoc),
                        _ => new(b.text, "disabled", StyleKind: styleKind, IconEmojiDocId: iconDoc)
                    });
                }
                if (rowBtns.Count > 0) rows.Add(rowBtns);
            }
            return rows.Count > 0 ? new ReplyMarkupDto(true, rows) : null;
        }

        if (rm is ReplyKeyboardMarkup rkm && rkm.rows is { Length: > 0 })
        {
            var rows = new List<List<KeyboardButtonDto>>();
            foreach (var r in rkm.rows)
            {
                var rowBtns = (r.buttons ?? [])
                    .Where(b => b is not null)
                    .Select(b => new KeyboardButtonDto(b.text, "reply"))
                    .ToList();
                if (rowBtns.Count > 0) rows.Add(rowBtns);
            }
            return rows.Count > 0 ? new ReplyMarkupDto(false, rows) : null;
        }
        return null;
    }

    private List<RichBlockDto>? SerializeRichMessage(RichMessage? rich, out string fallbackText)
    {
        fallbackText = "";
        if (rich is null) return null;

        foreach (var p in (rich.photos ?? []).OfType<Photo>()) _media.RegisterPhoto(p);
        foreach (var d in (rich.documents ?? []).OfType<Document>()) _media.RegisterDocument(d);

        var outBlocks = new List<RichBlockDto>();
        var textLines = new List<string>();

        static string RichTextToPlain(RichText? rt) => rt switch
        {
            null => "",
            TextPlain tp => tp.text ?? "",
            TextBold tb => RichTextToPlain(tb.text),
            TextItalic ti => RichTextToPlain(ti.text),
            TextUnderline tu => RichTextToPlain(tu.text),
            TextStrike ts => RichTextToPlain(ts.text),
            TextFixed tf => RichTextToPlain(tf.text),
            TextUrl tu => RichTextToPlain(tu.text),
            TextEmail te => RichTextToPlain(te.text),
            TextConcat tc => string.Concat((tc.texts ?? []).Select(RichTextToPlain)),
            TextSpoiler tsp => RichTextToPlain(tsp.text),
            TextCustomEmoji tce => !string.IsNullOrEmpty(tce.alt) ? tce.alt : "",
            TextAutoUrl tau => RichTextToPlain(tau.text),
            TextMention tm => RichTextToPlain(tm.text),
            TextHashtag th => RichTextToPlain(th.text),
            TextBotCommand tbc => RichTextToPlain(tbc.text),
            TextDiff td => RichTextToPlain(td.text),
            TextMath tma => tma.source ?? "",
            _ => ""
        };

        void WalkBlocks(PageBlock[]? blocks)
        {
            foreach (var blk in blocks ?? [])
            {
                switch (blk)
                {
                    case PageBlockTitle pt:
                        var tTitle = RichTextToPlain(pt.text);
                        if (!string.IsNullOrWhiteSpace(tTitle)) { outBlocks.Add(new("title", tTitle)); textLines.Add(tTitle); }
                        break;
                    case PageBlockSubtitle pst:
                        var tSub = RichTextToPlain(pst.text);
                        if (!string.IsNullOrWhiteSpace(tSub)) { outBlocks.Add(new("subtitle", tSub)); textLines.Add(tSub); }
                        break;
                    case PageBlockHeader or PageBlockSubheader or PageBlockHeading1 or PageBlockHeading2 or PageBlockHeading3:
                        var hTxt = blk switch
                        {
                            PageBlockHeader h => RichTextToPlain(h.text),
                            PageBlockSubheader sh => RichTextToPlain(sh.text),
                            PageBlockHeading1 h1 => RichTextToPlain(h1.text),
                            PageBlockHeading2 h2 => RichTextToPlain(h2.text),
                            PageBlockHeading3 h3 => RichTextToPlain(h3.text),
                            _ => ""
                        };
                        if (!string.IsNullOrWhiteSpace(hTxt)) { outBlocks.Add(new("header", hTxt)); textLines.Add(hTxt); }
                        break;
                    case PageBlockParagraph pp:
                        var pTxt = RichTextToPlain(pp.text);
                        if (!string.IsNullOrWhiteSpace(pTxt)) { outBlocks.Add(new("paragraph", pTxt)); textLines.Add(pTxt); }
                        break;
                    case PageBlockBlockquote pbq:
                        var qTxt = RichTextToPlain(pbq.text);
                        if (!string.IsNullOrWhiteSpace(qTxt)) { outBlocks.Add(new("quote", qTxt)); textLines.Add(qTxt); }
                        break;
                    case PageBlockPreformatted ppre:
                        var cTxt = RichTextToPlain(ppre.text);
                        if (!string.IsNullOrWhiteSpace(cTxt)) { outBlocks.Add(new("code", cTxt)); textLines.Add(cTxt); }
                        break;
                    case PageBlockPhoto pph:
                        outBlocks.Add(new("photo", RichTextToPlain(pph.caption?.text), pph.url, pph.photo_id.ToString(), IsPhoto: true));
                        break;
                    case PageBlockVideo pv:
                        outBlocks.Add(new("video", RichTextToPlain(pv.caption?.text), null, pv.video_id.ToString(), IsPhoto: false));
                        break;
                    case PageBlockDocument pd:
                        outBlocks.Add(new("document", RichTextToPlain(pd.caption?.text), null, pd.document_id.ToString(), IsPhoto: false));
                        break;
                    case PageBlockList pli:
                        var litems = (pli.items ?? []).OfType<PageListItemText>().Select(i => "• " + RichTextToPlain(i.text)).ToList();
                        if (litems.Count > 0) { var joined = string.Join("\n", litems); outBlocks.Add(new("list", joined)); textLines.Add(joined); }
                        break;
                    case PageBlockOrderedList pol:
                        var oitems = (pol.items ?? []).OfType<PageListOrderedItemText>().Select(i => $"{i.num}. " + RichTextToPlain(i.text)).ToList();
                        if (oitems.Count > 0) { var joined = string.Join("\n", oitems); outBlocks.Add(new("list", joined)); textLines.Add(joined); }
                        break;
                    case PageBlockDivider:
                        outBlocks.Add(new("divider", ""));
                        break;
                    case PageBlockCollage pcol:
                        WalkBlocks(pcol.items);
                        break;
                    case PageBlockSlideshow pss:
                        WalkBlocks(pss.items);
                        break;
                    case PageBlockDetails pdt:
                        WalkBlocks(pdt.blocks);
                        break;
                    case PageBlockBlockquoteBlocks pbqb:
                        WalkBlocks(pbqb.blocks);
                        break;
                    case PageBlockButtonRow pbr:
                        var btns = (pbr.buttons ?? []).Where(b => b is not null).Select(b =>
                            b.type switch
                            {
                                InlineButtonTypeCallback cb => new KeyboardButtonDto(RichTextToPlain(b.text), "callback", DataB64: Convert.ToBase64String(cb.data ?? [])),
                                InlineButtonTypeUrl u => new KeyboardButtonDto(RichTextToPlain(b.text), "url", Url: u.url),
                                InlineButtonTypeCopy cp => new KeyboardButtonDto(RichTextToPlain(b.text), "copy", CopyText: cp.copy_text),
                                _ => new KeyboardButtonDto(RichTextToPlain(b.text), "disabled")
                            }).ToList();
                        if (btns.Count > 0) outBlocks.Add(new("button_row", "", Buttons: btns));
                        break;
                }
            }
        }

        WalkBlocks(rich.blocks);
        fallbackText = string.Join("\n", textLines);
        return outBlocks.Count > 0 ? outBlocks : null;
    }

    private static List<ReactionDto> SerializeReactions(MessageReactions? reactions)
    {
        var list = new List<ReactionDto>();
        foreach (var rc in reactions?.results ?? [])
        {
            var emoji = rc.reaction is ReactionEmoji re ? re.emoticon : "⭐";
            list.Add(new ReactionDto(emoji, rc.count, rc.flags.HasFlag(ReactionCount.Flags.has_chosen_order)));
        }
        return list;
    }

    private static ServiceActionDto? SerializeServiceAction(MessageAction? act) => act switch
    {
        null => null,
        MessageActionPhoneCall pc => new ServiceActionDto("call",
            pc.reason is PhoneCallDiscardReasonMissed ? "Пропущенный вызов"
            : pc.reason is PhoneCallDiscardReasonBusy ? "Занято" : "Вызов завершён",
            pc.flags.HasFlag(MessageActionPhoneCall.Flags.video), pc.duration),
        MessageActionChatCreate cc => new ServiceActionDto("group_created", $"Создана группа «{cc.title}»"),
        MessageActionChannelCreate ch => new ServiceActionDto("channel_created", $"Создан канал «{ch.title}»"),
        MessageActionChatEditTitle ct => new ServiceActionDto("title_changed", $"Название изменено на «{ct.title}»"),
        MessageActionChatAddUser => new ServiceActionDto("user_added", "В группу добавлен участник"),
        MessageActionChatDeleteUser => new ServiceActionDto("user_left", "Участник покинул группу"),
        MessageActionChatJoinedByLink => new ServiceActionDto("user_joined", "Участник вступил по приглашению"),
        MessageActionPinMessage => new ServiceActionDto("pinned", "Сообщение закреплено"),
        MessageActionGroupCall gc => new ServiceActionDto("group_call", gc.duration > 0 ? $"Видеочат завершён ({gc.duration} сек.)" : "Начат видеочат"),
        MessageActionStarGift sg => new ServiceActionDto("gift", "Подарен коллекционный подарок Telegram"),
        MessageActionGiftStars gs => new ServiceActionDto("gift", $"Подарено звёзд: {gs.stars} ★"),
        MessageActionGiftPremium gp => new ServiceActionDto("gift", $"Подарена подписка Telegram Premium ({gp.days} дн.)"),
        MessageActionTodoCompletions => new ServiceActionDto("todo", "Обновлён статус задачи"),
        MessageActionBoostApply ba => new ServiceActionDto("boost", $"Применено голосов буста: {ba.boosts}"),
        _ => new ServiceActionDto("service", act.GetType().Name.Replace("MessageAction", ""))
    };
}
