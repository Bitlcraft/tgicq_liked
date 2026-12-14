using System.Collections.Concurrent;
using System.Globalization;
using System.IO;
using System.IO.Compression;
using System.Text;
using System.Text.RegularExpressions;
using System.Windows;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using System.Xml.Linq;
using MediaColor = System.Windows.Media.Color;
using MediaBrush = System.Windows.Media.Brush;
using MediaPen = System.Windows.Media.Pen;

namespace ICQ6Telegram.BoxelyRuntime;

public sealed record BoxelySlice(int Top, int Right, int Bottom, int Left);

public sealed record BoxelyImageBrush(
    string Id,
    string FilePath,
    BoxelySlice Slice,
    string Repeat
);

public sealed record BoxelyWindowSpec(
    string Id,
    double Width,
    double Height,
    double MinWidth,
    double MinHeight,
    double TopBarHeight,
    double IconLeft,
    double IconTop,
    double TitleLeft,
    double TitleTop
);

/// <summary>
/// Native C# WPF interpreter for ICQ 6 Boxely (.box, .style.box, .dtd, and LoginDlg/sign-in.swf).
/// Reads localization entities, window specs, 9-slice brushes, bitmaps (with halo-matte alpha lifting),
/// and compiles vector frames from sign-in.swf directly to frozen WPF DrawingGroups.
/// </summary>
public sealed partial class BoxelyEngine
{
    public string FrontendDir { get; }
    public IReadOnlyDictionary<string, string> Strings => _strings;
    public IReadOnlyDictionary<string, string> Bitmaps => _bitmaps;
    public IReadOnlyDictionary<string, MediaColor> SolidBrushes => _solidBrushes;
    public IReadOnlyDictionary<string, BoxelyImageBrush> ImageBrushes => _imageBrushes;
    public IReadOnlyDictionary<string, BoxelyWindowSpec> WindowSpecs => _windowSpecs;

    private readonly Dictionary<string, string> _strings = new(StringComparer.OrdinalIgnoreCase);
    private readonly Dictionary<string, string> _bitmaps = new(StringComparer.OrdinalIgnoreCase);
    private readonly Dictionary<string, MediaColor> _solidBrushes = new(StringComparer.OrdinalIgnoreCase);
    private readonly Dictionary<string, BoxelyImageBrush> _imageBrushes = new(StringComparer.OrdinalIgnoreCase);
    private readonly Dictionary<string, BoxelyWindowSpec> _windowSpecs = new(StringComparer.OrdinalIgnoreCase);

    private readonly ConcurrentDictionary<string, BitmapSource?> _bitmapCache = new(StringComparer.OrdinalIgnoreCase);
    private readonly ConcurrentDictionary<string, BitmapSource?> _matteTopCache = new(StringComparer.OrdinalIgnoreCase);
    private readonly ConcurrentDictionary<string, BitmapSource?> _matteBotCache = new(StringComparer.OrdinalIgnoreCase);
    private byte[]? _decompressedSwfBytes;

    public BoxelyEngine(string frontendDir)
    {
        FrontendDir = frontendDir;
        LoadDtdStrings();
        ParseStyleBoxFiles();
        ParseWindowSpecs();
    }

    public string T(string key, string fallback = "") =>
        _strings.TryGetValue(key, out var val) && !string.IsNullOrWhiteSpace(val) ? val : fallback;

    public string ResolveImagePath(string relativeOrId)
    {
        if (string.IsNullOrWhiteSpace(relativeOrId))
            return "";
        if (_bitmaps.TryGetValue(relativeOrId, out var byId))
            return byId;
        if (_imageBrushes.TryGetValue(relativeOrId, out var brush))
            return brush.FilePath;

        var direct = Path.Combine(FrontendDir, "icqApp", "theme", "IMAGES", relativeOrId.Replace('/', Path.DirectorySeparatorChar));
        if (File.Exists(direct))
            return direct;

        var relRoot = Path.Combine(FrontendDir, relativeOrId.Replace('/', Path.DirectorySeparatorChar));
        return File.Exists(relRoot) ? relRoot : direct;
    }

    public BitmapSource? GetBitmap(string idOrRelPath)
    {
        var path = File.Exists(idOrRelPath) ? idOrRelPath : ResolveImagePath(idOrRelPath);
        if (string.IsNullOrEmpty(path) || !File.Exists(path))
            return null;

        return _bitmapCache.GetOrAdd(path, LoadFrozenBitmap);
    }

    public BitmapSource? GetChromeBitmap(string idOrRelPath, bool isTopChunk, bool isBottomChunk)
    {
        var path = File.Exists(idOrRelPath) ? idOrRelPath : ResolveImagePath(idOrRelPath);
        if (string.IsNullOrEmpty(path) || !File.Exists(path))
            return null;

        if (!isTopChunk && !isBottomChunk)
            return GetBitmap(path);

        var cache = isTopChunk && !isBottomChunk ? _matteTopCache : _matteBotCache;
        return cache.GetOrAdd(path, p =>
        {
            var raw = LoadFrozenBitmap(p);
            return raw is null ? null : StripOuterShadowMatte(raw, isTopChunk, isBottomChunk);
        });
    }

    public BoxelyImageBrush? GetImageBrush(string id) =>
        _imageBrushes.GetValueOrDefault(id);

    public MediaColor GetColor(string idOrHex, MediaColor fallback)
    {
        if (_solidBrushes.TryGetValue(idOrHex, out var c))
            return c;
        return TryParseBoxelyColor(idOrHex, out var parsed) ? parsed : fallback;
    }

