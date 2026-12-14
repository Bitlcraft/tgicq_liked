using System.IO;
using System.IO.Compression;
using System.Text.Json;
using System.Windows;
using System.Windows.Media;
using System.Windows.Threading;
using MediaColor = System.Windows.Media.Color;

namespace ICQ6Telegram.BoxelyRuntime;

/// <summary>
/// Upgraded pure native C#/WPF vector Lottie engine for Telegram .tgs stickers and custom emojis.
/// Pre-parses gzipped/JSON Lottie graphs in background and supports Precomps (ty=0), Null/Parent chains,
/// Bezier paths (sh), Ellipses (el), Rects (rc), Polystars/Polygons (sr), TrimPaths (tm), Repeaters (rp),
/// Solid & Linear/Radial Gradient Fills/Strokes (fl/st/gf/gs), and cubic Bezier keyframe easing.
/// </summary>
public sealed class LottieTgsControl : FrameworkElement
{
    private CompiledLottie? _model;
    private double _frame;
    private readonly DispatcherTimer _timer;
    private string _loadedPath = "";
    private int _loadGen;

    public LottieTgsControl()
    {
        Width = 128;
        Height = 128;
        _timer = new DispatcherTimer(DispatcherPriority.Render)
        {
            Interval = TimeSpan.FromMilliseconds(33)
        };
        _timer.Tick += (_, _) =>
        {
            if (_model is null || _model.Op <= _model.Ip) return;
            _frame += _model.Fr / 30.0;
            if (_frame >= _model.Op) _frame = _model.Ip;
            InvalidateVisual();
        };
        Loaded += (_, _) => UpdateTimer();
        Unloaded += (_, _) => _timer.Stop();
        IsVisibleChanged += (_, _) => UpdateTimer();
    }

    public bool HasModel => _model is not null;

    public bool LoadTgsFileSync(string filePath)
    {
        try
        {
            if (!File.Exists(filePath)) return false;
            string jsonText;
            using (var fs = File.OpenRead(filePath))
            {
                int b0 = fs.ReadByte(), b1 = fs.ReadByte();
                fs.Position = 0;
                if (b0 == 0x1F && b1 == 0x8B)
                {
                    using var gz = new GZipStream(fs, CompressionMode.Decompress);
                    using var sr = new StreamReader(gz);
                    jsonText = sr.ReadToEnd();
                }
                else
                {
                    using var sr = new StreamReader(fs);
                    jsonText = sr.ReadToEnd();
                }
            }
            var compiled = LottieCompiler.Compile(jsonText);
            if (compiled is null) return false;
            _loadedPath = filePath;
            _model = compiled;
            _frame = compiled.Ip;
            UpdateTimer();
            InvalidateVisual();
            return true;
        }
        catch
        {
            _model = null;
            return false;
        }
    }

    public bool LoadJsonFile(string jsonPath)
    {
        try
        {
            if (!File.Exists(jsonPath)) return false;
            var json = File.ReadAllText(jsonPath);
            var parsed = LottieCompiler.Compile(json);
            if (parsed is null) return false;
            _loadedPath = jsonPath;
            _model = parsed;
            _frame = parsed.Ip;
            UpdateTimer();
            InvalidateVisual();
            return true;
        }
        catch
        {
            _model = null;
            return false;
        }
    }

    public void LoadTgsOrJsonAsync(string filePath)
    {
        if (string.Equals(_loadedPath, filePath, StringComparison.OrdinalIgnoreCase) && _model is not null)
        {
            UpdateTimer();
            return;
        }
        _loadedPath = filePath;
        int gen = ++_loadGen;
        _ = Task.Run(() =>
        {
            try
            {
                if (!File.Exists(filePath)) return;
                string jsonText;
                using (var fs = File.OpenRead(filePath))
                {
                    int b0 = fs.ReadByte(), b1 = fs.ReadByte();
                    fs.Position = 0;
                    if (b0 == 0x1F && b1 == 0x8B)
                    {
                        using var gz = new GZipStream(fs, CompressionMode.Decompress);
                        using var sr = new StreamReader(gz);
                        jsonText = sr.ReadToEnd();
                    }
                    else
                    {
                        using var sr = new StreamReader(fs);
                        jsonText = sr.ReadToEnd();
                    }
                }
                var compiled = LottieCompiler.Compile(jsonText);
                if (compiled is null) return;
                Dispatcher.BeginInvoke(() =>
                {
                    if (gen != _loadGen) return;
                    _model = compiled;
                    _frame = compiled.Ip;
                    UpdateTimer();
                    InvalidateVisual();
                });
            }
            catch { }
        });
    }

    private void UpdateTimer()
    {
        if (_model is not null && IsLoaded && IsVisible)
        {
            if (!_timer.IsEnabled) _timer.Start();
        }
        else
        {
            _timer.Stop();
        }
    }

    protected override void OnRender(DrawingContext dc)
    {
        base.OnRender(dc);
        if (_model is null || ActualWidth <= 0 || ActualHeight <= 0)
            return;

        double s = Math.Min(ActualWidth / Math.Max(1, _model.Width), ActualHeight / Math.Max(1, _model.Height));
        double ox = (ActualWidth - _model.Width * s) / 2.0;
        double oy = (ActualHeight - _model.Height * s) / 2.0;

        dc.PushTransform(new TranslateTransform(ox, oy));
        dc.PushTransform(new ScaleTransform(s, s));
        try
        {
            RenderLayerList(dc, _model.Layers, _model.Assets, _frame);
        }
        catch { }
        dc.Pop();
        dc.Pop();
    }

    private static void RenderLayerList(DrawingContext dc, List<LayerNode> layers, Dictionary<string, List<LayerNode>> assets, double frame)
    {
        var byInd = new Dictionary<int, LayerNode>();
        foreach (var l in layers)
        {
            if (l.Ind.HasValue) byInd[l.Ind.Value] = l;
        }

        // Lottie stores front-to-back -> render back-to-front
        for (int i = layers.Count - 1; i >= 0; i--)
        {
            var layer = layers[i];
            if (layer.Hidden || frame < layer.Ip || frame >= layer.Op)
                continue;
            if (layer.Ty is not (0 or 4))
                continue;

            int pushes = PushParentChainAndTransform(dc, layer, byInd, frame);
            if (layer.Ty == 0 && !string.IsNullOrEmpty(layer.RefId) && assets.TryGetValue(layer.RefId, out var subLayers))
            {
                double subFrame = (frame - layer.StartTime) * (Math.Abs(layer.Stretch) > 0.001 ? 1.0 / layer.Stretch : 1.0);
                RenderLayerList(dc, subLayers, assets, subFrame);
            }
            else if (layer.Ty == 4)
            {
                RenderShapeList(dc, layer.Shapes, frame);
            }
            for (int p = 0; p < pushes; p++) dc.Pop();
        }
    }

