using Avalonia;
using Avalonia.Controls;
using Avalonia.Controls.ApplicationLifetimes;
using Avalonia.Input;
using Avalonia.Media;
using Avalonia.Platform.Storage;
using Avalonia.Threading;
using ScreenDraw.Models;
using ScreenDraw.Services;
using SkiaSharp;

namespace ScreenDraw.Views;

public partial class FloatingDockWindow : Window
{
    private readonly CanvasOverlayWindow _canvasWindow;
    private AppConfig _config;
    private readonly GlobalHotkeyService _hotkeys;
    private readonly Dictionary<string, Button> _toolButtons = new();
    private readonly Dictionary<float, Button> _sizeButtons = new();

    private static readonly (string ToolId, string Label, string Description)[] ShapeCycleTools =
    [
        ("line", "╱ Line", "Straight Line (Drag on screen)"),
        ("arrow", "↗ Arrow", "Arrow Pointer (Drag on screen)"),
        ("rect", "▭ Box", "Rectangle / Box (Drag on screen)"),
        ("ellipse", "◯ Circle", "Circle / Ellipse (Drag on screen)"),
        ("text", "🔤 Text", "Click anywhere on screen to type text")
    ];
    private int _shapeCycleIndex;

    private EmojiPickerWindow? _emojiPicker;
    private GifPickerWindow? _gifPicker;
    private SettingsWindow? _settingsWindow;
    private UpdateWindow? _updateWindow;
    private UpdateManifest? _latestUpdate;
    private TrayIcon? _trayIcon;
    private bool _appHiddenToBg;
    private bool _dockOnlyHidden;
    private bool _restoreDrawModeOnDockShow;

    public FloatingDockWindow(CanvasOverlayWindow canvasWindow)
    {
        InitializeComponent();
        _canvasWindow = canvasWindow;
        _config = AppConfig.Load();
        _hotkeys = new GlobalHotkeyService(_config.Binds);

        HandleLabel.Text = $"⠿ AMAZING INK v{App.AppVersion} ({PlatformOverlayHelper.OsBadge})";
        Position = new PixelPoint(60, 120);

        WireTools();
        WireColors();
        WireActions();
        WireCanvasCallbacks();

        // Allow dragging the dock by clicking anywhere on the card background or handle
        DockCard.PointerPressed += (_, e) =>
        {
            if (e.GetCurrentPoint(this).Properties.IsLeftButtonPressed)
                BeginMoveDrag(e);
        };

        PropertyChanged += (_, e) =>
        {
            if (e.Property == WindowStateProperty)
            {
                if (WindowState == WindowState.Minimized && !_appHiddenToBg)
                {
                    HideToBackground();
                }
            }
        };

        SetupTrayIcon();

        _hotkeys.ActionTriggered += action => Dispatcher.UIThread.Post(() => HandleHotkeyAction(action));
        _hotkeys.Start();

        UpdateButtonLabels();
        HighlightActiveTool();
        HighlightActiveSize();

        // Check for updates shortly after launch
        DispatcherTimer.RunOnce(() => _ = CheckForUpdatesAsync(manualTest: false), TimeSpan.FromMilliseconds(350));
    }

    private void WireTools()
    {
        _toolButtons["pen"] = PenBtn;
        _toolButtons["highlighter"] = HighBtn;
        _toolButtons["eraser"] = EraseBtn;
        _toolButtons["image"] = ImageBtn;
        _toolButtons["emoji"] = EmojiBtn;
        _toolButtons["gif"] = GifBtn;

        PenBtn.Click += (_, _) => SelectTool("pen");
        HighBtn.Click += (_, _) => SelectTool("highlighter");
        ShapeCycleBtn.Click += (_, _) => CycleShapeOrTextTool();
        EraseBtn.Click += (_, _) => SelectTool("eraser");

        UpdateShapeCycleButton();

        ImageBtn.Click += async (_, _) => await ChooseImageFileAsync();
        ClipBtn.Click += async (_, _) => await LoadClipboardImageAsync();
        EmojiBtn.Click += (_, _) => OpenEmojiPicker();
        GifBtn.Click += (_, _) => OpenGifPicker();

        _sizeButtons[3f] = SizeSBtn;
        _sizeButtons[5f] = SizeMBtn;
        _sizeButtons[8f] = SizeLBtn;
        _sizeButtons[12f] = SizeXLBtn;

        SizeSBtn.Click += (_, _) => SelectSize(3f);
        SizeMBtn.Click += (_, _) => SelectSize(5f);
        SizeLBtn.Click += (_, _) => SelectSize(8f);
        SizeXLBtn.Click += (_, _) => SelectSize(12f);
    }