    public DrawingGroup RenderSwfFlowerFrame(string state, int frameOffset = 0)
    {
        try
        {
            var raw = EnsureDecompressedSwf();
            if (raw is null)
                return BuildFallbackFlower();
            return SwfVectorRenderer.RenderFrameDrawing(raw, state, frameOffset);
        }
        catch
        {
            return BuildFallbackFlower();
        }
    }

    private byte[]? EnsureDecompressedSwf()
    {
        if (_decompressedSwfBytes is not null)
            return _decompressedSwfBytes;

        var swfPath = Path.Combine(FrontendDir, "icqApp", "theme", "IMAGES", "LoginDlg", "sign-in.swf");
        if (!File.Exists(swfPath))
            return null;

        var fileBytes = File.ReadAllBytes(swfPath);
        if (fileBytes.Length < 12)
            return null;

        if (fileBytes[0] == (byte)'C' && fileBytes[1] == (byte)'W' && fileBytes[2] == (byte)'S')
        {
            using var ms = new MemoryStream(fileBytes, 8, fileBytes.Length - 8);
            using var z = new ZLibStream(ms, CompressionMode.Decompress);
            using var outMs = new MemoryStream();
            z.CopyTo(outMs);
            _decompressedSwfBytes = outMs.ToArray();
        }
        else if (fileBytes[0] == (byte)'F' && fileBytes[1] == (byte)'W' && fileBytes[2] == (byte)'S')
        {
            _decompressedSwfBytes = fileBytes[8..];
        }
        return _decompressedSwfBytes;
    }

    private static DrawingGroup BuildFallbackFlower()
    {
        var dg = new DrawingGroup();
        using var dc = dg.Open();
        dc.DrawEllipse(new SolidColorBrush(MediaColor.FromRgb(104, 198, 56)), null, new System.Windows.Point(60, 80), 34, 34);
        dg.Freeze();
        return dg;
    }

    private static BitmapSource? LoadFrozenBitmap(string path)
    {
        try
        {
            using var fs = new FileStream(path, FileMode.Open, FileAccess.Read, FileShare.ReadWrite);
            var decoder = BitmapDecoder.Create(fs, BitmapCreateOptions.PreservePixelFormat, BitmapCacheOption.OnLoad);
            if (decoder.Frames.Count == 0)
                return null;
            var frame = decoder.Frames[0];
            var conv = new FormatConvertedBitmap(frame, PixelFormats.Bgra32, null, 0);
            conv.Freeze();
            return conv;
        }
        catch
        {
            return null;
        }
    }

    /// <summary>
    /// Converts ICQ 6's outer #EAFFEE chroma halo outside the #1579AA blue outline into true
    /// soft alpha shadow while leaving the entire #ECFEF2 interior and seam pixels 100% opaque.
    /// </summary>
    private static BitmapSource StripOuterShadowMatte(BitmapSource src, bool isTopChunk, bool isBottomChunk)
    {
        int w = src.PixelWidth;
        int h = src.PixelHeight;
        int stride = w * 4;
        var px = new byte[stride * h];
        src.CopyPixels(px, stride, 0);

        bool HasAnyTransparentAlpha()
        {
            // Check corner pixel (0,0) - if already alpha=0 (e.g. summary-top.png), keep native alpha!
            return px[3] < 250;
        }
        if (HasAnyTransparentAlpha())
            return src;

        bool IsBorderPixel(byte r, byte g, byte b) =>
            b >= 130 && r <= 135 && (b - r) >= 28;

        void ProcessPixelToShadow(int idx)
        {
            byte b = px[idx + 0];
            byte g = px[idx + 1];
            byte r = px[idx + 2];

            // Pure #EAFFEE background matte
            if (r >= 224 && g >= 244 && b >= 228)
            {
                px[idx + 0] = 0;
                px[idx + 1] = 0;
                px[idx + 2] = 0;
                px[idx + 3] = 0;
                return;
            }

            // Transition halo between #EAFFEE and #1579AA border
            double strength = Math.Clamp((226.0 - r) / (226.0 - 95.0), 0.0, 1.0);
            byte a = (byte)Math.Round(strength * 155.0);
            px[idx + 0] = 175;
            px[idx + 1] = 135;
            px[idx + 2] = 45;
            px[idx + 3] = a;
        }

        var outside = new bool[w * h];

        // Scan inward horizontally from left and right edges, stopping right at the blue frame border
        for (int y = 0; y < h; y++)
        {
            int maxLeft = Math.Min(w / 2, 18);
            for (int x = 0; x < maxLeft; x++)
            {
                int idx = y * stride + x * 4;
                if (IsBorderPixel(px[idx + 2], px[idx + 1], px[idx]))
                    break;
                // Safety: stop at inner fill (#ECFEF2 or solid green wave) if past normal 8px border offset
                if (x >= 8 && px[idx + 2] > 232 && px[idx + 1] > 250 && px[idx] > 238)
                    break;
                outside[y * w + x] = true;
            }

            int maxRight = Math.Max(w / 2, w - 18);
            for (int x = w - 1; x >= maxRight; x--)
            {
                int idx = y * stride + x * 4;
                if (IsBorderPixel(px[idx + 2], px[idx + 1], px[idx]))
                    break;
                if (w - 1 - x >= 8 && px[idx + 2] > 232 && px[idx + 1] > 250 && px[idx] > 238)
                    break;
                outside[y * w + x] = true;
            }
        }

        if (isTopChunk)
        {
            int maxTop = Math.Min(h / 2, 14);
            for (int x = 0; x < w; x++)
            {
                for (int y = 0; y < maxTop; y++)
                {
                    int idx = y * stride + x * 4;
                    if (IsBorderPixel(px[idx + 2], px[idx + 1], px[idx]))
                        break;
                    outside[y * w + x] = true;
                }
            }
        }

        if (isBottomChunk)
        {
            int minBot = Math.Max(h / 2, h - 14);
            for (int x = 0; x < w; x++)
            {
                for (int y = h - 1; y >= minBot; y--)
                {
                    int idx = y * stride + x * 4;
                    if (IsBorderPixel(px[idx + 2], px[idx + 1], px[idx]))
                        break;
                    outside[y * w + x] = true;
                }
            }
        }

        for (int p = 0; p < outside.Length; p++)
        {
            if (outside[p])
                ProcessPixelToShadow(p * 4);
        }

        var outBmp = BitmapSource.Create(w, h, 96, 96, PixelFormats.Bgra32, null, px, stride);
        outBmp.Freeze();
        return outBmp;
    }

