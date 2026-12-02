using System.Diagnostics;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Input;
using Avalonia.Media;
using Avalonia.Platform;
using Avalonia.Rendering.SceneGraph;
using Avalonia.Skia;
using Avalonia.Threading;
using ScreenDraw.Services;
using SkiaSharp;

namespace ScreenDraw.Controls;

public sealed class AnimatedGifStamp
{
    public SKRect Rect { get; set; }
    public AnimatedGifAsset Asset { get; }
    public long StartMs { get; }

    public AnimatedGifStamp(SKRect rect, AnimatedGifAsset asset, long startMs)
    {
        Rect = rect;
        Asset = asset;
        StartMs = startMs;
    }
}

/// <summary>
/// GPU-accelerated Skia drawing canvas supporting freehand pen, highlighter, eraser,
/// geometric shapes, inline text, image/clipboard stamps, emoji stamps, and live animated Klipy GIFs.
/// </summary>
public sealed class DrawingCanvasControl : Control
{
    private SKBitmap? _inkBitmap;
    private readonly List<(SKBitmap InkCopy, List<(SKRect Rect, AnimatedGifAsset Asset)> GifSnapshots)> _history = new();
    private readonly List<AnimatedGifStamp> _gifStamps = new();
    private readonly Stopwatch _animClock = Stopwatch.StartNew();
    private readonly DispatcherTimer _animTimer;

    private SKPoint? _lastPoint;
    private SKPoint? _shapeStart;
    private SKPoint? _shapeCurrent;
    private SKPoint? _hoverPos;

    public bool DrawingEnabled { get; set; } = true;
    public bool InkVisible { get; set; } = true;
    public bool WhiteboardEnabled { get; set; } = false;
    public string ActiveTool { get; set; } = "pen";
    public SKColor PenColor { get; set; } = SKColor.Parse("#FF3B30");
    public float PenWidth { get; set; } = 5f;
    public SKBitmap? LoadedImage { get; set; }
    public AnimatedGifAsset? LoadedGif { get; private set; }
    public string SelectedEmoji { get; set; } = "😀";

    public event Action<Point>? TextPlacementRequested;
    public event Action? ImageSelectionRequested;
    public event Action? EmojiSelectionRequested;
    public event Action? GifSelectionRequested;

    public DrawingCanvasControl()
    {
        _animTimer = new DispatcherTimer
        {
            Interval = TimeSpan.FromMilliseconds(33)
        };
        _animTimer.Tick += (_, _) =>
        {
            if (InkVisible && (_gifStamps.Count > 0 || (ActiveTool == "gif" && LoadedGif != null && DrawingEnabled)))
            {
                InvalidateVisual();
            }
        };
        _animTimer.Start();
    }

    public void SetLoadedGif(AnimatedGifAsset? asset)
    {
        LoadedGif = asset;
        InvalidateVisual();
    }

    private void EnsureInkBitmap()
    {
        int w = Math.Max(1, (int)Math.Ceiling(Bounds.Width));
        int h = Math.Max(1, (int)Math.Ceiling(Bounds.Height));
        if (_inkBitmap != null && _inkBitmap.Width == w && _inkBitmap.Height == h)
            return;

        var newBmp = new SKBitmap(w, h, SKColorType.Bgra8888, SKAlphaType.Premul);
        using (var canvas = new SKCanvas(newBmp))
        {
            canvas.Clear(SKColors.Transparent);
            if (_inkBitmap != null)
            {
                canvas.DrawBitmap(_inkBitmap, 0, 0);
            }
        }
        _inkBitmap?.Dispose();
        _inkBitmap = newBmp;
    }

    public void SaveUndoState()
    {
        EnsureInkBitmap();
        if (_inkBitmap == null) return;

        if (_history.Count >= 20)
        {
            _history[0].InkCopy.Dispose();
            _history.RemoveAt(0);
        }

        var copy = _inkBitmap.Copy();
        var gifSnaps = _gifStamps.Select(s => (s.Rect, s.Asset)).ToList();
        _history.Add((copy, gifSnaps));
    }

    public void Undo()
    {
        if (_history.Count == 0) return;

        var (prevInk, prevGifs) = _history[^1];
        _history.RemoveAt(_history.Count - 1);

        _inkBitmap?.Dispose();
        _inkBitmap = prevInk;

        _gifStamps.Clear();
        long now = _animClock.ElapsedMilliseconds;
        foreach (var (rect, asset) in prevGifs)
        {
            _gifStamps.Add(new AnimatedGifStamp(rect, asset, now));
        }

        InvalidateVisual();
    }