    private void WireColors()
    {
        string[] palette = ["#FF3B30", "#FFCC00", "#34C759", "#007AFF", "#AF52DE", "#FFFFFF", "#111827"];
        foreach (var hex in palette)
        {
            var btn = new Button
            {
                Width = 24,
                Height = 24,
                Padding = new Thickness(0),
                CornerRadius = new CornerRadius(12),
                Background = SolidColorBrush.Parse(hex),
                BorderBrush = Brushes.White,
                BorderThickness = new Thickness(1),
                HorizontalAlignment = Avalonia.Layout.HorizontalAlignment.Center
            };
            var captured = hex;
            btn.Click += (_, _) => SelectColor(captured);
            ColorsRow.Children.Add(btn);
        }
    }

    private void WireActions()
    {
        ModeBtn.Click += (_, _) => ToggleMode();
        UndoBtn.Click += (_, _) => _canvasWindow.DrawingCanvas.Undo();
        ClearBtn.Click += (_, _) => _canvasWindow.DrawingCanvas.Clear();
        BoardBtn.Click += (_, _) => ToggleWhiteboard();
        HideBtn.Click += (_, _) => ToggleInkVisibility();
        DockHideBtn.Click += (_, _) => ToggleDockOnlyVisibility();
        BgHideBtn.Click += (_, _) => ToggleAppBackground();
        SettingsBtn.Click += (_, _) => OpenSettings();
        ExitBtn.Click += (_, _) => QuitApp();

        OpenUpdateBtn.Click += (_, _) => OpenUpdateWindow();
        DismissBannerBtn.Click += (_, _) =>
        {
            if (_latestUpdate != null)
                DismissUpdate(_latestUpdate.Version);
            else
                UpdateBanner.IsVisible = false;
        };
    }

    private void WireCanvasCallbacks()
    {
        _canvasWindow.TextInputActiveChanged += active => _hotkeys.IsPaused = active;
        _canvasWindow.DrawingCanvas.ImageSelectionRequested += () => _ = ChooseImageFileAsync();
        _canvasWindow.DrawingCanvas.EmojiSelectionRequested += OpenEmojiPicker;
        _canvasWindow.DrawingCanvas.GifSelectionRequested += OpenGifPicker;
    }

    private void HandleHotkeyAction(string action)
    {
        switch (action)
        {
            case "toggle_mode": ToggleMode(); break;
            case "cycle_shape": CycleShapeOrTextTool(); break;
            case "toggle_dock_hide": ToggleDockOnlyVisibility(); break;
            case "clear_canvas": _canvasWindow.DrawingCanvas.Clear(); break;
            case "undo_stroke": _canvasWindow.DrawingCanvas.Undo(); break;
            case "toggle_hide": ToggleInkVisibility(); break;
            case "toggle_app_hide": ToggleAppBackground(); break;
            case "quit_app": QuitApp(); break;
        }
    }

    private void SelectTool(string toolName)
    {
        _canvasWindow.CancelInlineText();
        _canvasWindow.DrawingCanvas.ActiveTool = toolName;
        HighlightActiveTool();
        if (!_canvasWindow.DrawingCanvas.DrawingEnabled)
            ToggleMode();
        _canvasWindow.DrawingCanvas.InvalidateVisual();
    }

    private void SelectSize(float widthVal)
    {
        _canvasWindow.DrawingCanvas.PenWidth = widthVal;
        HighlightActiveSize();
        _canvasWindow.DrawingCanvas.InvalidateVisual();
    }

    private void SelectColor(string hex)
    {
        _canvasWindow.DrawingCanvas.PenColor = SKColor.Parse(hex);
        if (_canvasWindow.DrawingCanvas.ActiveTool is "eraser" or "image" or "emoji" or "gif")
        {
            _canvasWindow.DrawingCanvas.ActiveTool = "pen";
            HighlightActiveTool();
        }
        if (!_canvasWindow.DrawingCanvas.DrawingEnabled)
            ToggleMode();
    }