    private static int PushParentChainAndTransform(DrawingContext dc, LayerNode layer, Dictionary<int, LayerNode> byInd, double frame)
    {
        var chain = new List<LayerNode> { layer };
        int guard = 0;
        var cur = layer;
        while (cur.Parent.HasValue && byInd.TryGetValue(cur.Parent.Value, out var parentLayer) && guard++ < 12)
        {
            chain.Add(parentLayer);
            cur = parentLayer;
        }

        int pushes = 0;
        for (int i = chain.Count - 1; i >= 0; i--)
            pushes += PushTransformNode(dc, chain[i].Transform, frame);
        return pushes;
    }

    private static int PushTransformNode(DrawingContext dc, TransformNode? tr, double frame, int? extraRepeatOffset = null, RepeaterNode? rp = null)
    {
        if (tr is null) return 0;
        var a = tr.Anchor.Eval(frame);
        var p = tr.Position.Eval(frame);
        var s = tr.Scale.Eval(frame);
        double r = tr.Rotation.Eval(frame);
        double o = Math.Clamp(tr.Opacity.Eval(frame) / 100.0, 0, 1);

        if (rp is not null && extraRepeatOffset is int repIdx && repIdx != 0)
        {
            double rpFrac = repIdx;
            p = (p.X + (tr.Position.Eval(frame).X - 0) * 0, p.Y);
            _ = rpFrac;
        }

        int pushes = 0;
        if (o < 0.999) { dc.PushOpacity(o); pushes++; }
        var tg = new TransformGroup();
        tg.Children.Add(new TranslateTransform(-a.X, -a.Y));
        tg.Children.Add(new ScaleTransform(s.X / 100.0, s.Y / 100.0));
        if (Math.Abs(r) > 0.01) tg.Children.Add(new RotateTransform(r));
        tg.Children.Add(new TranslateTransform(p.X, p.Y));
        tg.Children.Add(new MatrixTransform(Matrix.Identity));
        dc.PushTransform(tg);
        pushes++;
        return pushes;
    }

    private static void RenderShapeList(DrawingContext dc, List<ShapeNode> items, double frame)
    {
        // First collect recursive path geometries & paint descriptors in group
        var geoms = new List<Geometry>();
        var paints = new List<PaintNode>();
        TrimPathNode? trim = null;
        RepeaterNode? repeater = null;
        TransformNode? groupTr = null;

        for (int i = 0; i < items.Count; i++)
        {
            var it = items[i];
            switch (it)
            {
                case GroupShapeNode g:
                    int gPushes = PushTransformNode(dc, g.Transform, frame);
                    RenderShapeList(dc, g.Items, frame);
                    for (int p = 0; p < gPushes; p++) dc.Pop();
                    break;
                case PathShapeNode sh:
                    var bg = sh.Path.Eval(frame);
                    if (bg is not null) geoms.Add(bg);
                    break;
                case EllipseShapeNode el:
                    var es = el.Size.Eval(frame);
                    var ep = el.Position.Eval(frame);
                    geoms.Add(new EllipseGeometry(new System.Windows.Point(ep.X, ep.Y), Math.Abs(es.X) / 2.0, Math.Abs(es.Y) / 2.0));
                    break;
                case RectShapeNode rc:
                    var rs = rc.Size.Eval(frame);
                    var rpPos = rc.Position.Eval(frame);
                    double rad = Math.Max(0, rc.Radius.Eval(frame));
                    geoms.Add(new RectangleGeometry(new Rect(rpPos.X - rs.X / 2.0, rpPos.Y - rs.Y / 2.0, Math.Max(0, rs.X), Math.Max(0, rs.Y)), rad, rad));
                    break;
                case PolystarShapeNode sr:
                    var sg = EvalPolystarGeometry(sr, frame);
                    if (sg is not null) geoms.Add(sg);
                    break;
                case TrimPathNode tm:
                    trim = tm;
                    break;
                case RepeaterNode rep:
                    repeater = rep;
                    break;
                case PaintNode pn:
                    paints.Add(pn);
                    break;
                case TransformHolderNode th:
                    groupTr = th.Transform;
                    break;
            }
        }

        if (geoms.Count == 0 || paints.Count == 0)
            return;

        if (trim is not null)
        {
            double ts = trim.Start.Eval(frame);
            double te = trim.End.Eval(frame);
            double to = trim.Offset.Eval(frame);
            var trimmed = new List<Geometry>(geoms.Count);
            foreach (var g in geoms)
            {
                var tg = ApplyTrimPath(g, ts, te, to);
                if (tg is not null) trimmed.Add(tg);
            }
            geoms = trimmed;
            if (geoms.Count == 0) return;
        }

        int trPushes = PushTransformNode(dc, groupTr, frame);
        int copies = repeater is not null ? Math.Clamp((int)Math.Round(repeater.Copies.Eval(frame)), 1, 24) : 1;
        double copyOffset = repeater?.Offset.Eval(frame) ?? 0;

        for (int c = copies - 1; c >= 0; c--)
        {
            int repPushes = 0;
            if (repeater?.Transform is { } rt && (c != 0 || Math.Abs(copyOffset) > 0.001))
            {
                double m = c + copyOffset;
                var rp = rt.Position.Eval(frame);
                var rs = rt.Scale.Eval(frame);
                double rr = rt.Rotation.Eval(frame);
                var tg = new TransformGroup();
                double sx = Math.Pow(Math.Max(0.05, rs.X / 100.0), m);
                double sy = Math.Pow(Math.Max(0.05, rs.Y / 100.0), m);
                tg.Children.Add(new ScaleTransform(sx, sy));
                if (Math.Abs(rr * m) > 0.01) tg.Children.Add(new RotateTransform(rr * m));
                tg.Children.Add(new TranslateTransform(rp.X * m, rp.Y * m));
                dc.PushTransform(tg);
                repPushes++;
            }

            // Paint items back-to-front (in Lottie top-most paint appears earlier in list)
            for (int pIdx = paints.Count - 1; pIdx >= 0; pIdx--)
            {
                var p = paints[pIdx];
                if (p.IsStroke)
                {
                    var brush = p.BuildBrush(frame);
                    double w = p.StrokeWidth?.Eval(frame) ?? 2.0;
                    if (brush is not null && w > 0.05)
                    {
                        var pen = new System.Windows.Media.Pen(brush, w)
                        {
                            StartLineCap = p.LineCap,
                            EndLineCap = p.LineCap,
                            LineJoin = p.LineJoin
                        };
                        pen.Freeze();
                        foreach (var g in geoms) dc.DrawGeometry(null, pen, g);
                    }
                }
                else
                {
                    var brush = p.BuildBrush(frame);
                    if (brush is not null)
                    {
                        foreach (var g in geoms) dc.DrawGeometry(brush, null, g);
                    }
                }
            }

            for (int rpP = 0; rpP < repPushes; rpP++) dc.Pop();
        }
        for (int p = 0; p < trPushes; p++) dc.Pop();
    }

