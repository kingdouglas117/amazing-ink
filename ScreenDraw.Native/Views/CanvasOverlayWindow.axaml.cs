using Avalonia;
using Avalonia.Controls;
using Avalonia.Input;
using Avalonia.Media;
using ScreenDraw.Services;

namespace ScreenDraw.Views;

public partial class CanvasOverlayWindow : Window
{
    private Point _pendingTextPoint;
    public event Action<bool>? TextInputActiveChanged;

    public CanvasOverlayWindow()
    {
        InitializeComponent();

        Opened += (_, _) =>
        {
            SpanAllMonitors();
            PlatformOverlayHelper.ConfigureOverlayWindow(this);
            PlatformOverlayHelper.SetClickThrough(this, !DrawingCanvas.DrawingEnabled);
        };

        DrawingCanvas.TextPlacementRequested += OnTextPlacementRequested;
        InlineStampBtn.Click += (_, _) => CommitInlineText();
        InlineCancelBtn.Click += (_, _) => CancelInlineText();
        InlineTextBox.KeyDown += (_, e) =>
        {
            if (e.Key == Key.Enter)
            {
                CommitInlineText();
                e.Handled = true;
            }
            else if (e.Key == Key.Escape)
            {
                CancelInlineText();
                e.Handled = true;
            }
        };
    }

    public void SpanAllMonitors()
    {
        var screens = Screens.All;
        if (screens.Count == 0) return;

        int minX = screens.Min(s => s.Bounds.X);
        int minY = screens.Min(s => s.Bounds.Y);
        int maxX = screens.Max(s => s.Bounds.X + s.Bounds.Width);
        int maxY = screens.Max(s => s.Bounds.Y + s.Bounds.Height);

        double scaling = Screens.Primary?.Scaling ?? 1.0;
        Position = new PixelPoint(minX, minY);
        Width = (maxX - minX) / scaling;
        Height = (maxY - minY) / scaling;
    }

    public void SetClickThrough(bool clickThrough)
    {
        DrawingCanvas.DrawingEnabled = !clickThrough;
        if (clickThrough && InlineTextFrame.IsVisible)
            CancelInlineText();

        PlatformOverlayHelper.SetClickThrough(this, clickThrough);
        DrawingCanvas.InvalidateVisual();
    }

    private void OnTextPlacementRequested(Point pt)
    {
        if (InlineTextFrame.IsVisible && !string.IsNullOrWhiteSpace(InlineTextBox.Text))
            CommitInlineText();

        _pendingTextPoint = pt;
        var c = DrawingCanvas.PenColor;
        var brush = new SolidColorBrush(Color.FromArgb(c.Alpha, c.Red, c.Green, c.Blue));
        InlineTextFrame.BorderBrush = brush;
        InlineTextBox.Foreground = brush;
        InlineTextBox.Text = "";

        Canvas.SetLeft(InlineTextFrame, Math.Max(8, pt.X));
        Canvas.SetTop(InlineTextFrame, Math.Max(8, pt.Y));
        InlineTextFrame.IsVisible = true;
        TextInputActiveChanged?.Invoke(true);
        Activate();
        InlineTextBox.Focus();
    }

    public void CommitInlineText()
    {
        var text = (InlineTextBox.Text ?? "").Trim();
        InlineTextFrame.IsVisible = false;
        TextInputActiveChanged?.Invoke(false);
        if (!string.IsNullOrEmpty(text))
        {
            DrawingCanvas.StampText(_pendingTextPoint, text);
        }
    }

    public void CancelInlineText()
    {
        if (!InlineTextFrame.IsVisible) return;
        InlineTextFrame.IsVisible = false;
        InlineTextBox.Text = "";
        TextInputActiveChanged?.Invoke(false);
    }
}