    public void Clear()
    {
        SaveUndoState();
        EnsureInkBitmap();
        if (_inkBitmap != null)
        {
            using var canvas = new SKCanvas(_inkBitmap);
            canvas.Clear(SKColors.Transparent);
        }
        _gifStamps.Clear();
        InvalidateVisual();
    }

    public void StampText(Point pt, string text)
    {
        if (string.IsNullOrWhiteSpace(text)) return;

        SaveUndoState();
        EnsureInkBitmap();
        if (_inkBitmap == null) return;

        using var canvas = new SKCanvas(_inkBitmap);
        float fontSize = Math.Max(18f, PenWidth * 4f + 6f);
        var typeface = SKTypeface.FromFamilyName(
            OperatingSystem.IsMacOS() ? "Helvetica Neue" :
            OperatingSystem.IsWindows() ? "Segoe UI" : "Sans Serif",
            SKFontStyle.Bold);

        using var shadowPaint = new SKPaint
        {
            Color = new SKColor(0, 0, 0, 210),
            IsAntialias = true,
            TextSize = fontSize,
            Typeface = typeface
        };
        using var textPaint = new SKPaint
        {
            Color = PenColor,
            IsAntialias = true,
            TextSize = fontSize,
            Typeface = typeface
        };

        float tx = (float)pt.X;
        float ty = (float)pt.Y + fontSize;
        canvas.DrawText(text, tx + 2, ty + 2, shadowPaint);
        canvas.DrawText(text, tx, ty, textPaint);
        InvalidateVisual();
    }

    private float GetStampMaxDimension() => (int)PenWidth switch
    {
        <= 3 => 140f,
        <= 5 => 240f,
        <= 8 => 360f,
        _ => 520f
    };

    private float GetEmojiPixelSize() => (int)PenWidth switch
    {
        <= 3 => 40f,
        <= 5 => 64f,
        <= 8 => 96f,
        _ => 144f
    };

    private static SKSize ScaleKeepingAspect(float srcW, float srcH, float maxDim)
    {
        if (srcW <= 0 || srcH <= 0) return new SKSize(maxDim, maxDim);
        float scale = Math.Min(maxDim / srcW, maxDim / srcH);
        return new SKSize(srcW * scale, srcH * scale);
    }

    private static SKRect NormalizedRect(SKPoint a, SKPoint b) =>
        new(Math.Min(a.X, b.X), Math.Min(a.Y, b.Y), Math.Max(a.X, b.X), Math.Max(a.Y, b.Y));

    protected override void OnPointerPressed(PointerPressedEventArgs e)
    {
        base.OnPointerPressed(e);
        if (!DrawingEnabled) return;

        var props = e.GetCurrentPoint(this).Properties;
        if (!props.IsLeftButtonPressed) return;

        var pos = e.GetPosition(this);
        var pt = new SKPoint((float)pos.X, (float)pos.Y);

        if (ActiveTool == "text")
        {
            TextPlacementRequested?.Invoke(pos);
            return;
        }

        if (ActiveTool == "image")
        {
            if (LoadedImage == null)
            {
                ImageSelectionRequested?.Invoke();
                return;
            }
            SaveUndoState();
            _shapeStart = pt;
            _shapeCurrent = pt;
            InvalidateVisual();
            return;
        }

        if (ActiveTool == "emoji")
        {
            if (string.IsNullOrEmpty(SelectedEmoji))
            {
                EmojiSelectionRequested?.Invoke();
                return;
            }
            SaveUndoState();
            _shapeStart = pt;
            _shapeCurrent = pt;
            InvalidateVisual();
            return;
        }

        if (ActiveTool == "gif")
        {
            if (LoadedGif == null)
            {
                GifSelectionRequested?.Invoke();
                return;
            }
            SaveUndoState();
            _shapeStart = pt;
            _shapeCurrent = pt;
            InvalidateVisual();
            return;
        }

        if (ActiveTool is "line" or "arrow" or "rect" or "ellipse")
        {
            SaveUndoState();
            _shapeStart = pt;
            _shapeCurrent = pt;
            InvalidateVisual();
            return;
        }

        SaveUndoState();
        _lastPoint = pt;
        DrawSegment(pt, pt);
    }