    private static Geometry? EvalPolystarGeometry(PolystarShapeNode sr, double frame)
    {
        int pts = Math.Clamp((int)Math.Round(sr.Points.Eval(frame)), 3, 24);
        var pos = sr.Position.Eval(frame);
        double orad = sr.OuterRadius.Eval(frame);
        double irad = sr.InnerRadius?.Eval(frame) ?? orad * 0.5;
        double rotDeg = sr.Rotation.Eval(frame) - 90;
        bool isStar = sr.StarType == 1;

        var sg = new StreamGeometry();
        using (var ctx = sg.Open())
        {
            int total = isStar ? pts * 2 : pts;
            for (int i = 0; i < total; i++)
            {
                double ang = (rotDeg + (360.0 * i / total)) * Math.PI / 180.0;
                double r = (isStar && (i % 2 == 1)) ? irad : orad;
                var pt = new System.Windows.Point(pos.X + Math.Cos(ang) * r, pos.Y + Math.Sin(ang) * r);
                if (i == 0) ctx.BeginFigure(pt, true, true);
                else ctx.LineTo(pt, true, true);
            }
        }
        sg.Freeze();
        return sg;
    }

    private static Geometry? ApplyTrimPath(Geometry g, double startPct, double endPct, double offsetDeg)
    {
        double lo = Math.Clamp(Math.Min(startPct, endPct) / 100.0, 0, 1);
        double hi = Math.Clamp(Math.Max(startPct, endPct) / 100.0, 0, 1);
        if (hi - lo <= 0.002) return null;
        if (lo <= 0.002 && hi >= 0.998) return g;

        var flat = g.GetFlattenedPathGeometry(0.5, ToleranceType.Absolute);
        var outPg = new PathGeometry();
        double shift = ((offsetDeg % 360.0) + 360.0) % 360.0 / 360.0;

        foreach (var fig in flat.Figures)
        {
            var pts = new List<System.Windows.Point> { fig.StartPoint };
            foreach (var seg in fig.Segments)
            {
                if (seg is PolyLineSegment pls) pts.AddRange(pls.Points);
                else if (seg is LineSegment ls) pts.Add(ls.Point);
            }
            if (fig.IsClosed && pts.Count > 1) pts.Add(fig.StartPoint);
            if (pts.Count < 2) continue;

            var cum = new double[pts.Count];
            for (int i = 1; i < pts.Count; i++)
                cum[i] = cum[i - 1] + (pts[i] - pts[i - 1]).Length;
            double totalLen = cum[^1];
            if (totalLen <= 0.001) continue;

            double sDist = ((lo + shift) % 1.0) * totalLen;
            double eDist = ((hi + shift) % 1.0) * totalLen;
            if (eDist >= sDist)
            {
                AddTrimmedSegment(outPg, pts, cum, sDist, eDist);
            }
            else
            {
                AddTrimmedSegment(outPg, pts, cum, sDist, totalLen);
                AddTrimmedSegment(outPg, pts, cum, 0, eDist);
            }
        }
        outPg.Freeze();
        return outPg;
    }

    private static void AddTrimmedSegment(PathGeometry outPg, List<System.Windows.Point> pts, double[] cum, double sDist, double eDist)
    {
        var sliced = new List<System.Windows.Point>();
        for (int i = 0; i < pts.Count - 1; i++)
        {
            double a = cum[i], b = cum[i + 1];
            if (b < sDist || a > eDist) continue;
            double segLen = Math.Max(1e-6, b - a);
            double f0 = Math.Clamp((Math.Max(a, sDist) - a) / segLen, 0, 1);
            double f1 = Math.Clamp((Math.Min(b, eDist) - a) / segLen, 0, 1);
            var p0 = new System.Windows.Point(pts[i].X + (pts[i + 1].X - pts[i].X) * f0, pts[i].Y + (pts[i + 1].Y - pts[i].Y) * f0);
            var p1 = new System.Windows.Point(pts[i].X + (pts[i + 1].X - pts[i].X) * f1, pts[i].Y + (pts[i + 1].Y - pts[i].Y) * f1);
            if (sliced.Count == 0) sliced.Add(p0);
            sliced.Add(p1);
        }
        if (sliced.Count >= 2)
        {
            var pf = new PathFigure { StartPoint = sliced[0], IsClosed = false, IsFilled = false };
            pf.Segments.Add(new PolyLineSegment(sliced.Skip(1), true));
            outPg.Figures.Add(pf);
        }
    }

    // ---- Compiled Immutable Lottie Scene Graph ----

    private sealed record CompiledLottie(double Width, double Height, double Ip, double Op, double Fr, Dictionary<string, List<LayerNode>> Assets, List<LayerNode> Layers);
    private sealed record LayerNode(int Ty, int? Ind, int? Parent, bool Hidden, double Ip, double Op, double StartTime, double Stretch, string? RefId, TransformNode Transform, List<ShapeNode> Shapes);
    private sealed record TransformNode(PropVec2 Anchor, PropVec2 Position, PropVec2 Scale, PropScalar Rotation, PropScalar Opacity);

    private abstract record ShapeNode;
    private sealed record GroupShapeNode(List<ShapeNode> Items, TransformNode? Transform) : ShapeNode;
    private sealed record PathShapeNode(PropBezier Path) : ShapeNode;
    private sealed record EllipseShapeNode(PropVec2 Position, PropVec2 Size) : ShapeNode;
    private sealed record RectShapeNode(PropVec2 Position, PropVec2 Size, PropScalar Radius) : ShapeNode;
    private sealed record PolystarShapeNode(int StarType, PropScalar Points, PropVec2 Position, PropScalar Rotation, PropScalar OuterRadius, PropScalar? InnerRadius) : ShapeNode;
    private sealed record TrimPathNode(PropScalar Start, PropScalar End, PropScalar Offset) : ShapeNode;
    private sealed record RepeaterNode(PropScalar Copies, PropScalar Offset, TransformNode? Transform) : ShapeNode;
    private sealed record TransformHolderNode(TransformNode Transform) : ShapeNode;