    private void LoadDtdStrings()
    {
        var resDir = Path.Combine(FrontendDir, "icqApp", "resources");
        if (!Directory.Exists(resDir))
            return;

        foreach (var lang in new[] { "en-US", "ru-RU" })
        {
            var langDir = Path.Combine(resDir, lang);
            if (!Directory.Exists(langDir))
                continue;

            foreach (var dtd in Directory.EnumerateFiles(langDir, "*.dtd").OrderBy(p => p))
            {
                try
                {
                    var text = File.ReadAllText(dtd, Encoding.UTF8);
                    foreach (Match m in EntityRegex().Matches(text))
                    {
                        var key = m.Groups[1].Value.Trim();
                        var val = DecodeEntityValue(m.Groups[2].Value);
                        _strings[key] = val;
                    }
                }
                catch
                {
                }
            }
        }
    }

    private static string DecodeEntityValue(string raw) =>
        raw.Replace("&#37;", "%")
           .Replace("&quot;", "\"")
           .Replace("&apos;", "'")
           .Replace("&lt;", "<")
           .Replace("&gt;", ">")
           .Replace("&amp;", "&")
           .Trim();

    private void ParseStyleBoxFiles()
    {
        var themeDir = Path.Combine(FrontendDir, "icqApp", "theme");
        if (!Directory.Exists(themeDir))
            return;

        string[] orderedFiles =
        [
            "MUITOOLKIT/mainBrushStyles.box",
            "MUITOOLKIT/mainBaseStyles.box",
            "MUITOOLKIT/coreStyles.box",
            "MUITOOLKIT/windowGadgetStyles.box",
            "MUIUtils/ToolkitEx.style.box",
            "MUICore/MainDlg.style.box",
            "MUICore/MainDlgPanelLogin.style.box",
            "MUICore/MainDlgPanelOwner.style.box",
            "MUICore/ContactList/CL.style.box",
            "MUIMessage/MsgSessionDlg.style.box",
            "MUIMessage/CommToolbar.style.box",
            "MUIMessage/AvSessionPanel.style.box",
            "MUICore/ToasterDlg.style.box",
        ];

        foreach (var rel in orderedFiles)
        {
            var full = Path.Combine(themeDir, rel.Replace('/', Path.DirectorySeparatorChar));
            if (File.Exists(full))
                ParseSingleStyleBox(full);
        }
    }

    private void ParseSingleStyleBox(string filePath)
    {
        try
        {
            var doc = ParseSanitizedBoxXml(filePath);
            if (doc?.Root is null)
                return;

            foreach (var el in doc.Root.Elements())
            {
                var tag = el.Name.LocalName;
                var id = el.Attribute("id")?.Value?.Trim();
                if (string.IsNullOrEmpty(id))
                    continue;

                if (tag == "bitmap")
                {
                    var resolved = ResolveBoxelyDiskPath(el.Attribute("src")?.Value, filePath);
                    if (!string.IsNullOrEmpty(resolved))
                        _bitmaps[id] = resolved;
                }
                else if (tag == "solidBrush")
                {
                    if (TryParseBoxelyColor(el.Attribute("fill")?.Value, out var col))
                        _solidBrushes[id] = col;
                }
                else if (tag == "imageBrush")
                {
                    var resolved = ResolveBoxelyDiskPath(el.Attribute("fill")?.Value, filePath);
                    if (string.IsNullOrEmpty(resolved))
                        continue;
                    var slice = ParseFillSlice(el.Attribute("fillSlice")?.Value);
                    var repeat = el.Attribute("fillRepeat")?.Value?.ToLowerInvariant() ?? "both";
                    _imageBrushes[id] = new BoxelyImageBrush(id, resolved, slice, repeat);
                }
            }
        }
        catch
        {
        }
    }

    private void ParseWindowSpecs()
    {
        // Read window layout attributes straight from content & style .box definitions
        ReadWindowSpec("MainDlg",
            "icqApp/content/MUICore/MainDlg.box",
            "icqApp/theme/MUICore/MainDlg.style.box",
            new BoxelyWindowSpec("MainDlg", 268, 560, 210, 515, 55, 16, 12, 54, 18));

        ReadWindowSpec("MsgSessionDlg",
            "icqApp/content/MUIMessage/MsgSessionDlg.box",
            "icqApp/theme/MUIMessage/MsgSessionDlg.style.box",
            new BoxelyWindowSpec("MsgSessionDlg", 640, 580, 532, 555, 50, 15, 10, 55, 18));

        ReadWindowSpec("ToasterDlg",
            "icqApp/content/MUICore/ToasterDlg.box",
            "icqApp/theme/MUICore/ToasterDlg.style.box",
            new BoxelyWindowSpec("ToasterDlg", 228, 114, 228, 114, 31, 18, 8, 38, 8));

        ReadWindowSpec("AvSessionDlg",
            "icqApp/content/MUIMessage/AvSessionDlg.box",
            "icqApp/theme/MUIMessage/AvSessionPanel.style.box",
            new BoxelyWindowSpec("AvSessionDlg", 380, 390, 320, 320, 50, 15, 10, 55, 18));
    }

