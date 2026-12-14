using System.Runtime.InteropServices;
using System.Windows;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using System.Windows.Threading;
using WpfImage = System.Windows.Controls.Image;

namespace ICQ6Telegram.Desktop;

/// <summary>
/// Pure native C# mini animation engine for Telegram GIFs (.mp4/.gif) and Video Stickers (.webm).
/// Uses Windows Media Foundation IMFSourceReader (and WIC GifBitmapDecoder for .gif) to decode
/// compact frame loops into WriteableBitmaps without WebView2, external FFmpeg, or heavy WMP HWNDs.
/// </summary>
public sealed class AnimatedVideoControl : WpfImage
{
    public sealed record DecodedFrame(byte[] BgraPixels, int DelayMs);

    public sealed record DecodedAnimation(int Width, int Height, bool HasAlpha, List<DecodedFrame> Frames);

    private DecodedAnimation? _anim;
    private WriteableBitmap? _wb;
    private readonly DispatcherTimer _timer;
    private int _frameIdx;
    private DateTime _nextFrameUtc;
    private string _loadedPath = "";
    private int _loadGeneration;
    private bool _paused;

    public bool HasAnimation => _anim is { Frames.Count: > 0 };
    public bool IsPaused => _paused;

    public void TogglePause()
    {
        _paused = !_paused;
        if (_paused)
            _timer.Stop();
        else
            UpdatePlayState();
    }

    public AnimatedVideoControl()
    {
        Stretch = Stretch.Uniform;
        _timer = new DispatcherTimer(DispatcherPriority.Render)
        {
            Interval = TimeSpan.FromMilliseconds(33)
        };
        _timer.Tick += OnTick;
        Loaded += (_, _) => UpdatePlayState();
        Unloaded += (_, _) => _timer.Stop();
        IsVisibleChanged += (_, _) => UpdatePlayState();
    }

    public void LoadFromFile(string? filePath, int maxDimension = 260, int maxFrames = 96)
    {
        if (string.IsNullOrWhiteSpace(filePath) || !File.Exists(filePath))
            return;
        if (string.Equals(_loadedPath, filePath, StringComparison.OrdinalIgnoreCase) && _anim is not null)
        {
            UpdatePlayState();
            return;
        }

        _loadedPath = filePath;
        int gen = ++_loadGeneration;
        _timer.Stop();

        _ = Task.Run(() =>
        {
            var anim = DecodeAnimationFromFile(filePath, maxDimension, maxFrames);
            if (anim is null || anim.Frames.Count == 0)
                return;

            Dispatcher.BeginInvoke(() =>
            {
                if (gen != _loadGeneration) return;
                ApplyDecodedAnimation(anim);
            });
        });
    }

    public bool LoadSyncForTest(string filePath, int maxDimension = 240, int maxFrames = 32)
    {
        var anim = DecodeAnimationFromFile(filePath, maxDimension, maxFrames);
        if (anim is null || anim.Frames.Count == 0)
            return false;
        _loadedPath = filePath;
        ApplyDecodedAnimation(anim);
        return true;
    }

    private void ApplyDecodedAnimation(DecodedAnimation anim)
    {
        _anim = anim;
        _frameIdx = 0;
        _nextFrameUtc = DateTime.UtcNow.AddMilliseconds(anim.Frames[0].DelayMs);
        _wb = new WriteableBitmap(
            anim.Width,
            anim.Height,
            96,
            96,
            anim.HasAlpha ? PixelFormats.Bgra32 : PixelFormats.Bgr32,
            null);
        Source = _wb;
        RenderFrame(0);
        UpdatePlayState();
    }

    private void UpdatePlayState()
    {
        if (_anim is { Frames.Count: > 1 } && IsLoaded && IsVisible && !_paused)
        {
            if (!_timer.IsEnabled)
                _timer.Start();
        }
        else
        {
            _timer.Stop();
        }
    }

    private void OnTick(object? sender, EventArgs e)
    {
        if (_anim is null || _anim.Frames.Count <= 1 || _wb is null)
        {
            _timer.Stop();
            return;
        }
        var now = DateTime.UtcNow;
        if (now < _nextFrameUtc)
            return;

        _frameIdx = (_frameIdx + 1) % _anim.Frames.Count;
        RenderFrame(_frameIdx);
        _nextFrameUtc = now.AddMilliseconds(Math.Clamp(_anim.Frames[_frameIdx].DelayMs, 20, 400));
    }

    private void RenderFrame(int index)
    {
        if (_anim is null || _wb is null || index < 0 || index >= _anim.Frames.Count)
            return;
        var f = _anim.Frames[index];
        _wb.WritePixels(new Int32Rect(0, 0, _anim.Width, _anim.Height), f.BgraPixels, _anim.Width * 4, 0);
    }

