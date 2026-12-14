using System.Collections.Concurrent;
using System.IO;
using System.Runtime.InteropServices;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Interop;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using ICQ6Telegram.BoxelyRuntime;
using ICQ6Telegram.Telegram;
using MediaColor = System.Windows.Media.Color;
using MediaBrush = System.Windows.Media.Brush;
using WpfImage = System.Windows.Controls.Image;

namespace ICQ6Telegram.Desktop;

internal static class IcqPalette
{
    public static readonly MediaColor BlueFrame = MediaColor.FromRgb(0x15, 0x79, 0xAA);
    public static readonly MediaColor TealText = MediaColor.FromRgb(0x12, 0x58, 0x6C);
    public static readonly MediaColor DarkText = MediaColor.FromRgb(0x16, 0x26, 0x33);
    public static readonly MediaColor MutedText = MediaColor.FromRgb(0x52, 0x76, 0x82);
    public static readonly MediaColor WindowBg = MediaColor.FromRgb(0xEC, 0xFE, 0xF2);
    public static readonly MediaColor CardBg = MediaColor.FromRgb(0xE2, 0xF7, 0xEC);
    public static readonly MediaColor HoverRow = MediaColor.FromRgb(0xD5, 0xFF, 0xA9);
    public static readonly MediaColor SelectedRow = MediaColor.FromRgb(0xAA, 0xED, 0x6A);
    public static readonly MediaColor BorderSoft = MediaColor.FromRgb(0x8E, 0xC5, 0xCC);
    public static readonly MediaColor UnreadGreen = MediaColor.FromRgb(0x59, 0xB3, 0x16);
    public static readonly System.Windows.Media.FontFamily IcqFont = new("Segoe UI Emoji, Tahoma");

    public static SolidColorBrush FreezeBrush(MediaColor c)
    {
        var b = new SolidColorBrush(c);
        b.Freeze();
        return b;
    }

    public static readonly SolidColorBrush TealTextBrush = FreezeBrush(TealText);
    public static readonly SolidColorBrush DarkTextBrush = FreezeBrush(DarkText);
    public static readonly SolidColorBrush MutedTextBrush = FreezeBrush(MutedText);
    public static readonly SolidColorBrush BorderSoftBrush = FreezeBrush(BorderSoft);
    public static readonly SolidColorBrush HoverRowBrush = FreezeBrush(HoverRow);
    public static readonly SolidColorBrush SelectedRowBrush = FreezeBrush(SelectedRow);
    public static readonly SolidColorBrush CardBgBrush = FreezeBrush(CardBg);
    public static readonly SolidColorBrush UnreadGreenBrush = FreezeBrush(UnreadGreen);

    public static string FormatBytes(long bytes)
    {
        if (bytes < 1024) return $"{bytes} B";
        if (bytes < 1024 * 1024) return $"{bytes / 1024.0:0.0} KB";
        return $"{bytes / (1024.0 * 1024.0):0.0} MB";
    }
}

public static class WpfMediaCache
{
    private static readonly ConcurrentDictionary<string, BitmapSource?> DiskCache = new(StringComparer.OrdinalIgnoreCase);
    private static readonly ConcurrentDictionary<string, BitmapSource> AvatarMemoryCache = new(StringComparer.Ordinal);
    private static readonly ConcurrentDictionary<string, byte> EmptyAvatarPeers = new(StringComparer.Ordinal);
    private static readonly ConcurrentDictionary<string, byte> InFlightAvatars = new(StringComparer.Ordinal);

    public static bool TryGetAvatarBitmap(string peerId, int decodeWidth, out BitmapSource? bitmap)
    {
        var cacheKey = $"{peerId}|{decodeWidth}";
        if (AvatarMemoryCache.TryGetValue(cacheKey, out var bmp))
        {
            bitmap = bmp;
            return true;
        }
        if (EmptyAvatarPeers.ContainsKey(peerId))
        {
            bitmap = null;
            return true;
        }
        bitmap = null;
        return false;
    }

    public static void ClearAvatarCache()
    {
        AvatarMemoryCache.Clear();
        EmptyAvatarPeers.Clear();
    }