    private sealed record PaintNode(
        bool IsStroke,
        bool IsGradient,
        PropColor? SolidColor,
        PropScalar? StrokeWidth,
        PenLineCap LineCap,
        PenLineJoin LineJoin,
        PropScalar Opacity,
        int GradientType,
        int GradientColorCount,
        PropVec2? GradStart,
        PropVec2? GradEnd,
        PropGradientStops? GradStops) : ShapeNode
    {
        public System.Windows.Media.Brush? BuildBrush(double frame)
        {
            double alphaMul = Math.Clamp(Opacity.Eval(frame) / 100.0, 0, 1);
            if (!IsGradient && SolidColor is not null)
            {
                var fc = SolidColor.Eval(frame);
                var c = MediaColor.FromArgb((byte)Math.Clamp(fc.A * alphaMul, 0, 255), fc.R, fc.G, fc.B);
                var b = new SolidColorBrush(c);
                b.Freeze();
                return b;
            }
            if (IsGradient && GradStart is not null && GradEnd is not null && GradStops is not null)
            {
                var stops = GradStops.Eval(frame, GradientColorCount, alphaMul);
                if (stops.Count == 0) return null;
                var sp = GradStart.Eval(frame);
                var ep = GradEnd.Eval(frame);
                if (GradientType == 2) // Radial
                {
                    double r = Math.Max(1, Math.Sqrt(Math.Pow(ep.X - sp.X, 2) + Math.Pow(ep.Y - sp.Y, 2)));
                    var rb = new RadialGradientBrush
                    {
                        MappingMode = BrushMappingMode.Absolute,
                        Center = new System.Windows.Point(sp.X, sp.Y),
                        GradientOrigin = new System.Windows.Point(sp.X, sp.Y),
                        RadiusX = r,
                        RadiusY = r,
                        GradientStops = stops
                    };
                    rb.Freeze();
                    return rb;
                }
                var lb = new LinearGradientBrush
                {
                    MappingMode = BrushMappingMode.Absolute,
                    StartPoint = new System.Windows.Point(sp.X, sp.Y),
                    EndPoint = new System.Windows.Point(ep.X, ep.Y),
                    GradientStops = stops
                };
                lb.Freeze();
                return lb;
            }
            return null;
        }
    }

    private sealed record ScalarKf(double T, double V0, double V1, double EaseX1, double EaseY1, double EaseX2, double EaseY2, bool Hold);
    private sealed class PropScalar(double constant, List<ScalarKf>? kfs)
    {
        public double Eval(double frame)
        {
            if (kfs is null || kfs.Count == 0) return constant;
            if (frame <= kfs[0].T) return kfs[0].V0;
            for (int i = 0; i < kfs.Count - 1; i++)
            {
                var kf = kfs[i];
                var nxt = kfs[i + 1];
                if (frame <= nxt.T)
                {
                    if (kf.Hold) return kf.V0;
                    double raw = nxt.T > kf.T ? Math.Clamp((frame - kf.T) / (nxt.T - kf.T), 0, 1) : 0;
                    double f = EvalCubicEase(raw, kf.EaseX1, kf.EaseY1, kf.EaseX2, kf.EaseY2);
                    return kf.V0 + (kf.V1 - kf.V0) * f;
                }
            }
            return kfs[^1].V0;
        }
    }

    private sealed record Vec2Kf(double T, double X0, double Y0, double X1, double Y1, double EaseX1, double EaseY1, double EaseX2, double EaseY2, bool Hold);
    private sealed class PropVec2(double cx, double cy, List<Vec2Kf>? kfs)
    {
        public (double X, double Y) Eval(double frame)
        {
            if (kfs is null || kfs.Count == 0) return (cx, cy);
            if (frame <= kfs[0].T) return (kfs[0].X0, kfs[0].Y0);
            for (int i = 0; i < kfs.Count - 1; i++)
            {
                var kf = kfs[i];
                var nxt = kfs[i + 1];
                if (frame <= nxt.T)
                {
                    if (kf.Hold) return (kf.X0, kf.Y0);
                    double raw = nxt.T > kf.T ? Math.Clamp((frame - kf.T) / (nxt.T - kf.T), 0, 1) : 0;
                    double f = EvalCubicEase(raw, kf.EaseX1, kf.EaseY1, kf.EaseX2, kf.EaseY2);
                    return (kf.X0 + (kf.X1 - kf.X0) * f, kf.Y0 + (kf.Y1 - kf.Y0) * f);
                }
            }
            return (kfs[^1].X0, kfs[^1].Y0);
        }
    }

    private sealed record ColorKf(double T, MediaColor C0, MediaColor C1, bool Hold);
    private sealed class PropColor(MediaColor constant, List<ColorKf>? kfs)
    {
        public MediaColor Eval(double frame)
        {
            if (kfs is null || kfs.Count == 0) return constant;
            if (frame <= kfs[0].T) return kfs[0].C0;
            for (int i = 0; i < kfs.Count - 1; i++)
            {
                var kf = kfs[i];
                var nxt = kfs[i + 1];
                if (frame <= nxt.T)
                {
                    if (kf.Hold) return kf.C0;
                    double f = nxt.T > kf.T ? Math.Clamp((frame - kf.T) / (nxt.T - kf.T), 0, 1) : 0;
                    return MediaColor.FromArgb(
                        (byte)(kf.C0.A + (kf.C1.A - kf.C0.A) * f),
                        (byte)(kf.C0.R + (kf.C1.R - kf.C0.R) * f),
                        (byte)(kf.C0.G + (kf.C1.G - kf.C0.G) * f),
                        (byte)(kf.C0.B + (kf.C1.B - kf.C0.B) * f));
                }
            }
            return kfs[^1].C0;
        }
    }

