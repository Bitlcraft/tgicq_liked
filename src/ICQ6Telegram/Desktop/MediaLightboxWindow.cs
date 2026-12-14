using System.IO;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using MediaColor = System.Windows.Media.Color;
using WpfImage = System.Windows.Controls.Image;

namespace ICQ6Telegram.Desktop;

public sealed record LightboxMediaItem(
    string Kind, // photo | video
    string? FilePath,
    Func<IProgress<(long Downloaded, long Total)>?, Task<Telegram.CachedMedia?>>? ResolveAsync = null,
    string? Caption = null);

/// <summary>
/// Minimalist, distraction-free full-screen photo & video lightbox engine.
/// Controls:
///   - Space or Left-click directly on video: Pause / Resume playback
///   - Escape or Left-click on empty dark area around media: Exit viewer
///   - Left / Right arrows (multi-item albums): Previous / Next item
/// </summary>
public sealed class MediaLightboxWindow : Window
{
    private readonly List<LightboxMediaItem> _items;
    private int _index;

    private readonly Grid _backdrop;
    private readonly Grid _stageHost;
    private readonly WpfImage _photoView;
    private readonly MediaElement _videoView;
    private readonly AnimatedVideoControl _fallbackVideoView;
    private readonly TextBlock _statusText;
    private readonly Border _pauseGlyph;

    private bool _isVideo;
    private bool _isPaused;
    private bool _useFallbackAnim;
    private double _stageMaxW;
    private double _stageMaxH;

    public int CurrentIndex => _index;
    public bool IsPaused => _isPaused;
    public bool IsVideoActive => _isVideo;