    private void ReadWindowSpec(string specId, string contentRel, string styleRel, BoxelyWindowSpec defaults)
    {
        double w = defaults.Width, h = defaults.Height, mw = defaults.MinWidth, mh = defaults.MinHeight;
        double topH = defaults.TopBarHeight, iconL = defaults.IconLeft, iconT = defaults.IconTop, titleL = defaults.TitleLeft, titleT = defaults.TitleTop;

        try
        {
            var cPath = Path.Combine(FrontendDir, contentRel.Replace('/', Path.DirectorySeparatorChar));
            var cDoc = File.Exists(cPath) ? ParseSanitizedBoxXml(cPath) : null;
            if (cDoc?.Root is { } root)
            {
                w = Math.Max(w, ParseDoubleAttr(root, "Width", w));
                h = Math.Max(h, ParseDoubleAttr(root, "Height", h));
                mw = ParseDoubleAttr(root, "minWidth", mw);
                mh = ParseDoubleAttr(root, "minHeight", mh);
            }

            var sPath = Path.Combine(FrontendDir, styleRel.Replace('/', Path.DirectorySeparatorChar));
            var sDoc = File.Exists(sPath) ? ParseSanitizedBoxXml(sPath) : null;
            if (sDoc?.Root is not null)
            {
                foreach (var st in sDoc.Root.Elements().Where(e => e.Name.LocalName == "style"))
                {
                    var sid = st.Attribute("id")?.Value ?? "";
                    if (sid.Contains("Window", StringComparison.OrdinalIgnoreCase) || sid.Contains("MainDlg", StringComparison.OrdinalIgnoreCase) || sid.Contains("Toaster", StringComparison.OrdinalIgnoreCase))
                    {
                        foreach (var part in st.Elements().Where(p => p.Name.LocalName == "part"))
                        {
                            var pn = part.Attribute("name")?.Value ?? "";
                            if (pn == "titleGroup" && ParseDoubleAttr(part, "height", 0) is > 10 and var tgH)
                                topH = tgH;
                            else if (pn == "windowBar" && ParseDoubleAttr(part, "height", 0) is > 10 and var wbH)
                                topH = wbH;
                            else if (pn == "titleBarIconBox")
                            {
                                iconL = ParseDoubleAttr(part, "left", iconL);
                                iconT = ParseDoubleAttr(part, "top", iconT);
                            }
                            else if (pn == "titleBarLabel")
                            {
                                titleL = ParseDoubleAttr(part, "left", titleL);
                                titleT = ParseDoubleAttr(part, "top", titleT);
                            }
                        }
                    }
                }
            }
        }
        catch
        {
        }

        _windowSpecs[specId] = new BoxelyWindowSpec(specId, w, h, mw, mh, topH, iconL, iconT, titleL, titleT);
    }

    private static double ParseDoubleAttr(XElement el, string localName, double fallback)
    {
        foreach (var attr in el.Attributes())
        {
            if (attr.Name.LocalName.Equals(localName, StringComparison.OrdinalIgnoreCase))
            {
                var clean = attr.Value.Replace("px", "", StringComparison.OrdinalIgnoreCase).Trim();
                if (double.TryParse(clean, NumberStyles.Float, CultureInfo.InvariantCulture, out var val))
                    return val;
            }
        }
        return fallback;
    }

    private static XDocument? ParseSanitizedBoxXml(string filePath)
    {
        var raw = File.ReadAllText(filePath, Encoding.UTF8);
        raw = XmlPiOrDoctypeRegex().Replace(raw, "");
        raw = CBlockCommentRegex().Replace(raw, "");
        raw = Regex.Replace(raw, "&([A-Za-z0-9_.\\-]+);", m =>
        {
            var e = m.Groups[1].Value;
            return e is "amp" or "lt" or "gt" or "quot" or "apos" ? m.Value : $"__{e}__";
        });
        raw = raw.Trim();
        return string.IsNullOrEmpty(raw) ? null : XDocument.Parse(raw);
    }

    private string ResolveBoxelyDiskPath(string? raw, string fromFile)
    {
        if (string.IsNullOrWhiteSpace(raw))
            return "";
        var clean = raw.Trim();
        if (clean.StartsWith("url(#", StringComparison.OrdinalIgnoreCase) && clean.EndsWith(')'))
        {
            var refId = clean[5..^1];
            return _bitmaps.TryGetValue(refId, out var mapped) ? mapped : "";
        }
        if (clean.StartsWith("box://", StringComparison.OrdinalIgnoreCase))
        {
            var rest = clean["box://".Length..].TrimStart('/');
            return ResolveCaseAwareFrontendPath(rest);
        }

        var baseDir = Path.GetDirectoryName(fromFile) ?? FrontendDir;
        var resolvedFull = Path.GetFullPath(Path.Combine(baseDir, clean.Replace('/', Path.DirectorySeparatorChar)));
        if (resolvedFull.StartsWith(FrontendDir, StringComparison.OrdinalIgnoreCase))
        {
            var rel = Path.GetRelativePath(FrontendDir, resolvedFull).Replace('\\', '/');
            return ResolveCaseAwareFrontendPath(rel);
        }
        return File.Exists(resolvedFull) ? resolvedFull : "";
    }

    private string ResolveCaseAwareFrontendPath(string rel)
    {
        var norm = rel.Replace('\\', '/').TrimStart('/');
        if (norm.StartsWith("icqApp/theme/images/", StringComparison.OrdinalIgnoreCase))
            norm = "icqApp/theme/IMAGES/" + norm["icqApp/theme/images/".Length..];
        if (norm.StartsWith("icqApp/theme/IMAGES/common/", StringComparison.Ordinal))
            norm = "icqApp/theme/IMAGES/Common/" + norm["icqApp/theme/IMAGES/common/".Length..];
        if (norm.StartsWith("icqApp/theme/IMAGES/icqOverwriteElem/", StringComparison.OrdinalIgnoreCase))
            norm = "icqApp/theme/IMAGES/Common/IcqOverWriteElem/" + norm["icqApp/theme/IMAGES/icqOverwriteElem/".Length..];

        var candidate = Path.Combine(FrontendDir, norm.Replace('/', Path.DirectorySeparatorChar));
        return candidate;
    }