    public static void AttachAvatarAsync(
        WpfImage target,
        string peerId,
        Func<Task<CachedMedia?>> resolver,
        int decodeWidth = 48,
        BitmapSource? fallback = null,
        Func<bool>? shouldApply = null)
    {
        if (TryGetAvatarBitmap(peerId, decodeWidth, out var cached))
        {
            var next = cached ?? fallback;
            if (next is not null && !ReferenceEquals(target.Source, next))
                target.Source = next;
            return;
        }

        if (fallback is not null && !ReferenceEquals(target.Source, fallback))
            target.Source = fallback;

        var cacheKey = $"{peerId}|{decodeWidth}";
        _ = Task.Run(async () =>
        {
            if (!InFlightAvatars.TryAdd(cacheKey, 1))
            {
                // Brief wait if another row already triggered download for same peer
                for (int k = 0; k < 20; k++)
                {
                    await Task.Delay(60);
                    if (AvatarMemoryCache.TryGetValue(cacheKey, out var ready))
                    {
                        await target.Dispatcher.InvokeAsync(() =>
                        {
                            if (shouldApply?.Invoke() != false && !ReferenceEquals(target.Source, ready))
                                target.Source = ready;
                        });
                        return;
                    }
                    if (EmptyAvatarPeers.ContainsKey(peerId))
                        return;
                }
            }

            try
            {
                var media = await resolver();
                if (media is null || !File.Exists(media.FilePath))
                {
                    EmptyAvatarPeers[peerId] = 1;
                    return;
                }
                var bmp = LoadFile(media.FilePath, decodeWidth);
                if (bmp is not null)
                {
                    AvatarMemoryCache[cacheKey] = bmp;
                    EmptyAvatarPeers.TryRemove(peerId, out _);
                    await target.Dispatcher.InvokeAsync(() =>
                    {
                        if (shouldApply?.Invoke() != false && !ReferenceEquals(target.Source, bmp))
                            target.Source = bmp;
                    });
                }
            }
            catch
            {
            }
            finally
            {
                InFlightAvatars.TryRemove(cacheKey, out _);
            }
        });
    }

    public static BitmapSource? LoadFile(string? path, int decodeWidth = 0)
    {
        if (string.IsNullOrWhiteSpace(path) || !File.Exists(path))
            return null;

        var key = $"{path}|{decodeWidth}";
        return DiskCache.GetOrAdd(key, _ =>
        {
            try
            {
                using var fs = new FileStream(path, FileMode.Open, FileAccess.Read, FileShare.ReadWrite);
                var bi = new BitmapImage();
                bi.BeginInit();
                bi.CacheOption = BitmapCacheOption.OnLoad;
                if (decodeWidth > 0) bi.DecodePixelWidth = decodeWidth;
                bi.StreamSource = fs;
                bi.EndInit();
                bi.Freeze();
                return bi;
            }
            catch
            {
                try
                {
                    using var fs = new FileStream(path, FileMode.Open, FileAccess.Read, FileShare.ReadWrite);
                    var dec = BitmapDecoder.Create(fs, BitmapCreateOptions.None, BitmapCacheOption.OnLoad);
                    if (dec.Frames.Count == 0) return null;
                    var frame = dec.Frames[0];
                    frame.Freeze();
                    return frame;
                }
                catch
                {
                    return null;
                }
            }
        });
    }

    public static BitmapSource? LoadBytes(byte[]? data)
    {
        if (data is null || data.Length == 0) return null;
        try
        {
            using var ms = new MemoryStream(data);
            var bi = new BitmapImage();
            bi.BeginInit();
            bi.CacheOption = BitmapCacheOption.OnLoad;
            bi.StreamSource = ms;
            bi.EndInit();
            bi.Freeze();
            return bi;
        }
        catch
        {
            return null;
        }
    }

    public static void AttachAsync(WpfImage target, Func<Task<CachedMedia?>> resolver, int decodeWidth = 0, BitmapSource? fallback = null)
    {
        if (fallback is not null && target.Source is null)
            target.Source = fallback;

        _ = Task.Run(async () =>
        {
            try
            {
                var media = await resolver();
                if (media is null || !File.Exists(media.FilePath))
                    return;
                var bmp = LoadFile(media.FilePath, decodeWidth);
                if (bmp is not null)
                {
                    await target.Dispatcher.InvokeAsync(() =>
                    {
                        target.Source = bmp;
                    });
                }
            }
            catch
            {
            }
        });
    }

    public static BitmapSource? GetStatusBitmap(BoxelyEngine theme, DialogDto dialog)
    {
        string rel = dialog.Kind switch
        {
            "saved" => "Common/IcqIcons/StatusIcons/status_avail.png",
            "bot" => "Common/IcqIcons/StatusIcons/status_undefined.png",
            "group" or "supergroup" or "forum" => "Common/IcqIcons/StatusIcons/multichat.png",
            "channel" => "Common/IcqIcons/StatusIcons/phoneStatus_avail.png",
            _ => dialog.Status switch
            {
                "online" => "Common/IcqIcons/StatusIcons/status_avail.png",
                "recently" => "Common/IcqIcons/StatusIcons/status_away.png",
                "last_week" or "last_month" => "Common/IcqIcons/StatusIcons/status_na.png",
                _ => "Common/IcqIcons/StatusIcons/status_off.png"
            }
        };
        return theme.GetBitmap(rel) ?? theme.GetBitmap("Common/IcqIcons/StatusIcons/status_off.png");
    }

