using Avalonia;
using Avalonia.Controls;
using Avalonia.Input;
using Avalonia.Layout;
using Avalonia.Media;
using Avalonia.Threading;
using ScreenDraw.Models;
using ScreenDraw.Services;

namespace ScreenDraw.Views;

public partial class SettingsWindow : Window
{
    private readonly GlobalHotkeyService _hotkeys;
    private AppConfig _workingConfig;
    private readonly Dictionary<string, Button> _bindButtons = new();
    private string? _listeningAction;

    public event Action<AppConfig>? ConfigSaved;
    public event Action<AppConfig>? CheckUpdatesRequested;

    private static readonly (string Key, string Label)[] Actions =
    [
        ("toggle_mode", "Draw / Cursor Mode:"),
        ("cycle_shape", "Cycle Shapes / Text:"),
        ("toggle_dock_hide", "Hide / Show Dock Only:"),
        ("size_down", "Decrease Size:"),
        ("size_up", "Increase Size:"),
        ("undo_stroke", "Undo Last Stroke:"),
        ("clear_canvas", "Clear Screen:"),
        ("toggle_hide", "Hide / Show Ink Only:"),
        ("toggle_app_hide", "Hide / Show App (Background):"),
        ("quit_app", "Quit Amazing Ink:")
    ];

    public SettingsWindow(AppConfig currentConfig, GlobalHotkeyService hotkeys)
    {
        InitializeComponent();
        _hotkeys = hotkeys;
        _workingConfig = currentConfig.Clone();

        Title = $"Amazing Ink v{App.AppVersion} ({PlatformOverlayHelper.OsDisplayName}) - Settings";
        UpdateHeader.Text = $"App Updates (Current: v{App.AppVersion}):";

        for (int row = 0; row < Actions.Length; row++)
        {
            var (actionKey, labelText) = Actions[row];
            var lbl = new TextBlock
            {
                Text = labelText,
                Foreground = SolidColorBrush.Parse("#E2E8F0"),
                FontSize = 13,
                FontWeight = FontWeight.SemiBold,
                VerticalAlignment = VerticalAlignment.Center,
                Margin = new Thickness(0, 3)
            };
            Grid.SetRow(lbl, row);
            Grid.SetColumn(lbl, 0);

            var btn = new Button
            {
                Content = _workingConfig.Binds.GetValueOrDefault(actionKey, "").ToUpperInvariant(),
                Width = 140,
                Margin = new Thickness(0, 3)
            };
            var captured = actionKey;
            btn.Click += (_, _) => StartListening(captured);
            Grid.SetRow(btn, row);
            Grid.SetColumn(btn, 1);

            _bindButtons[actionKey] = btn;
            KeybindsGrid.Children.Add(lbl);
            KeybindsGrid.Children.Add(btn);
        }

        _hotkeys.KeyCaptured += keyName => Dispatcher.UIThread.Post(() => OnHotkeyCaptured(keyName));

        ResetBtn.Click += (_, _) => ResetDefaults();
        SaveBtn.Click += (_, _) => SaveAndHide();
        CheckUpdateBtn.Click += (_, _) =>
        {
            if (_listeningAction != null) return;
            _hotkeys.IsPaused = false;
            _workingConfig.UpdateManifestUrl = (UpdateUrlInput.Text ?? "").Trim();
            _workingConfig.KlipyApiKey = (KlipyKeyInput.Text ?? "").Trim();
            _workingConfig.DismissedVersion = "";
            Hide();
            CheckUpdatesRequested?.Invoke(_workingConfig.Clone());
        };

        Closing += (_, e) =>
        {
            e.Cancel = true;
            _listeningAction = null;
            _hotkeys.IsCapturingNextKey = false;
            _hotkeys.IsPaused = false;
            Hide();
        };

        SyncFromConfig(currentConfig);
    }