    private sealed record GradKf(double T, double[] A0, double[] A1, bool Hold);
    private sealed class PropGradientStops(double[] constant, List<GradKf>? kfs)
    {
        public GradientStopCollection Eval(double frame, int colorStops, double alphaMul)
        {
            double[] arr = constant;
            if (kfs is { Count: > 0 })
            {
                if (frame <= kfs[0].T) arr = kfs[0].A0;
                else if (frame >= kfs[^1].T) arr = kfs[^1].A0;
                else
                {
                    for (int i = 0; i < kfs.Count - 1; i++)
                    {
                        var kf = kfs[i];
                        var nxt = kfs[i + 1];
                        if (frame <= nxt.T)
                        {
                            if (kf.Hold || kf.A0.Length != kf.A1.Length) { arr = kf.A0; break; }
                            double f = nxt.T > kf.T ? Math.Clamp((frame - kf.T) / (nxt.T - kf.T), 0, 1) : 0;
                            arr = new double[kf.A0.Length];
                            for (int j = 0; j < arr.Length; j++)
                                arr[j] = kf.A0[j] + (kf.A1[j] - kf.A0[j]) * f;
                            break;
                        }
                    }
                }
            }

            var coll = new GradientStopCollection();
            int nColors = Math.Max(1, colorStops > 0 ? Math.Min(colorStops, arr.Length / 4) : arr.Length / 4);
            int alphaStart = nColors * 4;
            bool hasSeparateAlpha = arr.Length >= alphaStart + 2;

            for (int i = 0; i < nColors; i++)
            {
                int off = i * 4;
                if (off + 3 >= arr.Length) break;
                double pos = Math.Clamp(arr[off], 0, 1);
                byte r = (byte)Math.Clamp(arr[off + 1] * 255, 0, 255);
                byte g = (byte)Math.Clamp(arr[off + 2] * 255, 0, 255);
                byte b = (byte)Math.Clamp(arr[off + 3] * 255, 0, 255);
                double a = 1.0;
                if (hasSeparateAlpha)
                {
                    int aOff = alphaStart + i * 2 + 1;
                    if (aOff < arr.Length) a = Math.Clamp(arr[aOff], 0, 1);
                }
                byte ab = (byte)Math.Clamp(a * 255.0 * alphaMul, 0, 255);
                coll.Add(new GradientStop(MediaColor.FromArgb(ab, r, g, b), pos));
            }
            coll.Freeze();
            return coll;
        }
    }

    private sealed record BezierMesh(bool Closed, System.Windows.Point[] V, System.Windows.Point[] In, System.Windows.Point[] Out);
    private sealed record BezierKf(double T, BezierMesh M0, BezierMesh? M1, bool Hold);
    private sealed class PropBezier(BezierMesh? constant, List<BezierKf>? kfs)
    {
        public Geometry? Eval(double frame)
        {
            if (constant is not null) return BuildGeom(constant, null, 0);
            if (kfs is null || kfs.Count == 0) return null;
            if (frame <= kfs[0].T) return BuildGeom(kfs[0].M0, null, 0);
            for (int i = 0; i < kfs.Count - 1; i++)
            {
                var kf = kfs[i];
                var nxt = kfs[i + 1];
                if (frame <= nxt.T)
                {
                    double f = kf.Hold ? 0 : (nxt.T > kf.T ? Math.Clamp((frame - kf.T) / (nxt.T - kf.T), 0, 1) : 0);
                    return BuildGeom(kf.M0, kf.M1, f);
                }
            }
            return BuildGeom(kfs[^1].M0, null, 0);
        }

        private static Geometry? BuildGeom(BezierMesh m0, BezierMesh? m1, double frac)
        {
            int vc = m0.V.Length;
            if (vc == 0) return null;
            bool canLerp = frac > 0.001 && m1 is not null && m1.V.Length == vc;

            System.Windows.Point Lerp(System.Windows.Point[] a0, System.Windows.Point[]? a1, int idx)
            {
                var p0 = idx < a0.Length ? a0[idx] : default;
                if (!canLerp || a1 is null || idx >= a1.Length) return p0;
                var p1 = a1[idx];
                return new(p0.X + (p1.X - p0.X) * frac, p0.Y + (p1.Y - p0.Y) * frac);
            }

            var sg = new StreamGeometry { FillRule = FillRule.EvenOdd };
            using (var ctx = sg.Open())
            {
                ctx.BeginFigure(Lerp(m0.V, m1?.V, 0), m0.Closed, m0.Closed);
                int segs = m0.Closed ? vc : vc - 1;
                for (int i = 0; i < segs; i++)
                {
                    int next = (i + 1) % vc;
                    var pCur = Lerp(m0.V, m1?.V, i);
                    var pNext = Lerp(m0.V, m1?.V, next);
                    var outT = Lerp(m0.Out, m1?.Out, i);
                    var inT = Lerp(m0.In, m1?.In, next);
                    ctx.BezierTo(
                        new(pCur.X + outT.X, pCur.Y + outT.Y),
                        new(pNext.X + inT.X, pNext.Y + inT.Y),
                        pNext, true, true);
                }
            }
            sg.Freeze();
            return sg;
        }
    }

    private static double EvalCubicEase(double t, double x1, double y1, double x2, double y2)
    {
        if (Math.Abs(x1 - y1) < 0.01 && Math.Abs(x2 - y2) < 0.01)
            return t;
        // Fast Newton-Raphson solver for cubic bezier X(u) = t -> Y(u)
        double u = t;
        for (int i = 0; i < 4; i++)
        {
            double xu = 3 * (1 - u) * (1 - u) * u * x1 + 3 * (1 - u) * u * u * x2 + u * u * u;
            double dx = 3 * (1 - u) * (1 - u) * x1 + 6 * (1 - u) * u * (x2 - x1) + 3 * u * u * (1 - x2);
            if (Math.Abs(dx) < 1e-4) break;
            u = Math.Clamp(u - (xu - t) / dx, 0, 1);
        }
        return Math.Clamp(3 * (1 - u) * (1 - u) * u * y1 + 3 * (1 - u) * u * u * y2 + u * u * u, 0, 1);
    }