    public static FrameworkElement CreateVerifiedBadge()
    {
        // Pure vector geometric ICQ check badge (no modern Unicode emojis in chrome)
        var grid = new Grid { Width = 12, Height = 12, Margin = new Thickness(4, 0, 0, 0), VerticalAlignment = VerticalAlignment.Center };
        var bg = new System.Windows.Shapes.Ellipse
        {
            Fill = IcqPalette.FreezeBrush(MediaColor.FromRgb(0x1E, 0x88, 0xE5)),
            Width = 12,
            Height = 12
        };
        var check = new System.Windows.Shapes.Path
        {
            Stroke = System.Windows.Media.Brushes.White,
            StrokeThickness = 1.6,
            StrokeStartLineCap = PenLineCap.Round,
            StrokeEndLineCap = PenLineCap.Round,
            Data = Geometry.Parse("M 3,6.2 L 5.2,8.4 L 9.1,3.8")
        };
        grid.Children.Add(bg);
        grid.Children.Add(check);
        grid.ToolTip = "Подтверждённый";
        return grid;
    }

    public static FrameworkElement CreateMutedBadge()
    {
        // Minimal muted indicator without distracting Unicode icons
        var border = new Border
        {
            Background = IcqPalette.FreezeBrush(MediaColor.FromRgb(0xD8, 0xE8, 0xE5)),
            CornerRadius = new CornerRadius(3),
            Padding = new Thickness(4, 0, 4, 0),
            Margin = new Thickness(4, 0, 0, 0),
            VerticalAlignment = VerticalAlignment.Center
        };
        border.Child = new TextBlock
        {
            Text = "без зв.",
            FontFamily = new System.Windows.Media.FontFamily("Tahoma"),
            FontSize = 9,
            Foreground = IcqPalette.MutedTextBrush
        };
        return border;
    }

    public static string FormatBytes(long bytes)
    {
        if (bytes < 1024) return $"{bytes} Б";
        if (bytes < 1024 * 1024) return $"{bytes / 1024.0:0.0} КБ";
        return $"{bytes / (1024.0 * 1024.0):0.0} МБ";
    }
}

/// <summary>
/// Fixes Windows CF_DIB / HBITMAP zero-alpha bug where PngBitmapEncoder produces blank white images
/// on Ctrl+V paste; extracts FileDropList, raw PNG streams, WPF BitmapSource, or GDI+ Bitmap safely.
/// </summary>
public static class ClipboardMediaHelper
{
    public static List<string> ExtractFilesOrImageFromClipboard(string cacheDir)
    {
        var result = new List<string>();
        try
        {
            if (System.Windows.Clipboard.ContainsFileDropList())
            {
                var files = System.Windows.Clipboard.GetFileDropList();
                foreach (string? f in files)
                {
                    if (!string.IsNullOrWhiteSpace(f) && File.Exists(f))
                        result.Add(f);
                }
                if (result.Count > 0)
                    return result;
            }

            if (System.Windows.Clipboard.GetData("PNG") is Stream pngStream)
            {
                using var ms = new MemoryStream();
                pngStream.CopyTo(ms);
                ms.Position = 0;
                var dec = BitmapDecoder.Create(ms, BitmapCreateOptions.PreservePixelFormat, BitmapCacheOption.OnLoad);
                if (dec.Frames.Count > 0)
                {
                    var saved = SaveBitmapSourceAsOpaqueJpeg(dec.Frames[0], cacheDir);
                    if (saved is not null)
                    {
                        result.Add(saved);
                        return result;
                    }
                }
            }

            if (System.Windows.Clipboard.ContainsImage())
            {
                var src = System.Windows.Clipboard.GetImage();
                if (src is not null)
                {
                    var saved = SaveBitmapSourceAsOpaqueJpeg(src, cacheDir);
                    if (saved is not null)
                    {
                        result.Add(saved);
                        return result;
                    }
                }
            }

            if (System.Windows.Forms.Clipboard.ContainsImage())
            {
                using var gdi = System.Windows.Forms.Clipboard.GetImage();
                if (gdi is not null)
                {
                    var outPath = Path.Combine(cacheDir, $"clip_{Guid.NewGuid():N}.jpg");
                    gdi.Save(outPath, System.Drawing.Imaging.ImageFormat.Jpeg);
                    if (File.Exists(outPath) && new FileInfo(outPath).Length > 0)
                        result.Add(outPath);
                }
            }
        }
        catch
        {
        }
        return result;
    }