    public void SyncFromConfig(AppConfig cfg)
    {
        _workingConfig = cfg.Clone();
        _listeningAction = null;
        _hotkeys.IsCapturingNextKey = false;
        foreach (var (k, btn) in _bindButtons)
        {
            btn.Background = SolidColorBrush.Parse("#262938");
            btn.Content = _workingConfig.Binds.GetValueOrDefault(k, "").ToUpperInvariant();
        }
        UpdateUrlInput.Text = _workingConfig.UpdateManifestUrl;
        KlipyKeyInput.Text = _workingConfig.KlipyApiKey;
    }

    private void StartListening(string actionKey)
    {
        if (_listeningAction != null) return;
        _listeningAction = actionKey;
        _hotkeys.IsPaused = true;
        _hotkeys.IsCapturingNextKey = true;

        var btn = _bindButtons[actionKey];
        btn.Content = "Press key / scroll...";
        btn.Background = SolidColorBrush.Parse("#D97706");
    }

    protected override void OnPointerWheelChanged(PointerWheelEventArgs e)
    {
        if (_listeningAction != null && Math.Abs(e.Delta.Y) > 0.01)
        {
            string wheelName = e.Delta.Y > 0 ? "wheel up" : "wheel down";
            _hotkeys.IsCapturingNextKey = false;
            OnHotkeyCaptured(wheelName);
            e.Handled = true;
            return;
        }
        base.OnPointerWheelChanged(e);
    }

    protected override void OnKeyDown(KeyEventArgs e)
    {
        if (_listeningAction != null)
        {
            var mapped = MapAvaloniaKey(e.Key);
            if (!string.IsNullOrEmpty(mapped))
            {
                _hotkeys.IsCapturingNextKey = false;
                OnHotkeyCaptured(mapped);
                e.Handled = true;
                return;
            }
        }
        base.OnKeyDown(e);
    }

    private void OnHotkeyCaptured(string keyName)
    {
        if (_listeningAction == null || !_bindButtons.TryGetValue(_listeningAction, out var btn))
            return;

        btn.Background = SolidColorBrush.Parse("#262938");
        if (!string.IsNullOrEmpty(keyName) && !string.Equals(keyName, "esc", StringComparison.OrdinalIgnoreCase))
        {
            _workingConfig.Binds[_listeningAction] = keyName.ToLowerInvariant();
        }
        btn.Content = _workingConfig.Binds[_listeningAction].ToUpperInvariant();
        _listeningAction = null;
        _hotkeys.IsPaused = false;
    }

    private static string MapAvaloniaKey(Key key) => key switch
    {
        Key.Insert => "insert",
        Key.Delete => "delete",
        Key.Home => "home",
        Key.End => "end",
        Key.PageUp => "page up",
        Key.PageDown => "page down",
        Key.Escape => "esc",
        Key.Space => "space",
        Key.OemOpenBrackets => "[",
        Key.OemCloseBrackets => "]",
        Key.OemMinus or Key.Subtract => "-",
        Key.OemPlus or Key.Add => "=",
        >= Key.F1 and <= Key.F12 => key.ToString().ToLowerInvariant(),
        >= Key.A and <= Key.Z => key.ToString().ToLowerInvariant(),
        >= Key.D0 and <= Key.D9 => ((char)('0' + (key - Key.D0))).ToString(),
        _ => ""
    };

    private void ResetDefaults()
    {
        if (_listeningAction != null) return;
        _workingConfig.Binds = AppConfig.DefaultBinds();
        foreach (var (k, btn) in _bindButtons)
            btn.Content = _workingConfig.Binds[k].ToUpperInvariant();
    }

    private void SaveAndHide()
    {
        if (_listeningAction != null) return;
        _hotkeys.IsPaused = false;
        _workingConfig.UpdateManifestUrl = (UpdateUrlInput.Text ?? "").Trim();
        _workingConfig.KlipyApiKey = (KlipyKeyInput.Text ?? "").Trim();
        Hide();
        ConfigSaved?.Invoke(_workingConfig.Clone());
    }
}
