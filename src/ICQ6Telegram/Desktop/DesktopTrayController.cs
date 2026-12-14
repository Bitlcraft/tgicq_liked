using System.Drawing;
using System.IO;
using System.Windows;
using System.Windows.Media;
using System.Xml.Linq;
using ICQ6Telegram.BoxelyRuntime;
using ICQ6Telegram.Config;
using WpfApp = System.Windows.Application;

namespace ICQ6Telegram.Desktop;

/// <summary>
/// Manages ICQ 6 Windows system tray icon (NotifyIcon), blink-on-unread timer,
/// authentic ICQ sound playback, and context actions without any WinForms main form.
/// </summary>
public sealed class DesktopTrayController : IDisposable
{
    private readonly BoxelyEngine _theme;
    private readonly AppSettings _settings;
    private readonly System.Windows.Forms.NotifyIcon _tray;
    private readonly Icon _onlineIcon;
    private readonly Icon _offlineIcon;
    private readonly Icon _msgIcon;
    private readonly Icon _ghostIcon;
    private readonly System.Windows.Threading.DispatcherTimer _blinkTimer;
    private readonly List<MediaPlayer> _activePlayers = [];
    private readonly AudioPlaybackEngine _deviceAudioEngine = new();
    private readonly Dictionary<string, string> _soundSchemeMap = new(StringComparer.OrdinalIgnoreCase);

    private bool _blinkPhase;
    private bool _hasUnread;
    private string _currentState = "disconnected";
    private bool _isOnline = true;
    private System.Windows.Forms.ToolStripMenuItem? _stealthItem;

    public event Action? OpenMainRequested;
    public event Action? ToggleMainRequested;
    public event Action? OpenPreferencesRequested;
    public event Action<bool>? PresenceChangeRequested;
    public event Action<bool>? StealthModeToggleRequested;
    public event Action? ExitRequested;

    public DesktopTrayController(BoxelyEngine theme, AppSettings settings)
    {
        _theme = theme;
        _settings = settings;

        _onlineIcon = LoadTrayIcon("Common/IcqIcons/SpecificIcons/TrayIcon/online.ico") ?? SystemIcons.Application;
        _offlineIcon = LoadTrayIcon("Common/IcqIcons/SpecificIcons/TrayIcon/offline.ico") ?? _onlineIcon;
        _msgIcon = LoadTrayIcon("Common/IcqIcons/SpecificIcons/TrayIcon/msg.ico") ?? _onlineIcon;
        _ghostIcon = LoadTrayIcon("Common/IcqIcons/SpecificIcons/TrayIcon/ghost.ico") ?? _onlineIcon;
        LoadSoundScheme();

        var menu = new System.Windows.Forms.ContextMenuStrip();
        menu.Items.Add("Открыть ICQ 6 Telegram", null, (_, _) => OpenMainRequested?.Invoke());
        menu.Items.Add("Показать / Скрыть контакты", null, (_, _) => ToggleMainRequested?.Invoke());
        menu.Items.Add("Параметры (Настройки)...", null, (_, _) => OpenPreferencesRequested?.Invoke());
        menu.Items.Add(new System.Windows.Forms.ToolStripSeparator());
        menu.Items.Add("В сети (Онлайн)", null, (_, _) => PresenceChangeRequested?.Invoke(true));
        menu.Items.Add("Невидимка (Offline в Telegram)", null, (_, _) => PresenceChangeRequested?.Invoke(false));
        _stealthItem = new System.Windows.Forms.ToolStripMenuItem("Режим чтения без отметки")
        {
            Checked = _settings.StealthRead,
            CheckOnClick = true
        };
        _stealthItem.CheckedChanged += (_, _) => StealthModeToggleRequested?.Invoke(_stealthItem.Checked);
        menu.Items.Add(_stealthItem);
        menu.Items.Add(new System.Windows.Forms.ToolStripSeparator());
        menu.Items.Add("Выход", null, (_, _) => ExitRequested?.Invoke());

        _tray = new System.Windows.Forms.NotifyIcon
        {
            Icon = _offlineIcon,
            Text = "ICQ 6 Telegram",
            Visible = true,
            ContextMenuStrip = menu
        };
        _tray.DoubleClick += (_, _) => OpenMainRequested?.Invoke();

        _blinkTimer = new System.Windows.Threading.DispatcherTimer
        {
            Interval = TimeSpan.FromMilliseconds(550)
        };
        _blinkTimer.Tick += (_, _) =>
        {
            if (!_hasUnread)
            {
                _blinkTimer.Stop();
                RefreshTrayIcon();
                return;
            }
            _blinkPhase = !_blinkPhase;
            _tray.Icon = _blinkPhase ? _msgIcon : BaseStatusIcon();
        };
    }

    public void UpdateState(string authState, bool online, int unreadChatsCount)
    {
        _currentState = authState;
        _isOnline = online;
        _hasUnread = unreadChatsCount > 0 && authState == "authorized";
        _tray.Text = authState == "authorized"
            ? (unreadChatsCount > 0 ? $"ICQ 6 Telegram ({unreadChatsCount} непрочит.)" : "ICQ 6 Telegram — В сети")
            : "ICQ 6 Telegram — Авторизация";

        if (_hasUnread)
        {
            if (!_blinkTimer.IsEnabled) _blinkTimer.Start();
        }
        else
        {
            _blinkTimer.Stop();
            RefreshTrayIcon();
        }
    }