    private void CycleShapeOrTextTool()
    {
        var currentEntry = ShapeCycleTools[_shapeCycleIndex];
        if (_canvasWindow.DrawingCanvas.ActiveTool == currentEntry.ToolId)
        {
            _shapeCycleIndex = (_shapeCycleIndex + 1) % ShapeCycleTools.Length;
            currentEntry = ShapeCycleTools[_shapeCycleIndex];
        }
        UpdateShapeCycleButton();
        SelectTool(currentEntry.ToolId);
    }

    private void UpdateShapeCycleButton()
    {
        var entry = ShapeCycleTools[_shapeCycleIndex];
        string keyLabel = GlobalHotkeyService.ShortKeyLabel(_config.Binds.GetValueOrDefault("cycle_shape", "f2"));
        ShapeCycleBtn.Content = $"{entry.Label} ↻";
        ToolTip.SetTip(ShapeCycleBtn, $"{entry.Description} ({keyLabel}) — Click or press {keyLabel} to cycle: Line → Arrow → Box → Circle → Text");
    }

    private void HighlightActiveTool()
    {
        string active = _canvasWindow.DrawingCanvas.ActiveTool;
        foreach (var (name, btn) in _toolButtons)
        {
            if (name == active)
            {
                btn.Background = SolidColorBrush.Parse("#0284C7");
                btn.BorderBrush = SolidColorBrush.Parse("#38BDF8");
            }
            else
            {
                btn.Background = SolidColorBrush.Parse("#262938");
                btn.BorderBrush = SolidColorBrush.Parse("#33FFFFFF");
            }
        }

        bool isShapeOrTextActive = ShapeCycleTools.Any(t => t.ToolId == active);
        if (isShapeOrTextActive)
        {
            ShapeCycleBtn.Background = SolidColorBrush.Parse("#0284C7");
            ShapeCycleBtn.BorderBrush = SolidColorBrush.Parse("#38BDF8");
        }
        else
        {
            ShapeCycleBtn.Background = SolidColorBrush.Parse("#262938");
            ShapeCycleBtn.BorderBrush = SolidColorBrush.Parse("#33FFFFFF");
        }
    }

    private void HighlightActiveSize()
    {
        foreach (var (w, btn) in _sizeButtons)
        {
            if (Math.Abs(w - _canvasWindow.DrawingCanvas.PenWidth) < 0.1f)
            {
                btn.Background = SolidColorBrush.Parse("#4F46E5");
                btn.BorderBrush = SolidColorBrush.Parse("#818CF8");
            }
            else
            {
                btn.Background = SolidColorBrush.Parse("#262938");
                btn.BorderBrush = SolidColorBrush.Parse("#33FFFFFF");
            }
        }
    }

    private void ToggleMode()
    {
        bool currentlyDrawing = _canvasWindow.DrawingCanvas.DrawingEnabled;
        _canvasWindow.SetClickThrough(currentlyDrawing);
        Activate();
        UpdateButtonLabels();
    }

    private void ToggleInkVisibility()
    {
        _canvasWindow.DrawingCanvas.InkVisible = !_canvasWindow.DrawingCanvas.InkVisible;
        UpdateButtonLabels();
        _canvasWindow.DrawingCanvas.InvalidateVisual();
    }

    private void SetupTrayIcon()
    {
        try
        {
            var menu = new NativeMenu();
            var dockItem = new NativeMenuItem("Show / Hide Floating Dock");
            dockItem.Click += (_, _) => Dispatcher.UIThread.Post(ToggleDockOnlyVisibility);
            var toggleItem = new NativeMenuItem("Show / Hide Entire App");
            toggleItem.Click += (_, _) => Dispatcher.UIThread.Post(ToggleAppBackground);
            var quitItem = new NativeMenuItem("Quit Amazing Ink");
            quitItem.Click += (_, _) => Dispatcher.UIThread.Post(QuitApp);
            menu.Add(dockItem);
            menu.Add(toggleItem);
            menu.Add(new NativeMenuItemSeparator());
            menu.Add(quitItem);

            _trayIcon = new TrayIcon
            {
                Icon = Icon,
                ToolTipText = "Amazing Ink — Click to show/hide",
                Menu = menu,
                IsVisible = true
            };
            _trayIcon.Clicked += (_, _) => Dispatcher.UIThread.Post(() =>
            {
                if (_dockOnlyHidden)
                    ToggleDockOnlyVisibility();
                else
                    ToggleAppBackground();
            });
        }
        catch
        {
            // Ignore tray setup errors on headless/restricted desktops
        }
    }