    private static BoxelySlice ParseFillSlice(string? raw)
    {
        if (string.IsNullOrWhiteSpace(raw))
            return new(0, 0, 0, 0);
        var parts = raw.Split([' ', '\t', ','], StringSplitOptions.RemoveEmptyEntries)
            .Select(p => int.TryParse(p, NumberStyles.Integer, CultureInfo.InvariantCulture, out var n) ? n : 0)
            .ToArray();
        return parts.Length switch
        {
            1 => new(Math.Max(0, parts[0]), Math.Max(0, parts[0]), Math.Max(0, parts[0]), Math.Max(0, parts[0])),
            2 => parts[1] < 0
                    ? new(0, Math.Max(0, parts[0]), 0, Math.Max(0, parts[0]))
                    : new(Math.Max(0, parts[1]), Math.Max(0, parts[0]), Math.Max(0, parts[1]), Math.Max(0, parts[0])),
            4 => new(Math.Max(0, parts[0]), Math.Max(0, parts[1]), Math.Max(0, parts[2]), Math.Max(0, parts[3])),
            _ => new(0, 0, 0, 0)
        };
    }

    public static bool TryParseBoxelyColor(string? color, out MediaColor parsed)
    {
        parsed = Colors.Transparent;
        if (string.IsNullOrWhiteSpace(color)) return false;
        var c = color.Trim();
        if (c.Equals("none", StringComparison.OrdinalIgnoreCase) || c.Equals("transparent", StringComparison.OrdinalIgnoreCase))
        {
            parsed = Colors.Transparent;
            return true;
        }
        try
        {
            if (c.StartsWith('#') && c.Length == 9)
            {
                byte a = byte.Parse(c.AsSpan(1, 2), NumberStyles.HexNumber, CultureInfo.InvariantCulture);
                byte r = byte.Parse(c.AsSpan(3, 2), NumberStyles.HexNumber, CultureInfo.InvariantCulture);
                byte g = byte.Parse(c.AsSpan(5, 2), NumberStyles.HexNumber, CultureInfo.InvariantCulture);
                byte b = byte.Parse(c.AsSpan(7, 2), NumberStyles.HexNumber, CultureInfo.InvariantCulture);
                parsed = MediaColor.FromArgb(a, r, g, b);
                return true;
            }
            var obj = System.Windows.Media.ColorConverter.ConvertFromString(c);
            if (obj is MediaColor mc)
            {
                parsed = mc;
                return true;
            }
        }
        catch { }
        return false;
    }

    [GeneratedRegex(@"<!ENTITY\s+([^\s]+)\s+""([^""]*)""\s*>", RegexOptions.Multiline)]
    private static partial Regex EntityRegex();

    [GeneratedRegex(@"<\?[\s\S]*?\?>|<!DOCTYPE[\s\S]*?>", RegexOptions.IgnoreCase)]
    private static partial Regex XmlPiOrDoctypeRegex();

    [GeneratedRegex(@"/\*[\s\S]*?\*/")]
    private static partial Regex CBlockCommentRegex();

    // ---- Pure WPF SWF Vector Shape + Sprite Decoder ----

    private static class SwfVectorRenderer
    {
        private sealed record FillStyle(string Kind, MediaColor Color, int FillType, double[]? Matrix, List<(double Off, MediaColor Col)>? Stops);
        private sealed record LineStyle(double Width, MediaColor Color);
        private sealed record EdgeSeg(double X0, double Y0, double X1, double Y1, double Cx, double Cy, bool Curved);
        private sealed record ShapeDef(List<(FillStyle Fill, Geometry Geom)> Fills, List<(LineStyle Line, Geometry Geom)> Lines);
        private sealed record PlaceItem(int CharId, double[] Mat, double Alpha);

        private sealed class Br(byte[] b, int pos = 0)
        {
            public int Pos = pos;
            private int _buf;
            private int _cnt;
            public void Align() => _cnt = 0;
            public byte U8() { Align(); return b[Pos++]; }
            public ushort U16() { Align(); var v = BitConverter.ToUInt16(b, Pos); Pos += 2; return v; }
            public uint U32() { Align(); var v = BitConverter.ToUInt32(b, Pos); Pos += 4; return v; }
            public void SkipStr0() { Align(); while (Pos < b.Length && b[Pos] != 0) Pos++; if (Pos < b.Length) Pos++; }
            public uint Bits(int n)
            {
                uint res = 0;
                while (n > 0)
                {
                    if (_cnt == 0) { _buf = b[Pos++]; _cnt = 8; }
                    int take = Math.Min(n, _cnt);
                    res = (res << take) | (uint)((_buf >> (_cnt - take)) & ((1 << take) - 1));
                    _cnt -= take;
                    n -= take;
                }
                return res;
            }
            public int SBits(int n)
            {
                int v = (int)Bits(n);
                if (n > 0 && (v & (1 << (n - 1))) != 0)
                    v -= 1 << n;
                return v;
            }
            public void SkipRect()
            {
                Align();
                int nb = (int)Bits(5);
                for (int i = 0; i < 4; i++) _ = SBits(nb);
            }
            public double[] Matrix()
            {
                Align();
                double sx = 1, sy = 1, rx = 0, ry = 0;
                if (Bits(1) == 1) { int nb = (int)Bits(5); sx = SBits(nb) / 65536.0; sy = SBits(nb) / 65536.0; }
                if (Bits(1) == 1) { int nb = (int)Bits(5); rx = SBits(nb) / 65536.0; ry = SBits(nb) / 65536.0; }
                int tnb = (int)Bits(5);
                double tx = SBits(tnb) / 20.0;
                double ty = SBits(tnb) / 20.0;
                return [sx, ry, rx, sy, tx, ty];
            }
            public double ReadCxAlpha(bool withAlpha)
            {
                Align();
                bool hasAdd = Bits(1) == 1;
                bool hasMul = Bits(1) == 1;
                int nb = (int)Bits(4);
                double alphaMul = 1.0;
                if (hasMul)
                {
                    _ = SBits(nb); _ = SBits(nb); _ = SBits(nb);
                    if (withAlpha) alphaMul = SBits(nb) / 256.0;
                }
                if (hasAdd)
                {
                    _ = SBits(nb); _ = SBits(nb); _ = SBits(nb);
                    if (withAlpha) _ = SBits(nb);
                }
                return Math.Clamp(alphaMul, 0.0, 1.0);
            }
        }