    protected override void OnPointerMoved(PointerEventArgs e)
    {
        base.OnPointerMoved(e);
        var pos = e.GetPosition(this);
        var pt = new SKPoint((float)pos.X, (float)pos.Y);
        _hoverPos = pt;

        if (!DrawingEnabled) return;

        var props = e.GetCurrentPoint(this).Properties;
        if (!props.IsLeftButtonPressed)
        {
            if ((ActiveTool == "image" && LoadedImage != null) ||
                (ActiveTool == "emoji" && !string.IsNullOrEmpty(SelectedEmoji)) ||
                (ActiveTool == "gif" && LoadedGif != null))
            {
                InvalidateVisual();
            }
            return;
        }

        if (ActiveTool is "line" or "arrow" or "rect" or "ellipse" or "image" or "emoji" or "gif" && _shapeStart.HasValue)
        {
            _shapeCurrent = pt;
            InvalidateVisual();
        }
        else if (ActiveTool is "pen" or "highlighter" or "eraser" && _lastPoint.HasValue)
        {
            DrawSegment(_lastPoint.Value, pt);
            _lastPoint = pt;
        }
    }

    protected override void OnPointerReleased(PointerReleasedEventArgs e)
    {
        base.OnPointerReleased(e);
        if (!DrawingEnabled) return;

        if (_shapeStart.HasValue && _shapeCurrent.HasValue)
        {
            var start = _shapeStart.Value;
            var current = _shapeCurrent.Value;

            if (ActiveTool is "line" or "arrow" or "rect" or "ellipse")
            {
                EnsureInkBitmap();
                if (_inkBitmap != null)
                {
                    using var canvas = new SKCanvas(_inkBitmap);
                    RenderShape(canvas, ActiveTool, start, current);
                }
            }
            else if (ActiveTool == "image" && LoadedImage != null)
            {
                EnsureInkBitmap();
                if (_inkBitmap != null)
                {
                    using var canvas = new SKCanvas(_inkBitmap);
                    var rect = NormalizedRect(start, current);
                    if (rect.Width <= 15 || rect.Height <= 15)
                    {
                        var sz = ScaleKeepingAspect(LoadedImage.Width, LoadedImage.Height, GetStampMaxDimension());
                        rect = new SKRect(start.X - sz.Width / 2f, start.Y - sz.Height / 2f,
                                          start.X + sz.Width / 2f, start.Y + sz.Height / 2f);
                    }
                    using var paint = new SKPaint { FilterQuality = SKFilterQuality.High, IsAntialias = true };
                    canvas.DrawBitmap(LoadedImage, rect, paint);
                }
            }
            else if (ActiveTool == "emoji" && !string.IsNullOrEmpty(SelectedEmoji))
            {
                EnsureInkBitmap();
                if (_inkBitmap != null)
                {
                    using var canvas = new SKCanvas(_inkBitmap);
                    var rect = NormalizedRect(start, current);
                    if (rect.Width <= 20 || rect.Height <= 20)
                    {
                        float box = GetEmojiPixelSize();
                        rect = new SKRect(start.X - box / 2f, start.Y - box / 2f,
                                          start.X + box / 2f, start.Y + box / 2f);
                    }
                    RenderEmoji(canvas, SelectedEmoji, rect, 255);
                }
            }
            else if (ActiveTool == "gif" && LoadedGif != null)
            {
                var rect = NormalizedRect(start, current);
                if (rect.Width <= 20 || rect.Height <= 20)
                {
                    var sz = ScaleKeepingAspect(LoadedGif.Width, LoadedGif.Height, GetStampMaxDimension());
                    rect = new SKRect(start.X - sz.Width / 2f, start.Y - sz.Height / 2f,
                                      start.X + sz.Width / 2f, start.Y + sz.Height / 2f);
                }
                _gifStamps.Add(new AnimatedGifStamp(rect, LoadedGif, _animClock.ElapsedMilliseconds));
            }

            _shapeStart = null;
            _shapeCurrent = null;
            InvalidateVisual();
        }

        _lastPoint = null;
    }