    private static class LottieCompiler
    {
        public static CompiledLottie? Compile(string json)
        {
            using var doc = JsonDocument.Parse(json);
            var root = doc.RootElement;
            double w = root.TryGetProperty("w", out var wE) ? wE.GetDouble() : 512;
            double h = root.TryGetProperty("h", out var hE) ? hE.GetDouble() : 512;
            double ip = root.TryGetProperty("ip", out var ipE) ? ipE.GetDouble() : 0;
            double op = root.TryGetProperty("op", out var opE) ? opE.GetDouble() : 60;
            double fr = root.TryGetProperty("fr", out var frE) ? Math.Max(15, frE.GetDouble()) : 60;

            var assets = new Dictionary<string, List<LayerNode>>(StringComparer.Ordinal);
            if (root.TryGetProperty("assets", out var aEl) && aEl.ValueKind == JsonValueKind.Array)
            {
                foreach (var asset in aEl.EnumerateArray())
                {
                    var id = asset.TryGetProperty("id", out var idE) ? idE.GetString() : null;
                    if (!string.IsNullOrEmpty(id) && asset.TryGetProperty("layers", out var subLayers) && subLayers.ValueKind == JsonValueKind.Array)
                        assets[id] = CompileLayers(subLayers);
                }
            }

            var layers = root.TryGetProperty("layers", out var lEl) && lEl.ValueKind == JsonValueKind.Array
                ? CompileLayers(lEl)
                : [];
            return new CompiledLottie(w, h, ip, op, fr, assets, layers);
        }

        private static List<LayerNode> CompileLayers(JsonElement arr)
        {
            var list = new List<LayerNode>();
            foreach (var l in arr.EnumerateArray())
            {
                int ty = l.TryGetProperty("ty", out var tyE) && tyE.ValueKind == JsonValueKind.Number ? tyE.GetInt32() : -1;
                int? ind = l.TryGetProperty("ind", out var indE) && indE.ValueKind == JsonValueKind.Number ? indE.GetInt32() : null;
                int? parent = l.TryGetProperty("parent", out var parE) && parE.ValueKind == JsonValueKind.Number ? parE.GetInt32() : null;
                bool hd = l.TryGetProperty("hd", out var hdE) && hdE.ValueKind == JsonValueKind.True;
                double ip = l.TryGetProperty("ip", out var ipE) && ipE.ValueKind == JsonValueKind.Number ? ipE.GetDouble() : 0;
                double op = l.TryGetProperty("op", out var opE) && opE.ValueKind == JsonValueKind.Number ? opE.GetDouble() : 9999;
                double st = l.TryGetProperty("st", out var stE) && stE.ValueKind == JsonValueKind.Number ? stE.GetDouble() : 0;
                double sr = l.TryGetProperty("sr", out var srE) && srE.ValueKind == JsonValueKind.Number ? srE.GetDouble() : 1;
                string? refId = l.TryGetProperty("refId", out var rfE) ? rfE.GetString() : null;

                var tr = l.TryGetProperty("ks", out var ksE) ? CompileTransform(ksE) : DefaultTransform();
                var shapes = l.TryGetProperty("shapes", out var shE) && shE.ValueKind == JsonValueKind.Array ? CompileShapes(shE) : [];
                list.Add(new LayerNode(ty, ind, parent, hd, ip, op, st, sr, refId, tr, shapes));
            }
            return list;
        }

        private static TransformNode DefaultTransform() => new(
            new PropVec2(0, 0, null), new PropVec2(0, 0, null), new PropVec2(100, 100, null), new PropScalar(0, null), new PropScalar(100, null));

        private static TransformNode CompileTransform(JsonElement ks) => new(
            ks.TryGetProperty("a", out var aE) ? CompileVec2(aE, 0, 0) : new PropVec2(0, 0, null),
            ks.TryGetProperty("p", out var pE) ? CompileVec2(pE, 0, 0) : new PropVec2(0, 0, null),
            ks.TryGetProperty("s", out var sE) ? CompileVec2(sE, 100, 100) : new PropVec2(100, 100, null),
            ks.TryGetProperty("r", out var rE) ? CompileScalar(rE, 0) : new PropScalar(0, null),
            ks.TryGetProperty("o", out var oE) ? CompileScalar(oE, 100) : new PropScalar(100, null));