        public static DrawingGroup RenderFrameDrawing(byte[] raw, string state, int frameOffset)
        {
            var br = new Br(raw, 0);
            br.SkipRect();
            _ = br.U16();
            _ = br.U16();

            var shapes = new Dictionary<int, ShapeDef>();
            var sprites = new Dictionary<int, List<Dictionary<int, PlaceItem>>>();
            var mainTimeline = new List<Dictionary<int, PlaceItem>>();
            var mainLabels = new Dictionary<string, int>(StringComparer.OrdinalIgnoreCase);
            var dispMain = new Dictionary<int, PlaceItem>();

            while (br.Pos + 2 <= raw.Length)
            {
                int tc = br.U16();
                int tag = tc >> 6;
                int ln = tc & 0x3F;
                if (ln == 0x3F) ln = (int)br.U32();
                int end = br.Pos + ln;

                if (tag is 2 or 22 or 32)
                {
                    int sid = br.U16();
                    br.SkipRect();
                    bool hasA = tag == 32;
                    var (fills, lines) = ParseStyles(br, hasA);
                    shapes[sid] = ParseShapePaths(br, fills, lines, hasA);
                }
                else if (tag == 39)
                {
                    int sid = br.U16();
                    _ = br.U16();
                    sprites[sid] = ReadTimeline(br, end);
                }
                else if (tag == 26) ParsePlaceObject2(br, dispMain);
                else if (tag == 28) dispMain.Remove(br.U16());
                else if (tag == 43)
                {
                    var lblStart = br.Pos;
                    br.SkipStr0();
                    mainLabels[Encoding.Latin1.GetString(raw, lblStart, br.Pos - lblStart - 1)] = mainTimeline.Count;
                }
                else if (tag == 1) mainTimeline.Add(new Dictionary<int, PlaceItem>(dispMain));

                br.Pos = end;
                if (tag == 0) break;
            }

            if (mainTimeline.Count == 0)
                return BuildFallbackFlower();

            int baseIdx = state switch
            {
                "connecting" => mainLabels.TryGetValue("connecting", out var cf) ? Math.Min(mainTimeline.Count - 1, cf + 12) : Math.Min(mainTimeline.Count - 1, 30),
                "active" => mainLabels.TryGetValue("error", out var ef) ? Math.Min(mainTimeline.Count - 1, ef) : Math.Min(mainTimeline.Count - 1, 80),
                _ => 0
            };

            var root = new DrawingGroup();
            var frame = mainTimeline[baseIdx];
            foreach (var dep in frame.Keys.OrderBy(k => k))
            {
                var it = frame[dep];
                var child = BuildCharGroup(it.CharId, Math.Abs(frameOffset) % 60 + 20, shapes, sprites);
                if (child.Children.Count == 0) continue;
                child.Transform = new MatrixTransform(new System.Windows.Media.Matrix(it.Mat[0], it.Mat[1], it.Mat[2], it.Mat[3], it.Mat[4], it.Mat[5]));
                if (it.Alpha < 0.999) child.Opacity = it.Alpha;
                root.Children.Add(child);
            }
            root.Freeze();
            return root;
        }