    private void DrawSegment(SKPoint p1, SKPoint p2)
    {
        EnsureInkBitmap();
        if (_inkBitmap == null) return;

        using var canvas = new SKCanvas(_inkBitmap);
        using var paint = new SKPaint
        {
            IsAntialias = true,
            Style = SKPaintStyle.Stroke,
            StrokeCap = SKStrokeCap.Round,
            StrokeJoin = SKStrokeJoin.Round
        };

        if (ActiveTool == "eraser")
        {
            paint.BlendMode = SKBlendMode.Clear;
            paint.Color = SKColors.Transparent;
            paint.StrokeWidth = 32f;
        }
        else if (ActiveTool == "highlighter")
        {
            paint.Color = PenColor.WithAlpha(24);
            paint.StrokeWidth = 22f;
        }
        else
        {
            paint.Color = PenColor;
            paint.StrokeWidth = PenWidth;
        }

        canvas.DrawLine(p1, p2, paint);
        InvalidateVisual();
    }

    private void RenderShape(SKCanvas canvas, string shapeType, SKPoint p1, SKPoint p2)
    {
        using var paint = new SKPaint
        {
            Color = PenColor,
            StrokeWidth = PenWidth,
            IsAntialias = true,
            Style = SKPaintStyle.Stroke,
            StrokeCap = SKStrokeCap.Round,
            StrokeJoin = SKStrokeJoin.Round
        };

        switch (shapeType)
        {
            case "line":
                canvas.DrawLine(p1, p2, paint);
                break;
            case "rect":
                canvas.DrawRect(NormalizedRect(p1, p2), paint);
                break;
            case "ellipse":
                canvas.DrawOval(NormalizedRect(p1, p2), paint);
                break;
            case "arrow":
                canvas.DrawLine(p1, p2, paint);
                double angle = Math.Atan2(p2.Y - p1.Y, p2.X - p1.X);
                float headLen = Math.Max(14f, PenWidth * 4f);
                double headAng = Math.PI / 6.0;
                float ax1 = p2.X - headLen * (float)Math.Cos(angle - headAng);
                float ay1 = p2.Y - headLen * (float)Math.Sin(angle - headAng);
                float ax2 = p2.X - headLen * (float)Math.Cos(angle + headAng);
                float ay2 = p2.Y - headLen * (float)Math.Sin(angle + headAng);

                using (var path = new SKPath())
                {
                    path.MoveTo(p2);
                    path.LineTo(ax1, ay1);
                    path.LineTo(ax2, ay2);
                    path.Close();
                    paint.Style = SKPaintStyle.Fill;
                    canvas.DrawPath(path, paint);
                }
                break;
        }
    }

    private static void RenderEmoji(SKCanvas canvas, string emoji, SKRect rect, byte alpha)
    {
        float pxSize = Math.Max(16f, Math.Min(rect.Width, rect.Height) * 0.78f);
        var family = OperatingSystem.IsWindows() ? "Segoe UI Emoji"
            : OperatingSystem.IsMacOS() ? "Apple Color Emoji"
            : "Noto Color Emoji";
        using var typeface = SKTypeface.FromFamilyName(family) ?? SKTypeface.Default;
        using var paint = new SKPaint
        {
            Typeface = typeface,
            TextSize = pxSize,
            IsAntialias = true,
            Color = new SKColor(255, 255, 255, alpha),
            TextAlign = SKTextAlign.Center
        };

        var metrics = paint.FontMetrics;
        float centerY = rect.MidY - (metrics.Ascent + metrics.Descent) / 2f;
        canvas.DrawText(emoji, rect.MidX, centerY, paint);
    }

    public override void Render(DrawingContext context)
    {
        base.Render(context);
        EnsureInkBitmap();
        context.Custom(new CanvasDrawOp(this, new Rect(0, 0, Bounds.Width, Bounds.Height)));
    }