    public void PulseUnread()
    {
        _hasUnread = true;
        if (!_blinkTimer.IsEnabled) _blinkTimer.Start();
    }

    private void LoadSoundScheme()
    {
        try
        {
            var soundsDir = Path.Combine(_theme.FrontendDir, "sounds", "Default");
            var schemeXml = Path.Combine(soundsDir, "Scheme.xml");
            if (File.Exists(schemeXml))
            {
                var doc = XDocument.Load(schemeXml);
                foreach (var s in doc.Descendants("s"))
                {
                    var alias = s.Attribute("alias")?.Value?.Trim();
                    var file = s.Attribute("file")?.Value?.Trim();
                    if (!string.IsNullOrEmpty(alias) && !string.IsNullOrEmpty(file))
                        _soundSchemeMap[alias] = file;
                }
            }
        }
        catch
        {
        }

        // Legacy & semantic aliases
        _soundSchemeMap.TryAdd("IncomingMsg", _soundSchemeMap.GetValueOrDefault("IncomingIM", "IncomingIM.mp3"));
        _soundSchemeMap.TryAdd("Startup", _soundSchemeMap.GetValueOrDefault("UserSignIn", "ISignIn.mp3"));
        _soundSchemeMap.TryAdd("Call", _soundSchemeMap.GetValueOrDefault("IncomingCall", "IncomingCall.mp3"));
    }

    public bool TryResolveSoundPath(string soundKey, out string resolvedPath)
    {
        resolvedPath = "";
        if (string.IsNullOrWhiteSpace(soundKey))
            return false;

        var soundsDir = Path.Combine(_theme.FrontendDir, "sounds", "Default");
        if (!Directory.Exists(soundsDir))
            return false;

        var candidates = new List<string>();
        if (_soundSchemeMap.TryGetValue(soundKey, out var mapped))
            candidates.Add(mapped);
        candidates.Add($"{soundKey}.mp3");
        candidates.Add($"{soundKey}.wav");

        foreach (var cand in candidates)
        {
            var direct = Path.Combine(soundsDir, cand);
            if (File.Exists(direct))
            {
                resolvedPath = direct;
                return true;
            }
            // Case-insensitive filename match inside sounds/Default
            var match = Directory.EnumerateFiles(soundsDir)
                .FirstOrDefault(f => string.Equals(Path.GetFileName(f), cand, StringComparison.OrdinalIgnoreCase));
            if (match is not null)
            {
                resolvedPath = match;
                return true;
            }
        }
        return false;
    }

    private bool IsSoundEventAllowed(string soundKey) => soundKey switch
    {
        "IncomingIM" or "IncomingMsg" => _settings.SoundIncomingMsg,
        "IncomingChat" => _settings.SoundIncomingGroup,
        "OutgoingIM" => _settings.SoundOutgoingMsg,
        "IncomingCall" or "Call" => _settings.SoundIncomingCall,
        "UserSignIn" or "Startup" => _settings.SoundSignIn,
        "FileTransferDone" => _settings.SoundFileDone,
        _ => true
    };

    public void PlaySound(string soundKey, bool forcePreview = false)
    {
        if (!forcePreview && (!_settings.SoundEnabled || !IsSoundEventAllowed(soundKey)))
            return;

        if (!TryResolveSoundPath(soundKey, out var path))
            return;

        if (!string.IsNullOrWhiteSpace(_settings.AudioOutputDevice)
            && _deviceAudioEngine.TryPlayFile(path, _settings.AudioOutputDevice, Math.Clamp(_settings.SoundVolume, 0.05, 1.0)))
        {
            return;
        }

        WpfApp.Current?.Dispatcher.BeginInvoke(() =>
        {
            try
            {
                // Cap concurrent audio instances to avoid handle buildup
                while (_activePlayers.Count >= 4)
                {
                    try { _activePlayers[0].Stop(); _activePlayers[0].Close(); } catch { }
                    _activePlayers.RemoveAt(0);
                }

                var player = new MediaPlayer
                {
                    Volume = Math.Clamp(_settings.SoundVolume, 0.05, 1.0)
                };
                player.MediaOpened += (_, _) =>
                {
                    try
                    {
                        player.Position = TimeSpan.Zero;
                        player.Play();
                    }
                    catch
                    {
                    }
                };
                player.MediaEnded += (_, _) =>
                {
                    try { player.Stop(); player.Close(); } catch { }
                    _activePlayers.Remove(player);
                };
                player.MediaFailed += (_, _) =>
                {
                    try { player.Close(); } catch { }
                    _activePlayers.Remove(player);
                };
                _activePlayers.Add(player);
                player.Open(new Uri(path, UriKind.Absolute));
                player.Play();
            }
            catch
            {
            }
        });
    }

    private Icon BaseStatusIcon()
    {
        if (_currentState != "authorized") return _offlineIcon;
        return _isOnline ? _onlineIcon : _ghostIcon;
    }

    private void RefreshTrayIcon() => _tray.Icon = BaseStatusIcon();

    private Icon? LoadTrayIcon(string relPath)
    {
        var full = _theme.ResolveImagePath(relPath);
        if (!File.Exists(full)) return null;
        try { return new Icon(full); }
        catch { return null; }
    }

    public void Dispose()
    {
        _blinkTimer.Stop();
        _deviceAudioEngine.Dispose();
        foreach (var p in _activePlayers.ToList())
        {
            try { p.Stop(); p.Close(); } catch { }
        }
        _activePlayers.Clear();
        _tray.Visible = false;
        _tray.Dispose();
    }
}
