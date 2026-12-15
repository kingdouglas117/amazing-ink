using SharpHook;
using SharpHook.Native;

namespace ScreenDraw.Services;

/// <summary>
/// Cross-platform global hotkey listener powered by SharpHook (libuiohook)
/// supporting Windows, macOS (requires Accessibility permission), and Linux.
/// </summary>
public sealed class GlobalHotkeyService : IDisposable
{
    private TaskPoolGlobalHook? _hook;
    private Dictionary<string, string> _binds;
    private bool _disposed;

    public bool IsPaused { get; set; }
    public bool IsCapturingNextKey { get; set; }
    public Func<bool>? ShouldAllowWheelHotkeys { get; set; }

    public event Action<string>? ActionTriggered;
    public event Action<string>? KeyCaptured;

    public GlobalHotkeyService(Dictionary<string, string> binds)
    {
        _binds = new Dictionary<string, string>(binds, StringComparer.OrdinalIgnoreCase);
    }

    public void UpdateBinds(Dictionary<string, string> binds)
    {
        _binds = new Dictionary<string, string>(binds, StringComparer.OrdinalIgnoreCase);
    }

    public void Start()
    {
        try
        {
            _hook = new TaskPoolGlobalHook();
            _hook.KeyPressed += OnKeyPressed;
            _hook.MouseWheel += OnMouseWheel;
            _ = _hook.RunAsync();
        }
        catch
        {
            // On macOS without Accessibility permission or restricted environments,
            // fall back gracefully (in-window hotkeys & dock buttons still work).
        }
    }

    private void OnMouseWheel(object? sender, MouseWheelHookEventArgs e)
    {
        if (e.Data.Rotation == 0)
            return;

        string wheelName = e.Data.Rotation > 0 ? "wheel up" : "wheel down";

        if (IsCapturingNextKey)
        {
            IsCapturingNextKey = false;
            KeyCaptured?.Invoke(wheelName);
            return;
        }

        if (IsPaused)
            return;

        if (ShouldAllowWheelHotkeys != null && !ShouldAllowWheelHotkeys())
            return;

        foreach (var kv in _binds)
        {
            if (string.Equals(kv.Value?.Trim(), wheelName, StringComparison.OrdinalIgnoreCase))
            {
                ActionTriggered?.Invoke(kv.Key);
                return;
            }
        }
    }

    private void OnKeyPressed(object? sender, KeyboardHookEventArgs e)
    {
        var keyName = MapKeyCode(e.Data.KeyCode);
        if (string.IsNullOrEmpty(keyName))
            return;

        if (IsCapturingNextKey)
        {
            IsCapturingNextKey = false;
            KeyCaptured?.Invoke(keyName);
            return;
        }

        if (IsPaused)
            return;

        foreach (var kv in _binds)
        {
            if (string.Equals(kv.Value?.Trim(), keyName, StringComparison.OrdinalIgnoreCase))
            {
                ActionTriggered?.Invoke(kv.Key);
                return;
            }
        }
    }

    public static string MapKeyCode(KeyCode code) => code switch
    {
        KeyCode.VcInsert => "insert",
        KeyCode.VcDelete => "delete",
        KeyCode.VcHome => "home",
        KeyCode.VcEnd => "end",
        KeyCode.VcPageUp => "page up",
        KeyCode.VcPageDown => "page down",
        KeyCode.VcEscape => "esc",
        KeyCode.VcSpace => "space",
        KeyCode.VcBackspace => "backspace",
        KeyCode.VcEnter => "enter",
        KeyCode.VcTab => "tab",
        KeyCode.VcOpenBracket => "[",
        KeyCode.VcCloseBracket => "]",
        KeyCode.VcMinus => "-",
        KeyCode.VcEquals => "=",
        KeyCode.VcNumPadSubtract => "-",
        KeyCode.VcNumPadAdd => "=",
        KeyCode.VcF1 => "f1",
        KeyCode.VcF2 => "f2",
        KeyCode.VcF3 => "f3",
        KeyCode.VcF4 => "f4",
        KeyCode.VcF5 => "f5",
        KeyCode.VcF6 => "f6",
        KeyCode.VcF7 => "f7",
        KeyCode.VcF8 => "f8",
        KeyCode.VcF9 => "f9",
        KeyCode.VcF10 => "f10",
        KeyCode.VcF11 => "f11",
        KeyCode.VcF12 => "f12",
        >= KeyCode.VcA and <= KeyCode.VcZ => ((char)('a' + (code - KeyCode.VcA))).ToString(),
        >= KeyCode.Vc0 and <= KeyCode.Vc9 => ((char)('0' + (code - KeyCode.Vc0))).ToString(),
        _ => ""
    };

    public static string ShortKeyLabel(string keyStr) => keyStr.Trim().ToLowerInvariant() switch
    {
        "insert" => "INS",
        "delete" => "DEL",
        "page up" => "PGUP",
        "page down" => "PGDN",
        "wheel up" => "WHL↑",
        "wheel down" => "WHL↓",
        _ => keyStr.Trim().ToUpperInvariant()
    };

    public void Dispose()
    {
        if (_disposed) return;
        _disposed = true;
        try
        {
            if (_hook != null)
            {
                _hook.KeyPressed -= OnKeyPressed;
                _hook.MouseWheel -= OnMouseWheel;
                _hook.Dispose();
                _hook = null;
            }
        }
        catch
        {
            // Ignore shutdown errors
        }
    }
}