    private void ToggleWhiteboard()
    {
        bool nextState = !_canvasWindow.DrawingCanvas.WhiteboardEnabled;
        _canvasWindow.DrawingCanvas.WhiteboardEnabled = nextState;

        if (nextState)
        {
            // Switch white pen to black automatically so strokes are visible on the white board
            if (_canvasWindow.DrawingCanvas.PenColor == SKColors.White)
                _canvasWindow.DrawingCanvas.PenColor = SKColor.Parse("#111827");
            if (!_canvasWindow.DrawingCanvas.DrawingEnabled)
                ToggleMode();
        }

        UpdateButtonLabels();
        _canvasWindow.DrawingCanvas.InvalidateVisual();
    }

    private void ToggleDockOnlyVisibility()
    {
        if (_appHiddenToBg)
        {
            RestoreFromBackground();
            return;
        }

        if (!_dockOnlyHidden && IsVisible)
        {
            _dockOnlyHidden = true;
            _restoreDrawModeOnDockShow = _canvasWindow.DrawingCanvas.DrawingEnabled;
            _canvasWindow.CancelInlineText();
            _canvasWindow.SetClickThrough(true);
            UpdateButtonLabels();
            _settingsWindow?.Hide();
            _emojiPicker?.Hide();
            _gifPicker?.Hide();
            _updateWindow?.Hide();
            Hide();
        }
        else
        {
            _dockOnlyHidden = false;
            if (_restoreDrawModeOnDockShow)
            {
                _canvasWindow.SetClickThrough(false);
                _restoreDrawModeOnDockShow = false;
            }
            UpdateButtonLabels();
            Show();
            WindowState = WindowState.Normal;
            Activate();
        }
    }

    private void HideToBackground()
    {
        _appHiddenToBg = true;
        _dockOnlyHidden = false;
        _canvasWindow.CancelInlineText();
        _settingsWindow?.Hide();
        _emojiPicker?.Hide();
        _gifPicker?.Hide();
        _updateWindow?.Hide();
        _canvasWindow.Hide();
        Hide();
    }

    private void RestoreFromBackground()
    {
        _appHiddenToBg = false;
        _dockOnlyHidden = false;
        _canvasWindow.Show();
        _canvasWindow.SetClickThrough(!_canvasWindow.DrawingCanvas.DrawingEnabled);
        Show();
        WindowState = WindowState.Normal;
        Activate();
    }

    private void ToggleAppBackground()
    {
        if (!_appHiddenToBg && IsVisible && WindowState != WindowState.Minimized)
        {
            HideToBackground();
        }
        else
        {
            RestoreFromBackground();
        }
    }

    private void UpdateButtonLabels()
    {
        string mKey = GlobalHotkeyService.ShortKeyLabel(_config.Binds.GetValueOrDefault("toggle_mode", "insert"));
        string uKey = GlobalHotkeyService.ShortKeyLabel(_config.Binds.GetValueOrDefault("undo_stroke", "home"));
        string cKey = GlobalHotkeyService.ShortKeyLabel(_config.Binds.GetValueOrDefault("clear_canvas", "delete"));
        string hKey = GlobalHotkeyService.ShortKeyLabel(_config.Binds.GetValueOrDefault("toggle_hide", "page up"));
        string dKey = GlobalHotkeyService.ShortKeyLabel(_config.Binds.GetValueOrDefault("toggle_dock_hide", "f3"));
        string bgKey = GlobalHotkeyService.ShortKeyLabel(_config.Binds.GetValueOrDefault("toggle_app_hide", "page down"));

        if (_canvasWindow.DrawingCanvas.DrawingEnabled)
        {
            ModeBtn.Content = $"✏️ Draw Mode ({mKey})";
            ModeBtn.Background = SolidColorBrush.Parse("#2563EB");
        }
        else
        {
            ModeBtn.Content = $"🖱️ Cursor Mode ({mKey})";
            ModeBtn.Background = SolidColorBrush.Parse("#059669");
        }

        if (_canvasWindow.DrawingCanvas.WhiteboardEnabled)
        {
            BoardBtn.Content = "⬜ Board ON";
            BoardBtn.Background = SolidColorBrush.Parse("#F8FAFC");
            BoardBtn.Foreground = SolidColorBrush.Parse("#0F172A");
            BoardBtn.BorderBrush = SolidColorBrush.Parse("#38BDF8");
        }
        else
        {
            BoardBtn.Content = "⬜ Board";
            BoardBtn.Background = SolidColorBrush.Parse("#262938");
            BoardBtn.Foreground = SolidColorBrush.Parse("#F1F5F9");
            BoardBtn.BorderBrush = SolidColorBrush.Parse("#33FFFFFF");
        }

        UndoBtn.Content = $"↩ Undo ({uKey})";
        ClearBtn.Content = $"🗑️ Clear ({cKey})";
        string stateWord = _canvasWindow.DrawingCanvas.InkVisible ? "Hide Ink" : "Show Ink";
        HideBtn.Content = $"👁️ {stateWord} ({hKey})";
        ToolTip.SetTip(DockHideBtn, $"Hide floating dock only — keep drawings on screen ({dKey})");
        ToolTip.SetTip(BgHideBtn, $"Hide/Show entire app to background ({bgKey})");
        UpdateShapeCycleButton();
    }