    private void RenderToSkia(SKCanvas canvas)
    {
        if (WhiteboardEnabled)
        {
            canvas.DrawColor(SKColors.White);
        }
        else if (DrawingEnabled)
        {
            // Keep 1/255 alpha tint in Draw Mode so Windows/macOS/Linux register pointer hits across the full screen
            canvas.DrawColor(new SKColor(0, 0, 0, 1));
        }

        if (!InkVisible) return;

        if (_inkBitmap != null)
        {
            canvas.DrawBitmap(_inkBitmap, 0, 0);
        }

        long nowMs = _animClock.ElapsedMilliseconds;
        if (_gifStamps.Count > 0)
        {
            using var imgPaint = new SKPaint { FilterQuality = SKFilterQuality.Medium, IsAntialias = true };
            foreach (var stamp in _gifStamps)
            {
                var frame = stamp.Asset.GetFrameAtElapsedMs(nowMs - stamp.StartMs);
                canvas.DrawBitmap(frame, stamp.Rect, imgPaint);
            }
        }

        // Live shape / stamp previews
        if (_shapeStart.HasValue && _shapeCurrent.HasValue && ActiveTool is "line" or "arrow" or "rect" or "ellipse")
        {
            RenderShape(canvas, ActiveTool, _shapeStart.Value, _shapeCurrent.Value);
        }
        else if (ActiveTool == "image" && LoadedImage != null)
        {
            DrawPreviewBitmap(canvas, LoadedImage, LoadedImage.Width, LoadedImage.Height);
        }
        else if (ActiveTool == "gif" && LoadedGif != null)
        {
            var frame = LoadedGif.GetFrameAtElapsedMs(nowMs);
            DrawPreviewBitmap(canvas, frame, LoadedGif.Width, LoadedGif.Height);
        }
        else if (ActiveTool == "emoji" && !string.IsNullOrEmpty(SelectedEmoji))
        {
            if (_shapeStart.HasValue && _shapeCurrent.HasValue)
            {
                var rect = NormalizedRect(_shapeStart.Value, _shapeCurrent.Value);
                if (rect.Width > 20 && rect.Height > 20)
                {
                    RenderEmoji(canvas, SelectedEmoji, rect, 215);
                    DrawDashedBorder(canvas, rect, 2f);
                }
            }
            else if (_hoverPos.HasValue && DrawingEnabled)
            {
                float box = GetEmojiPixelSize();
                var rect = new SKRect(_hoverPos.Value.X - box / 2f, _hoverPos.Value.Y - box / 2f,
                                      _hoverPos.Value.X + box / 2f, _hoverPos.Value.Y + box / 2f);
                RenderEmoji(canvas, SelectedEmoji, rect, 165);
                DrawDashedBorder(canvas, rect, 1f);
            }
        }
    }

    private void DrawPreviewBitmap(SKCanvas canvas, SKBitmap bmp, int srcW, int srcH)
    {
        if (_shapeStart.HasValue && _shapeCurrent.HasValue)
        {
            var rect = NormalizedRect(_shapeStart.Value, _shapeCurrent.Value);
            if (rect.Width > 18 && rect.Height > 18)
            {
                using var paint = new SKPaint { Color = new SKColor(255, 255, 255, 215), FilterQuality = SKFilterQuality.Medium };
                canvas.DrawBitmap(bmp, rect, paint);
                DrawDashedBorder(canvas, rect, 2f);
            }
        }
        else if (_hoverPos.HasValue && DrawingEnabled)
        {
            var sz = ScaleKeepingAspect(srcW, srcH, GetStampMaxDimension());
            var rect = new SKRect(_hoverPos.Value.X - sz.Width / 2f, _hoverPos.Value.Y - sz.Height / 2f,
                                  _hoverPos.Value.X + sz.Width / 2f, _hoverPos.Value.Y + sz.Height / 2f);
            using var paint = new SKPaint { Color = new SKColor(255, 255, 255, 165), FilterQuality = SKFilterQuality.Medium };
            canvas.DrawBitmap(bmp, rect, paint);
            DrawDashedBorder(canvas, rect, 1f);
        }
    }

    private static void DrawDashedBorder(SKCanvas canvas, SKRect rect, float strokeWidth)
    {
        using var dash = SKPathEffect.CreateDash([6f, 4f], 0);
        using var paint = new SKPaint
        {
            Color = SKColor.Parse("#38BDF8"),
            Style = SKPaintStyle.Stroke,
            StrokeWidth = strokeWidth,
            PathEffect = dash,
            IsAntialias = true
        };
        canvas.DrawRect(rect, paint);
    }

    private sealed class CanvasDrawOp : ICustomDrawOperation
    {
        private readonly DrawingCanvasControl _owner;
        public Rect Bounds { get; }

        public CanvasDrawOp(DrawingCanvasControl owner, Rect bounds)
        {
            _owner = owner;
            Bounds = bounds;
        }

        public void Dispose() { }
        public bool HitTest(Point p) => Bounds.Contains(p);
        public bool Equals(ICustomDrawOperation? other) => false;

        public void Render(ImmediateDrawingContext context)
        {
            var leaseFeature = context.TryGetFeature<ISkiaSharpApiLeaseFeature>();
            if (leaseFeature == null) return;
            using var lease = leaseFeature.Lease();
            _owner.RenderToSkia(lease.SkCanvas);
        }
    }
}
