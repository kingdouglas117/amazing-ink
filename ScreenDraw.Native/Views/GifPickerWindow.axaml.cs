using System.Diagnostics;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Input;
using Avalonia.Layout;
using Avalonia.Media;
using Avalonia.Platform;
using Avalonia.Rendering.SceneGraph;
using Avalonia.Skia;
using Avalonia.Threading;
using ScreenDraw.Models;
using ScreenDraw.Services;
using SkiaSharp;

namespace ScreenDraw.Views;

public partial class GifPickerWindow : Window
{
    private readonly KlipyService _klipy = new();
    private readonly AppConfig _config;
    private readonly List<GifTileControl> _tiles = new();
    private readonly DispatcherTimer _previewTimer;
    private readonly Stopwatch _clock = Stopwatch.StartNew();
    private CancellationTokenSource? _searchCts;
    private bool _loadedOnce;

    public event Action<AnimatedGifAsset, string>? GifSelected;
    public event Action? PickerClosed;

    public GifPickerWindow(AppConfig config)
    {
        InitializeComponent();
        _config = config;

        _previewTimer = new DispatcherTimer { Interval = TimeSpan.FromMilliseconds(50) };
        _previewTimer.Tick += (_, _) =>
        {
            if (!IsVisible) return;
            foreach (var t in _tiles)
                t.InvalidateVisual();
        };
        _previewTimer.Start();

        SearchBtn.Click += async (_, _) => await RunQueryAsync(SearchInput.Text ?? "");
        SearchInput.KeyDown += async (_, e) =>
        {
            if (e.Key == Key.Enter)
            {
                e.Handled = true;
                await RunQueryAsync(SearchInput.Text ?? "");
            }
        };
        TrendingBtn.Click += async (_, _) =>
        {
            SearchInput.Text = "";
            await RunQueryAsync("");
        };
        KeyToggleBtn.Click += (_, _) =>
        {
            KeyInput.Text = GetApiKey();
            KeyPanel.IsVisible = !KeyPanel.IsVisible;
        };
        GetKeyBtn.Click += (_, _) => OpenUrl(KlipyService.DashboardUrl);
        SaveKeyBtn.Click += async (_, _) => await SaveApiKeyAsync();
        KeyInput.KeyDown += async (_, e) =>
        {
            if (e.Key == Key.Enter)
            {
                e.Handled = true;
                await SaveApiKeyAsync();
            }
        };

        Closing += (_, e) =>
        {
            e.Cancel = true;
            Hide();
            PickerClosed?.Invoke();
        };
    }

    private string GetApiKey()
    {
        var cfgKey = (_config.KlipyApiKey ?? "").Trim();
        return !string.IsNullOrEmpty(cfgKey)
            ? cfgKey
            : (Environment.GetEnvironmentVariable("KLIPY_API_KEY") ?? "").Trim();
    }

    public async void PrepareAndShow(PixelPoint nearPoint)
    {
        Position = nearPoint;
        var key = GetApiKey();
        KeyInput.Text = key;
        KeyPanel.IsVisible = string.IsNullOrEmpty(key);
        Show();
        Activate();

        if (!string.IsNullOrEmpty(key) && !_loadedOnce)
        {
            await RunQueryAsync("");
        }
        else if (string.IsNullOrEmpty(key))
        {
            StatusLabel.Text = "Enter your free Klipy API key above to browse GIFs.";
        }
    }

    private async Task SaveApiKeyAsync()
    {
        var newKey = (KeyInput.Text ?? "").Trim();
        if (string.IsNullOrEmpty(newKey))
        {
            StatusLabel.Text = "Please enter a valid Klipy API key.";
            return;
        }
        _config.KlipyApiKey = newKey;
        _config.Save();
        KeyPanel.IsVisible = false;
        StatusLabel.Text = "Klipy API key saved! Loading trending GIFs...";
        await RunQueryAsync("");
    }

    private void ClearGrid()
    {
        foreach (var t in _tiles)
            t.DisposeAsset();
        _tiles.Clear();
        GifGrid.Children.Clear();
    }

    private async Task RunQueryAsync(string query)
    {
        var key = GetApiKey();
        if (string.IsNullOrEmpty(key))
        {
            KeyPanel.IsVisible = true;
            StatusLabel.Text = "Enter your free Klipy API key above to browse GIFs.";
            return;
        }

        _searchCts?.Cancel();
        _searchCts = new CancellationTokenSource();
        var ct = _searchCts.Token;

        ClearGrid();
        var trimmed = query.Trim();
        StatusLabel.Text = string.IsNullOrEmpty(trimmed)
            ? "Loading trending Klipy GIFs..."
            : $"Searching Klipy for '{trimmed}'...";

        try
        {
            var items = await _klipy.FetchGifsAsync(key, trimmed, _config.KlipyCustomerId, 1, 18, ct);
            if (ct.IsCancellationRequested) return;

            if (items.Count == 0)
            {
                StatusLabel.Text = "No GIFs found. Try another search term!";
                return;
            }

            _loadedOnce = true;
            StatusLabel.Text = $"Showing {items.Count} Klipy GIFs — click one to stamp on screen:";

            foreach (var item in items)
            {
                var tile = new GifTileControl(item, _clock);
                var captured = item;
                tile.Clicked += async () => await DownloadAndSelectAsync(captured);
                _tiles.Add(tile);
                GifGrid.Children.Add(tile);
            }

            // Stream preview thumbnails in the background
            _ = Task.Run(async () =>
            {
                for (int i = 0; i < items.Count; i++)
                {
                    if (ct.IsCancellationRequested) return;
                    try
                    {
                        var bytes = await _klipy.DownloadBytesAsync(items[i].PreviewUrl, ct);
                        var asset = AnimatedGifAsset.Decode(bytes);
                        if (ct.IsCancellationRequested)
                        {
                            asset?.Dispose();
                            return;
                        }
                        int idx = i;
                        Dispatcher.UIThread.Post(() =>
                        {
                            if (!ct.IsCancellationRequested && idx < _tiles.Count)
                                _tiles[idx].SetAsset(asset);
                            else
                                asset?.Dispose();
                        });
                    }
                    catch
                    {
                        // Ignore individual preview errors
                    }
                }
            }, ct);
        }
        catch (OperationCanceledException)
        {
            // Superseded by newer search
        }
        catch (Exception ex)
        {
            StatusLabel.Text = $"⚠️ {ex.Message}";
            if (ex.Message.Contains("key", StringComparison.OrdinalIgnoreCase) ||
                ex.Message.Contains("401") || ex.Message.Contains("403"))
            {
                KeyPanel.IsVisible = true;
            }
        }
    }