        private static List<ShapeNode> CompileShapes(JsonElement arr)
        {
            var list = new List<ShapeNode>();
            foreach (var item in arr.EnumerateArray())
            {
                if (item.TryGetProperty("hd", out var hd) && hd.ValueKind == JsonValueKind.True) continue;
                var ty = item.TryGetProperty("ty", out var tyE) ? tyE.GetString() : null;
                switch (ty)
                {
                    case "gr" when item.TryGetProperty("it", out var sub):
                        var subList = CompileShapes(sub);
                        var trH = subList.OfType<TransformHolderNode>().LastOrDefault();
                        list.Add(new GroupShapeNode(subList.Where(x => x is not TransformHolderNode).ToList(), trH?.Transform));
                        break;
                    case "tr":
                        list.Add(new TransformHolderNode(CompileTransform(item)));
                        break;
                    case "sh" when item.TryGetProperty("ks", out var ks):
                        list.Add(new PathShapeNode(CompileBezier(ks)));
                        break;
                    case "el":
                        list.Add(new EllipseShapeNode(
                            item.TryGetProperty("p", out var ep) ? CompileVec2(ep, 0, 0) : new PropVec2(0, 0, null),
                            item.TryGetProperty("s", out var es) ? CompileVec2(es, 100, 100) : new PropVec2(100, 100, null)));
                        break;
                    case "rc":
                        list.Add(new RectShapeNode(
                            item.TryGetProperty("p", out var rp) ? CompileVec2(rp, 0, 0) : new PropVec2(0, 0, null),
                            item.TryGetProperty("s", out var rs) ? CompileVec2(rs, 100, 100) : new PropVec2(100, 100, null),
                            item.TryGetProperty("r", out var rr) ? CompileScalar(rr, 0) : new PropScalar(0, null)));
                        break;
                    case "sr":
                        int stype = item.TryGetProperty("sy", out var syE) ? syE.GetInt32() : 1;
                        list.Add(new PolystarShapeNode(
                            stype,
                            item.TryGetProperty("pt", out var ptE) ? CompileScalar(ptE, 5) : new PropScalar(5, null),
                            item.TryGetProperty("p", out var spE) ? CompileVec2(spE, 0, 0) : new PropVec2(0, 0, null),
                            item.TryGetProperty("r", out var srE) ? CompileScalar(srE, 0) : new PropScalar(0, null),
                            item.TryGetProperty("or", out var orE) ? CompileScalar(orE, 50) : new PropScalar(50, null),
                            item.TryGetProperty("ir", out var irE) ? CompileScalar(irE, 25) : null));
                        break;
                    case "tm":
                        list.Add(new TrimPathNode(
                            item.TryGetProperty("s", out var tsE) ? CompileScalar(tsE, 0) : new PropScalar(0, null),
                            item.TryGetProperty("e", out var teE) ? CompileScalar(teE, 100) : new PropScalar(100, null),
                            item.TryGetProperty("o", out var toE) ? CompileScalar(toE, 0) : new PropScalar(0, null)));
                        break;
                    case "rp":
                        list.Add(new RepeaterNode(
                            item.TryGetProperty("c", out var rcE) ? CompileScalar(rcE, 1) : new PropScalar(1, null),
                            item.TryGetProperty("o", out var roE) ? CompileScalar(roE, 0) : new PropScalar(0, null),
                            item.TryGetProperty("tr", out var rtrE) ? CompileTransform(rtrE) : null));
                        break;
                    case "fl":
                    case "st":
                        bool isStroke = ty == "st";
                        var lc = item.TryGetProperty("lc", out var lcE) && lcE.GetInt32() == 1 ? PenLineCap.Flat : PenLineCap.Round;
                        var lj = item.TryGetProperty("lj", out var ljE) && ljE.GetInt32() == 1 ? PenLineJoin.Miter : PenLineJoin.Round;
                        list.Add(new PaintNode(
                            isStroke, false,
                            item.TryGetProperty("c", out var colE) ? CompileColor(colE) : new PropColor(Colors.Transparent, null),
                            isStroke ? (item.TryGetProperty("w", out var wE) ? CompileScalar(wE, 2) : new PropScalar(2, null)) : null,
                            lc, lj,
                            item.TryGetProperty("o", out var foE) ? CompileScalar(foE, 100) : new PropScalar(100, null),
                            1, 0, null, null, null));
                        break;
                    case "gf":
                    case "gs":
                        bool gStroke = ty == "gs";
                        int gType = item.TryGetProperty("t", out var gtE) && gtE.ValueKind == JsonValueKind.Number ? gtE.GetInt32() : 1;
                        int gCnt = 0;
                        PropGradientStops? stops = null;
                        if (item.TryGetProperty("g", out var gE))
                        {
                            if (gE.TryGetProperty("p", out var gpE) && gpE.ValueKind == JsonValueKind.Number) gCnt = gpE.GetInt32();
                            if (gE.TryGetProperty("k", out var gkE)) stops = CompileGradStops(gkE);
                        }
                        list.Add(new PaintNode(
                            gStroke, true, null,
                            gStroke ? (item.TryGetProperty("w", out var gwE) ? CompileScalar(gwE, 2) : new PropScalar(2, null)) : null,
                            PenLineCap.Round, PenLineJoin.Round,
                            item.TryGetProperty("o", out var goE) ? CompileScalar(goE, 100) : new PropScalar(100, null),
                            gType, gCnt,
                            item.TryGetProperty("s", out var gsE) ? CompileVec2(gsE, 0, 0) : new PropVec2(0, 0, null),
                            item.TryGetProperty("e", out var geE) ? CompileVec2(geE, 100, 0) : new PropVec2(100, 0, null),
                            stops));
                        break;
                }
            }
            return list;
        }

        private static PropScalar CompileScalar(JsonElement prop, double defVal)
        {
            if (!prop.TryGetProperty("k", out var k)) return new(defVal, null);
            if (k.ValueKind == JsonValueKind.Number) return new(k.GetDouble(), null);
            if (k.ValueKind != JsonValueKind.Array || k.GetArrayLength() == 0) return new(defVal, null);
            if (k[0].ValueKind == JsonValueKind.Number) return new(k[0].GetDouble(), null);

            var kfs = new List<ScalarKf>();
            int n = k.GetArrayLength();
            for (int i = 0; i < n; i++)
            {
                var kf = k[i];
                double t = kf.TryGetProperty("t", out var tE) ? tE.GetDouble() : 0;
                double v0 = ReadNum0(kf, "s", defVal);
                double v1 = (i + 1 < n) ? ReadNum0(k[i + 1], "s", ReadNum0(kf, "e", v0)) : v0;
                var (ex1, ey1, ex2, ey2) = ReadEase(kf);
                bool hold = kf.TryGetProperty("h", out var hE) && hE.ValueKind == JsonValueKind.Number && hE.GetInt32() == 1;
                kfs.Add(new ScalarKf(t, v0, v1, ex1, ey1, ex2, ey2, hold));
            }
            return new(defVal, kfs);
        }

        private static PropVec2 CompileVec2(JsonElement prop, double dx, double dy)
        {
            if (!prop.TryGetProperty("k", out var k)) return new(dx, dy, null);
            if (k.ValueKind != JsonValueKind.Array || k.GetArrayLength() == 0) return new(dx, dy, null);
            if (k[0].ValueKind == JsonValueKind.Number)
                return new(k[0].GetDouble(), k.GetArrayLength() > 1 ? k[1].GetDouble() : dy, null);

            var kfs = new List<Vec2Kf>();
            int n = k.GetArrayLength();
            for (int i = 0; i < n; i++)
            {
                var kf = k[i];
                double t = kf.TryGetProperty("t", out var tE) ? tE.GetDouble() : 0;
                var (x0, y0) = ReadVec0(kf, "s", dx, dy);
                var (x1, y1) = (i + 1 < n) ? ReadVec0(k[i + 1], "s", x0, y0) : (x0, y0);
                var (ex1, ey1, ex2, ey2) = ReadEase(kf);
                bool hold = kf.TryGetProperty("h", out var hE) && hE.ValueKind == JsonValueKind.Number && hE.GetInt32() == 1;
                kfs.Add(new Vec2Kf(t, x0, y0, x1, y1, ex1, ey1, ex2, ey2, hold));
            }
            return new(dx, dy, kfs);
        }

        private static PropColor CompileColor(JsonElement prop)
        {
            if (!prop.TryGetProperty("k", out var k) || k.ValueKind != JsonValueKind.Array || k.GetArrayLength() == 0)
                return new(Colors.Transparent, null);
            if (k[0].ValueKind == JsonValueKind.Number)
                return new(ReadRgba(k), null);

            var kfs = new List<ColorKf>();
            int n = k.GetArrayLength();
            for (int i = 0; i < n; i++)
            {
                var kf = k[i];
                double t = kf.TryGetProperty("t", out var tE) ? tE.GetDouble() : 0;
                var c0 = kf.TryGetProperty("s", out var s0) && s0.ValueKind == JsonValueKind.Array ? ReadRgba(s0) : Colors.Transparent;
                var c1 = (i + 1 < n && k[i + 1].TryGetProperty("s", out var s1) && s1.ValueKind == JsonValueKind.Array) ? ReadRgba(s1) : c0;
                bool hold = kf.TryGetProperty("h", out var hE) && hE.ValueKind == JsonValueKind.Number && hE.GetInt32() == 1;
                kfs.Add(new ColorKf(t, c0, c1, hold));
            }
            return new(Colors.Transparent, kfs);
        }