    public static DecodedAnimation? DecodeAnimationFromFile(string filePath, int maxDimension = 260, int maxFrames = 96)
    {
        var ext = Path.GetExtension(filePath).ToLowerInvariant();
        if (ext == ".gif")
            return DecodeWicGif(filePath, maxDimension, maxFrames);
        return DecodeMediaFoundationVideo(filePath, maxDimension, maxFrames);
    }

    private static DecodedAnimation? DecodeWicGif(string filePath, int maxDimension, int maxFrames)
    {
        try
        {
            using var fs = new FileStream(filePath, FileMode.Open, FileAccess.Read, FileShare.ReadWrite);
            var dec = BitmapDecoder.Create(fs, BitmapCreateOptions.PreservePixelFormat, BitmapCacheOption.OnLoad);
            if (dec.Frames.Count == 0) return null;

            int srcW = dec.Frames[0].PixelWidth;
            int srcH = dec.Frames[0].PixelHeight;
            if (srcW <= 0 || srcH <= 0) return null;

            double scale = Math.Min(1.0, maxDimension / (double)Math.Max(srcW, srcH));
            int dstW = Math.Max(1, (int)Math.Round(srcW * scale));
            int dstH = Math.Max(1, (int)Math.Round(srcH * scale));

            var frames = new List<DecodedFrame>();
            int count = Math.Min(maxFrames, dec.Frames.Count);
            for (int i = 0; i < count; i++)
            {
                BitmapSource src = dec.Frames[i];
                if (scale < 0.999)
                    src = new TransformedBitmap(src, new ScaleTransform(dstW / (double)src.PixelWidth, dstH / (double)src.PixelHeight));
                var bgra = src.Format == PixelFormats.Bgra32 ? src : new FormatConvertedBitmap(src, PixelFormats.Bgra32, null, 0);
                var buf = new byte[dstW * dstH * 4];
                bgra.CopyPixels(buf, dstW * 4, 0);

                int delayMs = 60;
                if (dec.Frames[i].Metadata is BitmapMetadata meta)
                {
                    try
                    {
                        if (meta.GetQuery("/grctlext/Delay") is ushort cs && cs > 0)
                            delayMs = Math.Clamp(cs * 10, 25, 500);
                    }
                    catch { }
                }
                frames.Add(new DecodedFrame(buf, delayMs));
            }
            return new DecodedAnimation(dstW, dstH, true, frames);
        }
        catch
        {
            return null;
        }
    }