        private static DrawingGroup BuildCharGroup(
            int cid,
            int fidx,
            Dictionary<int, ShapeDef> shapes,
            Dictionary<int, List<Dictionary<int, PlaceItem>>> sprites)
        {
            var group = new DrawingGroup();
            if (shapes.TryGetValue(cid, out var sh))
            {
                foreach (var (fill, geom) in sh.Fills)
                {
                    MediaBrush? brush = null;
                    if (fill.Kind == "solid")
                    {
                        brush = new SolidColorBrush(fill.Color);
                    }
                    else if (fill.Kind == "grad" && fill.Matrix is { } m && fill.Stops is { } stops)
                    {
                        var col = new GradientStopCollection(stops.Select(s => new GradientStop(s.Col, s.Off)));
                        if (fill.FillType is 0x12 or 0x13)
                        {
                            var rb = new RadialGradientBrush(col)
                            {
                                MappingMode = BrushMappingMode.Absolute,
                                Center = new System.Windows.Point(0, 0),
                                GradientOrigin = new System.Windows.Point(0, 0),
                                RadiusX = 819.2,
                                RadiusY = 819.2,
                                Transform = new MatrixTransform(new System.Windows.Media.Matrix(m[0], m[1], m[2], m[3], m[4], m[5]))
                            };
                            brush = rb;
                        }
                        else
                        {
                            var lb = new LinearGradientBrush(col)
                            {
                                MappingMode = BrushMappingMode.Absolute,
                                StartPoint = new System.Windows.Point(-819.2, 0),
                                EndPoint = new System.Windows.Point(819.2, 0),
                                Transform = new MatrixTransform(new System.Windows.Media.Matrix(m[0], m[1], m[2], m[3], m[4], m[5]))
                            };
                            brush = lb;
                        }
                    }
                    if (brush is not null)
                    {
                        brush.Freeze();
                        group.Children.Add(new GeometryDrawing(brush, null, geom));
                    }
                }
                foreach (var (ln, geom) in sh.Lines)
                {
                    var br = new SolidColorBrush(ln.Color);
                    br.Freeze();
                    var pen = new MediaPen(br, Math.Max(0.6, ln.Width))
                    {
                        StartLineCap = PenLineCap.Round,
                        EndLineCap = PenLineCap.Round,
                        LineJoin = PenLineJoin.Round
                    };
                    pen.Freeze();
                    group.Children.Add(new GeometryDrawing(null, pen, geom));
                }
                return group;
            }

            if (sprites.TryGetValue(cid, out var tl) && tl.Count > 0)
            {
                var fr = tl[fidx % tl.Count];
                foreach (var dep in fr.Keys.OrderBy(k => k))
                {
                    var it = fr[dep];
                    if (it.Alpha <= 0.02) continue;
                    var inner = BuildCharGroup(it.CharId, fidx, shapes, sprites);
                    if (inner.Children.Count == 0) continue;
                    inner.Transform = new MatrixTransform(new System.Windows.Media.Matrix(it.Mat[0], it.Mat[1], it.Mat[2], it.Mat[3], it.Mat[4], it.Mat[5]));
                    if (it.Alpha < 0.999) inner.Opacity = it.Alpha;
                    group.Children.Add(inner);
                }
            }
            return group;
        }

        private static List<Dictionary<int, PlaceItem>> ReadTimeline(Br br, int endPos)
        {
            var frames = new List<Dictionary<int, PlaceItem>>();
            var disp = new Dictionary<int, PlaceItem>();
            while (br.Pos < endPos)
            {
                int tc = br.U16();
                int tag = tc >> 6;
                int ln = tc & 0x3F;
                if (ln == 0x3F) ln = (int)br.U32();
                int nxt = br.Pos + ln;
                if (tag == 26) ParsePlaceObject2(br, disp);
                else if (tag == 28) disp.Remove(br.U16());
                else if (tag == 1) frames.Add(new Dictionary<int, PlaceItem>(disp));
                else if (tag == 0) break;
                br.Pos = nxt;
            }
            return frames;
        }

        private static void ParsePlaceObject2(Br br, Dictionary<int, PlaceItem> disp)
        {
            byte fl = br.U8();
            int depth = br.U16();
            disp.TryGetValue(depth, out var prev);
            int cid = (fl & 2) != 0 ? br.U16() : (prev?.CharId ?? 0);
            double[] mat = (fl & 4) != 0 ? br.Matrix() : (prev?.Mat ?? [1, 0, 0, 1, 0, 0]);
            double alpha = (fl & 8) != 0 ? br.ReadCxAlpha(true) : (prev?.Alpha ?? 1.0);
            if ((fl & 16) != 0) _ = br.U16();
            if ((fl & 32) != 0) br.SkipStr0();
            if ((fl & 64) != 0) _ = br.U16();
            disp[depth] = new PlaceItem(cid, mat, alpha);
        }

        private static (List<FillStyle?> Fills, List<LineStyle?> Lines) ParseStyles(Br br, bool hasAlpha)
        {
            int cnt = br.U8();
            if (cnt == 0xFF) cnt = br.U16();
            var fills = new List<FillStyle?> { null };
            for (int i = 0; i < cnt; i++)
            {
                byte ft = br.U8();
                if (ft == 0x00)
                {
                    byte r = br.U8(), g = br.U8(), b = br.U8();
                    byte a = hasAlpha ? br.U8() : (byte)255;
                    fills.Add(new FillStyle("solid", MediaColor.FromArgb(a, r, g, b), 0, null, null));
                }
                else if (ft is 0x10 or 0x12 or 0x13)
                {
                    var m = br.Matrix();
                    br.Align();
                    int n = br.U8() & 0x0F;
                    var stops = new List<(double, MediaColor)>(n);
                    for (int s = 0; s < n; s++)
                    {
                        byte off = br.U8(), r = br.U8(), g = br.U8(), b = br.U8();
                        byte a = hasAlpha ? br.U8() : (byte)255;
                        stops.Add((off / 255.0, MediaColor.FromArgb(a, r, g, b)));
                    }
                    if (ft == 0x13) _ = br.U16();
                    fills.Add(new FillStyle("grad", Colors.Transparent, ft, m, stops));
                }
                else if (ft is 0x40 or 0x41 or 0x42 or 0x43)
                {
                    _ = br.U16();
                    _ = br.Matrix();
                    fills.Add(new FillStyle("solid", MediaColor.FromRgb(0x57, 0xd0, 0x47), 0, null, null));
                }
            }
            int lcnt = br.U8();
            if (lcnt == 0xFF) lcnt = br.U16();
            var lines = new List<LineStyle?> { null };
            for (int i = 0; i < lcnt; i++)
            {
                ushort w = br.U16();
                byte r = br.U8(), g = br.U8(), b = br.U8();
                byte a = hasAlpha ? br.U8() : (byte)255;
                lines.Add(new LineStyle(w / 20.0, MediaColor.FromArgb(a, r, g, b)));
            }
            return (fills, lines);
        }