        private static PropGradientStops CompileGradStops(JsonElement k)
        {
            if (k.ValueKind == JsonValueKind.Object && k.TryGetProperty("k", out var innerK))
                k = innerK;
            if (k.ValueKind != JsonValueKind.Array || k.GetArrayLength() == 0)
                return new([], null);
            if (k[0].ValueKind == JsonValueKind.Number)
                return new(ReadDoubleArray(k), null);

            var kfs = new List<GradKf>();
            int n = k.GetArrayLength();
            for (int i = 0; i < n; i++)
            {
                var kf = k[i];
                double t = kf.TryGetProperty("t", out var tE) ? tE.GetDouble() : 0;
                var a0 = kf.TryGetProperty("s", out var s0) && s0.ValueKind == JsonValueKind.Array ? ReadDoubleArray(s0) : [];
                var a1 = (i + 1 < n && k[i + 1].TryGetProperty("s", out var s1) && s1.ValueKind == JsonValueKind.Array) ? ReadDoubleArray(s1) : a0;
                bool hold = kf.TryGetProperty("h", out var hE) && hE.ValueKind == JsonValueKind.Number && hE.GetInt32() == 1;
                kfs.Add(new GradKf(t, a0, a1, hold));
            }
            return new([], kfs);
        }

        private static PropBezier CompileBezier(JsonElement ks)
        {
            if (!ks.TryGetProperty("k", out var k)) return new(null, null);
            if (k.ValueKind == JsonValueKind.Object) return new(ParseMesh(k), null);
            if (k.ValueKind != JsonValueKind.Array || k.GetArrayLength() == 0) return new(null, null);

            var kfs = new List<BezierKf>();
            int n = k.GetArrayLength();
            for (int i = 0; i < n; i++)
            {
                var kf = k[i];
                double t = kf.TryGetProperty("t", out var tE) ? tE.GetDouble() : 0;
                var m0 = ReadMesh0(kf);
                if (m0 is null) continue;
                BezierMesh? m1 = (i + 1 < n) ? ReadMesh0(k[i + 1]) : null;
                bool hold = kf.TryGetProperty("h", out var hE) && hE.ValueKind == JsonValueKind.Number && hE.GetInt32() == 1;
                kfs.Add(new BezierKf(t, m0, m1, hold));
            }
            return new(null, kfs);
        }

        private static BezierMesh? ReadMesh0(JsonElement kf)
        {
            if (kf.TryGetProperty("s", out var sv) && sv.ValueKind == JsonValueKind.Array && sv.GetArrayLength() > 0 && sv[0].ValueKind == JsonValueKind.Object)
                return ParseMesh(sv[0]);
            if (kf.TryGetProperty("v", out _))
                return ParseMesh(kf);
            return null;
        }

        private static BezierMesh? ParseMesh(JsonElement obj)
        {
            if (!obj.TryGetProperty("v", out var vEl) || vEl.ValueKind != JsonValueKind.Array) return null;
            bool closed = obj.TryGetProperty("c", out var cE) && cE.ValueKind == JsonValueKind.True;
            var v = ParsePts(vEl);
            var inn = obj.TryGetProperty("i", out var iEl) ? ParsePts(iEl) : [];
            var outp = obj.TryGetProperty("o", out var oEl) ? ParsePts(oEl) : [];
            return new BezierMesh(closed, v, inn, outp);
        }

        private static System.Windows.Point[] ParsePts(JsonElement arr)
        {
            if (arr.ValueKind != JsonValueKind.Array) return [];
            var res = new System.Windows.Point[arr.GetArrayLength()];
            for (int i = 0; i < res.Length; i++)
            {
                var p = arr[i];
                if (p.ValueKind == JsonValueKind.Array && p.GetArrayLength() >= 2)
                    res[i] = new(p[0].GetDouble(), p[1].GetDouble());
            }
            return res;
        }

        private static double ReadNum0(JsonElement obj, string key, double def) =>
            obj.TryGetProperty(key, out var e) && e.ValueKind == JsonValueKind.Array && e.GetArrayLength() > 0 && e[0].ValueKind == JsonValueKind.Number
                ? e[0].GetDouble()
                : (e.ValueKind == JsonValueKind.Number ? e.GetDouble() : def);

        private static (double, double) ReadVec0(JsonElement obj, string key, double dx, double dy) =>
            obj.TryGetProperty(key, out var e) && e.ValueKind == JsonValueKind.Array && e.GetArrayLength() >= 2
                ? (e[0].GetDouble(), e[1].GetDouble())
                : (dx, dy);

        private static (double x1, double y1, double x2, double y2) ReadEase(JsonElement kf)
        {
            double x1 = 0, y1 = 0, x2 = 1, y2 = 1;
            if (kf.TryGetProperty("o", out var oE))
            {
                x1 = ReadNum0(oE, "x", 0);
                y1 = ReadNum0(oE, "y", 0);
            }
            if (kf.TryGetProperty("i", out var iE))
            {
                x2 = ReadNum0(iE, "x", 1);
                y2 = ReadNum0(iE, "y", 1);
            }
            return (x1, y1, x2, y2);
        }

        private static double[] ReadDoubleArray(JsonElement arr)
        {
            var res = new double[arr.GetArrayLength()];
            for (int i = 0; i < res.Length; i++)
                res[i] = arr[i].ValueKind == JsonValueKind.Number ? arr[i].GetDouble() : 0;
            return res;
        }

        private static MediaColor ReadRgba(JsonElement arr)
        {
            int n = arr.GetArrayLength();
            double r = n > 0 ? arr[0].GetDouble() : 0;
            double g = n > 1 ? arr[1].GetDouble() : 0;
            double b = n > 2 ? arr[2].GetDouble() : 0;
            double a = n > 3 ? arr[3].GetDouble() : 1.0;
            if (r <= 1.05 && g <= 1.05 && b <= 1.05) { r *= 255; g *= 255; b *= 255; }
            if (a <= 1.05) a *= 255;
            return MediaColor.FromArgb((byte)Math.Clamp(a, 0, 255), (byte)Math.Clamp(r, 0, 255), (byte)Math.Clamp(g, 0, 255), (byte)Math.Clamp(b, 0, 255));
        }
    }
}