    private async Task DownloadAndSelectAsync(KlipyGifItem item)
    {
        StatusLabel.Text = $"Downloading '{(item.Title.Length > 28 ? item.Title[..28] : item.Title)}'...";
        try
        {
            var bytes = await _klipy.DownloadBytesAsync(item.FullUrl);
            var asset = await Task.Run(() => AnimatedGifAsset.Decode(bytes));
            if (asset == null)
            {
                StatusLabel.Text = "⚠️ Could not decode GIF image.";
                return;
            }

            Hide();
            GifSelected?.Invoke(asset, item.Title);
        }
        catch (Exception ex)
        {
            StatusLabel.Text = $"⚠️ Failed to download GIF: {ex.Message}";
        }
    }

    private static void OpenUrl(string url)
    {
        try
        {
            Process.Start(new ProcessStartInfo { FileName = url, UseShellExecute = true });
        }
        catch
        {
            // Ignore browser launch errors
        }
    }

    private sealed class GifTileControl : Border
    {
        private readonly KlipyGifItem _item;
        private readonly Stopwatch _clock;
        private readonly TileCanvas _canvas;
        private AnimatedGifAsset? _asset;

        public event Action? Clicked;

        public GifTileControl(KlipyGifItem item, Stopwatch clock)
        {
            _item = item;
            _clock = clock;
            Width = 128;
            Height = 96;
            Margin = new Thickness(3);
            CornerRadius = new CornerRadius(8);
            Background = SolidColorBrush.Parse("#1E2230");
            BorderBrush = SolidColorBrush.Parse("#22FFFFFF");
            BorderThickness = new Thickness(1);
            Cursor = new Cursor(StandardCursorType.Hand);
            ToolTip.SetTip(this, item.Title);

            _canvas = new TileCanvas(this);
            Child = _canvas;

            PointerEntered += (_, _) => BorderBrush = SolidColorBrush.Parse("#38BDF8");
            PointerExited += (_, _) => BorderBrush = SolidColorBrush.Parse("#22FFFFFF");
            PointerPressed += (_, e) =>
            {
                if (e.GetCurrentPoint(this).Properties.IsLeftButtonPressed)
                    Clicked?.Invoke();
            };
        }

        public void SetAsset(AnimatedGifAsset? asset)
        {
            _asset?.Dispose();
            _asset = asset;
            _canvas.InvalidateVisual();
        }

        public void DisposeAsset()
        {
            _asset?.Dispose();
            _asset = null;
        }

        private sealed class TileCanvas : Control
        {
            private readonly GifTileControl _owner;
            public TileCanvas(GifTileControl owner) => _owner = owner;

            public override void Render(DrawingContext context)
            {
                base.Render(context);
                context.Custom(new TileDrawOp(_owner, new Rect(0, 0, Bounds.Width, Bounds.Height)));
            }

            private sealed class TileDrawOp : ICustomDrawOperation
            {
                private readonly GifTileControl _owner;
                public Rect Bounds { get; }
                public TileDrawOp(GifTileControl owner, Rect bounds) { _owner = owner; Bounds = bounds; }
                public void Dispose() { }
                public bool HitTest(Point p) => Bounds.Contains(p);
                public bool Equals(ICustomDrawOperation? other) => false;

                public void Render(ImmediateDrawingContext context)
                {
                    var leaseFeature = context.TryGetFeature<ISkiaSharpApiLeaseFeature>();
                    if (leaseFeature == null) return;
                    using var lease = leaseFeature.Lease();
                    var canvas = lease.SkCanvas;

                    var asset = _owner._asset;
                    if (asset == null)
                    {
                        using var p = new SKPaint
                        {
                            Color = SKColor.Parse("#64748B"),
                            TextSize = 11,
                            IsAntialias = true,
                            TextAlign = SKTextAlign.Center
                        };
                        canvas.DrawText("Loading...", (float)Bounds.Width / 2f, (float)Bounds.Height / 2f + 4, p);
                        return;
                    }

                    var frame = asset.GetFrameAtElapsedMs(_owner._clock.ElapsedMilliseconds);
                    float pad = 4f;
                    float availW = Math.Max(1f, (float)Bounds.Width - pad * 2);
                    float availH = Math.Max(1f, (float)Bounds.Height - pad * 2);
                    float scale = Math.Min(availW / frame.Width, availH / frame.Height);
                    float drawW = frame.Width * scale;
                    float drawH = frame.Height * scale;
                    float x = ((float)Bounds.Width - drawW) / 2f;
                    float y = ((float)Bounds.Height - drawH) / 2f;

                    using var imgPaint = new SKPaint { FilterQuality = SKFilterQuality.Medium, IsAntialias = true };
                    canvas.DrawBitmap(frame, new SKRect(x, y, x + drawW, y + drawH), imgPaint);
                }
            }
        }
    }
}