        private static ShapeDef ParseShapePaths(Br br, List<FillStyle?> fills, List<LineStyle?> lines, bool hasAlpha)
        {
            br.Align();
            int nf = (int)br.Bits(4), nl = (int)br.Bits(4);
            double x = 0, y = 0;
            int f0 = 0, f1 = 0, ls = 0;
            var fillEdges = new Dictionary<int, List<EdgeSeg>>();
            var lineEdges = new Dictionary<int, List<EdgeSeg>>();

            while (true)
            {
                uint isEdge = br.Bits(1);
                if (isEdge == 0)
                {
                    uint flags = br.Bits(5);
                    if (flags == 0) break;
                    if ((flags & 1) != 0)
                    {
                        int nb = (int)br.Bits(5);
                        x = br.SBits(nb) / 20.0;
                        y = br.SBits(nb) / 20.0;
                    }
                    if ((flags & 2) != 0) f0 = (int)br.Bits(nf);
                    if ((flags & 4) != 0) f1 = (int)br.Bits(nf);
                    if ((flags & 8) != 0) ls = (int)br.Bits(nl);
                    if ((flags & 16) != 0)
                    {
                        (fills, lines) = ParseStyles(br, hasAlpha);
                        br.Align();
                        nf = (int)br.Bits(4);
                        nl = (int)br.Bits(4);
                    }
                }
                else
                {
                    bool straight = br.Bits(1) == 1;
                    int nb = (int)br.Bits(4) + 2;
                    double x0 = x, y0 = y;
                    EdgeSeg seg;
                    if (straight)
                    {
                        double dx = 0, dy = 0;
                        if (br.Bits(1) == 1) { dx = br.SBits(nb) / 20.0; dy = br.SBits(nb) / 20.0; }
                        else
                        {
                            bool vert = br.Bits(1) == 1;
                            if (vert) dy = br.SBits(nb) / 20.0; else dx = br.SBits(nb) / 20.0;
                        }
                        x += dx; y += dy;
                        seg = new EdgeSeg(x0, y0, x, y, 0, 0, false);
                    }
                    else
                    {
                        double cx = x + br.SBits(nb) / 20.0;
                        double cy = y + br.SBits(nb) / 20.0;
                        x = cx + br.SBits(nb) / 20.0;
                        y = cy + br.SBits(nb) / 20.0;
                        seg = new EdgeSeg(x0, y0, x, y, cx, cy, true);
                    }

                    if (f1 > 0) (fillEdges.TryGetValue(f1, out var l1) ? l1 : (fillEdges[f1] = [])).Add(seg);
                    if (f0 > 0) (fillEdges.TryGetValue(f0, out var l0) ? l0 : (fillEdges[f0] = [])).Add(new EdgeSeg(seg.X1, seg.Y1, seg.X0, seg.Y0, seg.Cx, seg.Cy, seg.Curved));
                    if (ls > 0) (lineEdges.TryGetValue(ls, out var lL) ? lL : (lineEdges[ls] = [])).Add(seg);
                }
            }

            var outFills = new List<(FillStyle, Geometry)>();
            foreach (var kv in fillEdges)
            {
                if (kv.Key >= fills.Count || fills[kv.Key] is not { } fs) continue;
                var geom = ChainSegmentsToGeometry(kv.Value);
                if (geom is not null) outFills.Add((fs, geom));
            }

            var outLines = new List<(LineStyle, Geometry)>();
            foreach (var kv in lineEdges)
            {
                if (kv.Key >= lines.Count || lines[kv.Key] is not { } ln) continue;
                var sg = new StreamGeometry();
                using (var ctx = sg.Open())
                {
                    foreach (var s in kv.Value)
                    {
                        ctx.BeginFigure(new System.Windows.Point(s.X0, s.Y0), false, false);
                        if (s.Curved)
                            ctx.QuadraticBezierTo(new System.Windows.Point(s.Cx, s.Cy), new System.Windows.Point(s.X1, s.Y1), true, true);
                        else
                            ctx.LineTo(new System.Windows.Point(s.X1, s.Y1), true, true);
                    }
                }
                sg.Freeze();
                outLines.Add((ln, sg));
            }
            return new ShapeDef(outFills, outLines);
        }

        private static Geometry? ChainSegmentsToGeometry(List<EdgeSeg> segs)
        {
            if (segs.Count == 0) return null;
            var adj = new Dictionary<(int, int), List<int>>();
            for (int i = 0; i < segs.Count; i++)
            {
                var k = ((int)Math.Round(segs[i].X0 * 20), (int)Math.Round(segs[i].Y0 * 20));
                if (!adj.TryGetValue(k, out var list)) adj[k] = list = [];
                list.Add(i);
            }
            var used = new bool[segs.Count];
            var sg = new StreamGeometry { FillRule = FillRule.EvenOdd };
            using (var ctx = sg.Open())
            {
                for (int i = 0; i < segs.Count; i++)
                {
                    if (used[i]) continue;
                    var cur = segs[i];
                    used[i] = true;
                    ctx.BeginFigure(new System.Windows.Point(cur.X0, cur.Y0), true, true);
                    while (true)
                    {
                        if (cur.Curved)
                            ctx.QuadraticBezierTo(new System.Windows.Point(cur.Cx, cur.Cy), new System.Windows.Point(cur.X1, cur.Y1), true, true);
                        else
                            ctx.LineTo(new System.Windows.Point(cur.X1, cur.Y1), true, true);

                        var k = ((int)Math.Round(cur.X1 * 20), (int)Math.Round(cur.Y1 * 20));
                        int nxt = -1;
                        if (adj.TryGetValue(k, out var cand))
                        {
                            foreach (var j in cand)
                            {
                                if (!used[j]) { nxt = j; break; }
                            }
                        }
                        if (nxt < 0) break;
                        used[nxt] = true;
                        cur = segs[nxt];
                    }
                }
            }
            sg.Freeze();
            return sg;
        }
    }
}