    private static DecodedAnimation? DecodeMediaFoundationVideo(string filePath, int maxDimension, int maxFrames)
    {
        if (!MediaFoundationInterop.EnsureInitialized())
            return null;

        MediaFoundationInterop.IMFAttributes? attrs = null;
        MediaFoundationInterop.IMFSourceReader? reader = null;
        try
        {
            MediaFoundationInterop.MFCreateAttributes(out attrs, 1);
            var kProc = MediaFoundationInterop.MF_SOURCE_READER_ENABLE_VIDEO_PROCESSING;
            attrs?.SetUINT32(ref kProc, 1);

            if (MediaFoundationInterop.MFCreateSourceReaderFromURL(filePath, attrs, out reader) < 0 || reader is null)
                return null;

            bool useAlpha = false;
            if (!TryConfigureVideoSubtype(reader, MediaFoundationInterop.MFVideoFormat_ARGB32))
            {
                if (!TryConfigureVideoSubtype(reader, MediaFoundationInterop.MFVideoFormat_RGB32))
                    return null;
            }
            else
            {
                useAlpha = true;
            }

            if (reader.GetCurrentMediaType(MediaFoundationInterop.MF_SOURCE_READER_FIRST_VIDEO_STREAM, out var actualType) < 0)
                return null;

            int srcW = 0, srcH = 0, stride = 0, fpsNum = 24, fpsDen = 1;
            try
            {
                var kSize = MediaFoundationInterop.MF_MT_FRAME_SIZE;
                if (actualType.GetUINT64(ref kSize, out ulong size64) >= 0)
                {
                    srcW = (int)(size64 >> 32);
                    srcH = (int)(size64 & 0xFFFFFFFF);
                }
                var kStride = MediaFoundationInterop.MF_MT_DEFAULT_STRIDE;
                if (actualType.GetUINT32(ref kStride, out uint strideU) >= 0)
                    stride = unchecked((int)strideU);
                else
                    stride = srcW * 4;

                var kRate = MediaFoundationInterop.MF_MT_FRAME_RATE;
                if (actualType.GetUINT64(ref kRate, out ulong rate64) >= 0)
                {
                    fpsNum = Math.Max(1, (int)(rate64 >> 32));
                    fpsDen = Math.Max(1, (int)(rate64 & 0xFFFFFFFF));
                }
            }
            finally { Marshal.ReleaseComObject(actualType); }

            if (srcW <= 0 || srcH <= 0 || srcW > 4096 || srcH > 4096)
                return null;

            double fps = Math.Clamp(fpsNum / (double)fpsDen, 10, 60);
            int defaultDelayMs = Math.Clamp((int)Math.Round(1000.0 / fps), 20, 120);

            double scale = Math.Min(1.0, maxDimension / (double)Math.Max(srcW, srcH));
            int dstW = Math.Max(1, (int)Math.Round(srcW * scale));
            int dstH = Math.Max(1, (int)Math.Round(srcH * scale));

            var frames = new List<DecodedFrame>();
            long prevTimestampHns = -1;
            int absStride = Math.Abs(stride);
            bool bottomUp = stride < 0;
            bool detectedNonZeroAlpha = false;

            while (frames.Count < maxFrames)
            {
                if (reader.ReadSample(MediaFoundationInterop.MF_SOURCE_READER_FIRST_VIDEO_STREAM, 0, out _, out uint flags, out long tsHns, out var sample) < 0)
                    break;

                if (sample is not null)
                {
                    try
                    {
                        if (sample.ConvertToContiguousBuffer(out var buf) >= 0)
                        {
                            try
                            {
                                if (buf.Lock(out var ptr, out _, out uint curLen) >= 0)
                                {
                                    try
                                    {
                                        if (curLen >= absStride * srcH)
                                        {
                                            var dst = DownscaleFrameBgra32(ptr, srcW, srcH, absStride, bottomUp, dstW, dstH, ref detectedNonZeroAlpha);
                                            int delay = defaultDelayMs;
                                            if (prevTimestampHns >= 0 && tsHns > prevTimestampHns)
                                            {
                                                int dt = (int)((tsHns - prevTimestampHns) / 10_000);
                                                if (dt is >= 16 and <= 400) delay = dt;
                                            }
                                            prevTimestampHns = tsHns;
                                            frames.Add(new DecodedFrame(dst, delay));
                                        }
                                    }
                                    finally { buf.Unlock(); }
                                }
                            }
                            finally { Marshal.ReleaseComObject(buf); }
                        }
                    }
                    finally { Marshal.ReleaseComObject(sample); }
                }

                if ((flags & MediaFoundationInterop.MF_SOURCE_READERF_ENDOFSTREAM) != 0)
                    break;
            }

            if (frames.Count == 0)
                return null;

            bool finalHasAlpha = useAlpha && detectedNonZeroAlpha;
            return new DecodedAnimation(dstW, dstH, finalHasAlpha, frames);
        }
        catch
        {
            return null;
        }
        finally
        {
            if (reader is not null) try { Marshal.ReleaseComObject(reader); } catch { }
            if (attrs is not null) try { Marshal.ReleaseComObject(attrs); } catch { }
        }
    }

    private static bool TryConfigureVideoSubtype(MediaFoundationInterop.IMFSourceReader reader, Guid subtype)
    {
        if (MediaFoundationInterop.MFCreateMediaType(out var mt) < 0)
            return false;
        try
        {
            var kMaj = MediaFoundationInterop.MF_MT_MAJOR_TYPE;
            var vVid = MediaFoundationInterop.MFMediaType_Video;
            var kSub = MediaFoundationInterop.MF_MT_SUBTYPE;
            mt.SetGUID(ref kMaj, ref vVid);
            mt.SetGUID(ref kSub, ref subtype);
            return reader.SetCurrentMediaType(MediaFoundationInterop.MF_SOURCE_READER_FIRST_VIDEO_STREAM, IntPtr.Zero, mt) >= 0;
        }
        finally
        {
            Marshal.ReleaseComObject(mt);
        }
    }

    private static unsafe byte[] DownscaleFrameBgra32(
        IntPtr srcPtr,
        int srcW,
        int srcH,
        int absStride,
        bool bottomUp,
        int dstW,
        int dstH,
        ref bool anyNonZeroAlpha)
    {
        var raw = new byte[absStride * srcH];
        Marshal.Copy(srcPtr, raw, 0, raw.Length);
        var dst = new byte[dstW * dstH * 4];

        for (int dy = 0; dy < dstH; dy++)
        {
            int sy = dy * srcH / dstH;
            if (bottomUp) sy = srcH - 1 - sy;
            int sRow = sy * absStride;
            int dRow = dy * dstW * 4;

            for (int dx = 0; dx < dstW; dx++)
            {
                int sx = dx * srcW / dstW;
                int si = sRow + sx * 4;
                int di = dRow + dx * 4;
                byte b = raw[si + 0];
                byte g = raw[si + 1];
                byte r = raw[si + 2];
                byte a = raw[si + 3];
                if (a != 0) anyNonZeroAlpha = true;
                dst[di + 0] = b;
                dst[di + 1] = g;
                dst[di + 2] = r;
                dst[di + 3] = a;
            }
        }
        return dst;
    }
}