    private async Task ChooseImageFileAsync()
    {
        _canvasWindow.CancelInlineText();
        _hotkeys.IsPaused = true;
        try
        {
            var files = await StorageProvider.OpenFilePickerAsync(new FilePickerOpenOptions
            {
                Title = "Select Image to Stamp on Screen",
                AllowMultiple = false,
                FileTypeFilter =
                [
                    new FilePickerFileType("Images") { Patterns = ["*.png", "*.jpg", "*.jpeg", "*.bmp", "*.webp", "*.gif"] }
                ]
            });

            if (files.Count > 0)
            {
                await using var stream = await files[0].OpenReadAsync();
                using var ms = new MemoryStream();
                await stream.CopyToAsync(ms);
                var bytes = ms.ToArray();

                if (files[0].Name.EndsWith(".gif", StringComparison.OrdinalIgnoreCase))
                {
                    var gif = AnimatedGifAsset.Decode(bytes);
                    if (gif != null)
                    {
                        _canvasWindow.DrawingCanvas.SetLoadedGif(gif);
                        SelectTool("gif");
                        return;
                    }
                }

                var bmp = SKBitmap.Decode(bytes);
                if (bmp != null)
                {
                    _canvasWindow.DrawingCanvas.LoadedImage?.Dispose();
                    _canvasWindow.DrawingCanvas.LoadedImage = bmp;
                    SelectTool("image");
                }
            }
            else if (_canvasWindow.DrawingCanvas.LoadedImage != null)
            {
                SelectTool("image");
            }
        }
        finally
        {
            _hotkeys.IsPaused = false;
        }
    }

    private async Task LoadClipboardImageAsync()
    {
        _canvasWindow.CancelInlineText();
        var bmp = await ClipboardImageHelper.TryGetClipboardImageAsync();
        if (bmp != null)
        {
            _canvasWindow.DrawingCanvas.LoadedImage?.Dispose();
            _canvasWindow.DrawingCanvas.LoadedImage = bmp;
            SelectTool("image");
        }
        else
        {
            await ChooseImageFileAsync();
        }
    }

    private PixelPoint PopupAnchorPoint() => new(Position.X + (int)Bounds.Width + 12, Position.Y);

    private void OpenEmojiPicker()
    {
        _canvasWindow.CancelInlineText();
        _gifPicker?.Hide();

        if (_emojiPicker == null)
        {
            _emojiPicker = new EmojiPickerWindow();
            _emojiPicker.EmojiSelected += emoji =>
            {
                _hotkeys.IsPaused = false;
                _canvasWindow.DrawingCanvas.SelectedEmoji = emoji;
                EmojiBtn.Content = $"{emoji} Emoji";
                SelectTool("emoji");
            };
            _emojiPicker.PickerClosed += () => _hotkeys.IsPaused = false;
        }

        if (_emojiPicker.IsVisible)
        {
            _emojiPicker.Hide();
            _hotkeys.IsPaused = false;
        }
        else
        {
            _hotkeys.IsPaused = true;
            _emojiPicker.Position = PopupAnchorPoint();
            _emojiPicker.Show();
            _emojiPicker.Activate();
        }
    }