    public MediaLightboxWindow(IReadOnlyList<LightboxMediaItem> items, int initialIndex = 0)
    {
        if (items.Count == 0)
            throw new ArgumentException("At least one media item is required.", nameof(items));

        _items = items.ToList();
        _index = Math.Clamp(initialIndex, 0, _items.Count - 1);

        var work = SystemParameters.WorkArea;
        Left = work.Left;
        Top = work.Top;
        Width = Math.Max(640, work.Width);
        Height = Math.Max(480, work.Height);

        _stageMaxW = Math.Max(320, Width * 0.90);
        _stageMaxH = Math.Max(240, Height * 0.90);

        WindowStyle = WindowStyle.None;
        AllowsTransparency = true;
        ShowInTaskbar = false;
        ResizeMode = ResizeMode.NoResize;
        Topmost = true;
        Focusable = true;
        Background = System.Windows.Media.Brushes.Transparent;
        Loaded += (_, _) => { Activate(); Focus(); };

        _backdrop = new Grid
        {
            Background = new SolidColorBrush(MediaColor.FromArgb(0xDC, 0x08, 0x0C, 0x12)),
            IsHitTestVisible = true
        };
        // Clicking empty area not filled by photo/video exits immediately
        _backdrop.MouseLeftButtonUp += (_, e) =>
        {
            if (e.Handled) return;
            Close();
        };

        _stageHost = new Grid
        {
            HorizontalAlignment = System.Windows.HorizontalAlignment.Center,
            VerticalAlignment = VerticalAlignment.Center,
            Background = System.Windows.Media.Brushes.Transparent
        };
        // Clicking inside media area NEVER closes viewer; for video it toggles pause/play
        _stageHost.MouseLeftButtonUp += (_, e) =>
        {
            e.Handled = true;
            if (_isVideo)
                TogglePlayPause();
        };

        _photoView = new WpfImage
        {
            MaxWidth = _stageMaxW,
            MaxHeight = _stageMaxH,
            Stretch = Stretch.Uniform,
            StretchDirection = StretchDirection.DownOnly,
            Visibility = Visibility.Collapsed
        };
        RenderOptions.SetBitmapScalingMode(_photoView, BitmapScalingMode.HighQuality);

        _videoView = new MediaElement
        {
            MaxWidth = _stageMaxW,
            MaxHeight = _stageMaxH,
            Stretch = Stretch.Uniform,
            LoadedBehavior = MediaState.Manual,
            UnloadedBehavior = MediaState.Manual,
            ScrubbingEnabled = true,
            Visibility = Visibility.Collapsed,
            Cursor = System.Windows.Input.Cursors.Hand
        };
        _videoView.MediaOpened += (_, _) =>
        {
            // Lock tight bounds matching video aspect ratio so outside backdrop clicks remain exact
            int vw = _videoView.NaturalVideoWidth;
            int vh = _videoView.NaturalVideoHeight;
            if (vw > 0 && vh > 0)
            {
                double s = Math.Min(_stageMaxW / vw, _stageMaxH / vh);
                _videoView.Width = Math.Round(vw * s);
                _videoView.Height = Math.Round(vh * s);
            }
        };
        _videoView.MediaEnded += (_, _) =>
        {
            if (!_isVideo || _useFallbackAnim) return;
            _videoView.Position = TimeSpan.Zero;
            if (!_isPaused)
                _videoView.Play();
        };
        _videoView.MediaFailed += (_, _) => SwitchToFallbackVideoDecoder();

        _fallbackVideoView = new AnimatedVideoControl
        {
            MaxWidth = _stageMaxW,
            MaxHeight = _stageMaxH,
            Stretch = Stretch.Uniform,
            Visibility = Visibility.Collapsed,
            Cursor = System.Windows.Input.Cursors.Hand
        };

        _statusText = new TextBlock
        {
            Foreground = System.Windows.Media.Brushes.White,
            FontFamily = new System.Windows.Media.FontFamily("Tahoma"),
            FontSize = 12,
            HorizontalAlignment = System.Windows.HorizontalAlignment.Center,
            VerticalAlignment = VerticalAlignment.Center,
            IsHitTestVisible = false,
            Visibility = Visibility.Collapsed
        };

        _pauseGlyph = new Border
        {
            Background = new SolidColorBrush(MediaColor.FromArgb(0x9A, 0x0A, 0x10, 0x18)),
            CornerRadius = new CornerRadius(24),
            Width = 48,
            Height = 48,
            HorizontalAlignment = System.Windows.HorizontalAlignment.Center,
            VerticalAlignment = VerticalAlignment.Center,
            IsHitTestVisible = false,
            Visibility = Visibility.Collapsed,
            Child = new TextBlock
            {
                Text = "⏸",
                FontSize = 20,
                Foreground = System.Windows.Media.Brushes.White,
                HorizontalAlignment = System.Windows.HorizontalAlignment.Center,
                VerticalAlignment = VerticalAlignment.Center
            }
        };

        _stageHost.Children.Add(_photoView);
        _stageHost.Children.Add(_videoView);
        _stageHost.Children.Add(_fallbackVideoView);
        _stageHost.Children.Add(_statusText);
        _stageHost.Children.Add(_pauseGlyph);

        _backdrop.Children.Add(_stageHost);
        Content = _backdrop;

        PreviewKeyDown += OnViewerKeyDown;
        Closed += (_, _) => CleanupMedia();

        _ = LoadCurrentItemAsync();
    }

    public static void ShowPhoto(Window? owner, string filePath)
    {
        var win = new MediaLightboxWindow([new LightboxMediaItem("photo", filePath)], 0);
        if (owner is not null && owner.IsVisible) win.Owner = owner;
        win.Show();
    }

    public static void ShowVideo(Window? owner, string filePath)
    {
        var win = new MediaLightboxWindow([new LightboxMediaItem("video", filePath)], 0);
        if (owner is not null && owner.IsVisible) win.Owner = owner;
        win.Show();
    }

    public static void ShowItems(Window? owner, IReadOnlyList<LightboxMediaItem> items, int initialIndex = 0)
    {
        var win = new MediaLightboxWindow(items, initialIndex);
        if (owner is not null && owner.IsVisible) win.Owner = owner;
        win.Show();
    }

    public void TogglePlayPause()
    {
        if (!_isVideo) return;
        _isPaused = !_isPaused;
        if (_useFallbackAnim)
        {
            _fallbackVideoView.TogglePause();
            _isPaused = _fallbackVideoView.IsPaused;
        }
        else
        {
            try
            {
                if (_isPaused) _videoView.Pause();
                else _videoView.Play();
            }
            catch { }
        }
        _pauseGlyph.Visibility = _isPaused ? Visibility.Visible : Visibility.Collapsed;
    }