    public static string? SaveBitmapSourceAsOpaqueJpeg(BitmapSource src, string cacheDir)
    {
        if (src.PixelWidth <= 0 || src.PixelHeight <= 0)
            return null;

        Directory.CreateDirectory(cacheDir);
        var bgra = src.Format == PixelFormats.Bgra32 ? src : new FormatConvertedBitmap(src, PixelFormats.Bgra32, null, 0);
        int w = bgra.PixelWidth;
        int h = bgra.PixelHeight;
        int stride = w * 4;
        var px = new byte[stride * h];
        bgra.CopyPixels(px, stride, 0);

        bool hasNonZeroAlpha = false;
        for (int i = 3; i < px.Length; i += 4)
        {
            if (px[i] != 0) { hasNonZeroAlpha = true; break; }
        }

        // Convert to opaque Bgr24 against white: if GDI HBITMAP set all alpha=0, ignore alpha so RGB pixels stay intact!
        var outBgr = new byte[w * h * 3];
        int o = 0;
        for (int y = 0; y < h; y++)
        {
            int rowOff = y * stride;
            for (int x = 0; x < w; x++)
            {
                int idx = rowOff + x * 4;
                byte b = px[idx + 0];
                byte g = px[idx + 1];
                byte r = px[idx + 2];
                byte a = hasNonZeroAlpha ? px[idx + 3] : (byte)255;
                if (a < 255)
                {
                    b = (byte)((b * a + 255 * (255 - a)) / 255);
                    g = (byte)((g * a + 255 * (255 - a)) / 255);
                    r = (byte)((r * a + 255 * (255 - a)) / 255);
                }
                outBgr[o++] = b;
                outBgr[o++] = g;
                outBgr[o++] = r;
            }
        }

        var opaqueBmp = BitmapSource.Create(w, h, 96, 96, PixelFormats.Bgr24, null, outBgr, w * 3);
        var outPath = Path.Combine(cacheDir, $"clip_{Guid.NewGuid():N}.jpg");
        using (var fs = File.Create(outPath))
        {
            var enc = new JpegBitmapEncoder { QualityLevel = 92 };
            enc.Frames.Add(BitmapFrame.Create(opaqueBmp));
            enc.Save(fs);
        }
        return File.Exists(outPath) && new FileInfo(outPath).Length > 0 ? outPath : null;
    }
}

/// <summary>
/// Enables native Win32 smooth 8-edge resizing + drag-move on layered chromeless WPF windows.
/// </summary>
internal static class Win32WindowHelper
{
    private const int WM_SYSCOMMAND = 0x0112;
    private const int SC_SIZE = 0xF000;

    [DllImport("user32.dll")]
    private static extern IntPtr SendMessage(IntPtr hWnd, int msg, IntPtr wParam, IntPtr lParam);

    public static void AttachResizeBehavior(Window window, double gripSize = 8)
    {
        window.MouseMove += (_, e) =>
        {
            if (window.ResizeMode is ResizeMode.NoResize or ResizeMode.CanMinimize || window.WindowState == WindowState.Maximized)
            {
                window.Cursor = System.Windows.Input.Cursors.Arrow;
                return;
            }
            var dir = HitTestDirection(window, e.GetPosition(window), gripSize);
            window.Cursor = dir switch
            {
                1 or 2 => System.Windows.Input.Cursors.SizeWE,
                3 or 6 => System.Windows.Input.Cursors.SizeNS,
                4 or 8 => System.Windows.Input.Cursors.SizeNWSE,
                5 or 7 => System.Windows.Input.Cursors.SizeNESW,
                _ => System.Windows.Input.Cursors.Arrow
            };
        };

        window.PreviewMouseLeftButtonDown += (_, e) =>
        {
            if (window.ResizeMode is ResizeMode.NoResize or ResizeMode.CanMinimize || window.WindowState == WindowState.Maximized)
                return;
            var dir = HitTestDirection(window, e.GetPosition(window), gripSize);
            if (dir != 0)
            {
                var hwnd = new WindowInteropHelper(window).Handle;
                if (hwnd != IntPtr.Zero)
                {
                    e.Handled = true;
                    SendMessage(hwnd, WM_SYSCOMMAND, (IntPtr)(SC_SIZE + dir), IntPtr.Zero);
                }
            }
        };
    }

    private static int HitTestDirection(Window w, System.Windows.Point pt, double grip)
    {
        bool left = pt.X <= grip;
        bool right = pt.X >= w.ActualWidth - grip;
        bool top = pt.Y <= grip;
        bool bot = pt.Y >= w.ActualHeight - grip;

        if (top && left) return 4;
        if (top && right) return 5;
        if (bot && left) return 7;
        if (bot && right) return 8;
        if (left) return 1;
        if (right) return 2;
        if (top) return 3;
        if (bot) return 6;
        return 0;
    }
}