    private void OpenGifPicker()
    {
        _canvasWindow.CancelInlineText();
        _emojiPicker?.Hide();

        if (_gifPicker == null)
        {
            _gifPicker = new GifPickerWindow(_config);
            _gifPicker.GifSelected += (asset, title) =>
            {
                _hotkeys.IsPaused = false;
                _canvasWindow.DrawingCanvas.SetLoadedGif(asset);
                ToolTip.SetTip(GifBtn, $"Active Klipy GIF: {title}\nClick or drag on screen to stamp!");
                SelectTool("gif");
            };
            _gifPicker.PickerClosed += () => _hotkeys.IsPaused = false;
        }

        if (_gifPicker.IsVisible)
        {
            _gifPicker.Hide();
            _hotkeys.IsPaused = false;
        }
        else
        {
            _hotkeys.IsPaused = true;
            _gifPicker.PrepareAndShow(PopupAnchorPoint());
        }
    }

    private void OpenSettings()
    {
        if (_settingsWindow == null)
        {
            _settingsWindow = new SettingsWindow(_config, _hotkeys);
            _settingsWindow.ConfigSaved += ApplyNewConfig;
            _settingsWindow.CheckUpdatesRequested += cfg =>
            {
                ApplyNewConfig(cfg);
                _ = CheckForUpdatesAsync(manualTest: true);
            };
        }

        _settingsWindow.SyncFromConfig(_config);
        _settingsWindow.Position = PopupAnchorPoint();
        _settingsWindow.Show();
        _settingsWindow.Activate();
    }

    private void ApplyNewConfig(AppConfig newCfg)
    {
        _config = newCfg;
        _config.Save();
        _hotkeys.UpdateBinds(_config.Binds);
        UpdateButtonLabels();
    }

    private async Task CheckForUpdatesAsync(bool manualTest)
    {
        var manifest = await UpdateService.CheckForUpdatesAsync(_config, manualTest);
        if (manifest == null) return;

        _latestUpdate = manifest;
        UpdateBannerLabel.Text = $"🚀 Update v{manifest.Version} Available!";
        UpdateBanner.IsVisible = true;
        if (manualTest)
            OpenUpdateWindow();
    }

    private void OpenUpdateWindow()
    {
        if (_latestUpdate == null) return;
        _updateWindow?.Close();
        _updateWindow = new UpdateWindow(_latestUpdate);
        _updateWindow.DismissRequested += DismissUpdate;
        _updateWindow.PerformUpdateRequested += PerformUpdateAsync;
        _updateWindow.Show();
        _updateWindow.Activate();
    }

    private void DismissUpdate(string version)
    {
        _config.DismissedVersion = version;
        _config.Save();
        UpdateBanner.IsVisible = false;
    }

    private async Task PerformUpdateAsync(UpdateManifest manifest, bool applyImmediately, Action<string> setStatus)
    {
        try
        {
            var stagedPath = await UpdateService.DownloadUpdateAsync(manifest);
            if (applyImmediately)
            {
                _config.PendingUpdatePath = "";
                _config.PendingUpdateVersion = "";
                _config.Save();
                var currentExe = Environment.ProcessPath;
                if (!string.IsNullOrEmpty(currentExe) && UpdateService.LaunchSelfSwap(stagedPath, currentExe))
                {
                    QuitApp();
                    return;
                }
                setStatus("Downloaded, but could not relaunch automatically.");
            }
            else
            {
                _config.PendingUpdatePath = stagedPath;
                _config.PendingUpdateVersion = manifest.Version;
                _config.DismissedVersion = manifest.Version;
                _config.Save();
                UpdateBannerLabel.Text = $"✅ v{manifest.Version} Queued (Next Launch)";
                _updateWindow?.Close();
            }
        }
        catch (Exception ex)
        {
            setStatus($"Update failed: {ex.Message}");
            _updateWindow?.EnableButtons();
        }
    }

    private void QuitApp()
    {
        _trayIcon?.Dispose();
        _hotkeys.Dispose();
        if (Application.Current?.ApplicationLifetime is IClassicDesktopStyleApplicationLifetime desktop)
        {
            desktop.Shutdown();
        }
        Environment.Exit(0);
    }
}