    public async Task NavigateAsync(int delta)
    {
        if (_items.Count <= 1) return;
        int next = (_index + delta) % _items.Count;
        if (next < 0) next += _items.Count;
        _index = next;
        await LoadCurrentItemAsync();
    }

    private void OnViewerKeyDown(object sender, System.Windows.Input.KeyEventArgs e)
    {
        if (e.Key == Key.Escape)
        {
            e.Handled = true;
            Close();
        }
        else if (e.Key == Key.Space && _isVideo)
        {
            e.Handled = true;
            TogglePlayPause();
        }
        else if (e.Key == Key.Left && _items.Count > 1)
        {
            e.Handled = true;
            _ = NavigateAsync(-1);
        }
        else if (e.Key == Key.Right && _items.Count > 1)
        {
            e.Handled = true;
            _ = NavigateAsync(1);
        }
    }

    private async Task LoadCurrentItemAsync()
    {
        CleanupMedia();
        _isPaused = false;
        _useFallbackAnim = false;
        _pauseGlyph.Visibility = Visibility.Collapsed;
        _photoView.Visibility = Visibility.Collapsed;
        _videoView.Visibility = Visibility.Collapsed;
        _fallbackVideoView.Visibility = Visibility.Collapsed;

        var item = _items[_index];
        _isVideo = item.Kind is "video" or "video_note" or "gif";

        var path = item.FilePath;
        if ((string.IsNullOrEmpty(path) || !File.Exists(path)) && item.ResolveAsync is not null)
        {
            _statusText.Text = "Загрузка...";
            _statusText.Visibility = Visibility.Visible;
            var prog = new Progress<(long Downloaded, long Total)>(p =>
            {
                if (p.Total > 0)
                {
                    int pct = (int)Math.Clamp(p.Downloaded * 100 / p.Total, 0, 100);
                    Dispatcher.BeginInvoke(() => _statusText.Text = $"Загрузка: {pct}%");
                }
            });
            try
            {
                var resolved = await item.ResolveAsync(prog);
                path = resolved?.FilePath;
                if (!string.IsNullOrEmpty(path))
                    _items[_index] = item with { FilePath = path };
            }
            catch (Exception ex)
            {
                _statusText.Text = ex.Message;
                return;
            }
        }

        _statusText.Visibility = Visibility.Collapsed;
        if (string.IsNullOrEmpty(path) || !File.Exists(path))
        {
            _statusText.Text = "Файл недоступен";
            _statusText.Visibility = Visibility.Visible;
            return;
        }

        if (_isVideo)
        {
            _videoView.ClearValue(WidthProperty);
            _videoView.ClearValue(HeightProperty);
            _videoView.Source = new Uri(path);
            _videoView.Visibility = Visibility.Visible;
            try { _videoView.Play(); } catch { SwitchToFallbackVideoDecoder(); }
        }
        else
        {
            var bmp = WpfMediaCache.LoadFile(path, 0);
            if (bmp is null)
            {
                _statusText.Text = "Не удалось открыть изображение";
                _statusText.Visibility = Visibility.Visible;
                return;
            }
            _photoView.Source = bmp;
            _photoView.Visibility = Visibility.Visible;
        }
    }

    private void SwitchToFallbackVideoDecoder()
    {
        if (!_isVideo) return;
        var path = _items[_index].FilePath;
        if (string.IsNullOrEmpty(path) || !File.Exists(path)) return;
        _useFallbackAnim = true;
        try { _videoView.Stop(); _videoView.Source = null; } catch { }
        _videoView.Visibility = Visibility.Collapsed;
        _fallbackVideoView.Visibility = Visibility.Visible;
        _fallbackVideoView.LoadFromFile(path, (int)Math.Max(640, _stageMaxW), 240);
    }

    private void CleanupMedia()
    {
        try
        {
            _videoView.Stop();
            _videoView.Close();
            _videoView.Source = null;
        }
        catch { }
    }
}
