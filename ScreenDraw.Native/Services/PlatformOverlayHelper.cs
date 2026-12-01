using System.Runtime.InteropServices;
using Avalonia.Controls;

namespace ScreenDraw.Services;

/// <summary>
/// Cross-platform native overlay helpers for Windows (Win32), macOS (AppKit/ObjC), and Linux (X11).
/// Handles click-through toggling so Cursor Mode passes mouse events directly to underlying apps.
/// </summary>
public static class PlatformOverlayHelper
{
    public static string OsBadge =>
        OperatingSystem.IsWindows() ? "WIN" :
        OperatingSystem.IsMacOS() ? "MAC" : "LINUX";

    public static string OsDisplayName =>
        OperatingSystem.IsWindows() ? "Windows" :
        OperatingSystem.IsMacOS() ? "macOS" : "Linux";

    public static void SetClickThrough(Window window, bool clickThrough)
    {
        var handle = window.TryGetPlatformHandle();
        if (handle == null || handle.Handle == IntPtr.Zero)
            return;

        if (OperatingSystem.IsWindows())
        {
            SetWindowsClickThrough(handle.Handle, clickThrough);
        }
        else if (OperatingSystem.IsMacOS())
        {
            SetMacOsClickThrough(handle.Handle, clickThrough);
        }
        else if (OperatingSystem.IsLinux())
        {
            SetLinuxX11ClickThrough(handle.Handle, clickThrough);
        }
    }

    public static void ConfigureOverlayWindow(Window window)
    {
        var handle = window.TryGetPlatformHandle();
        if (handle == null || handle.Handle == IntPtr.Zero)
            return;

        if (OperatingSystem.IsMacOS())
        {
            ConfigureMacOsOverlay(handle.Handle);
        }
    }

    #region Windows (Win32)

    private const int GWL_EXSTYLE = -20;
    private const int WS_EX_LAYERED = 0x00080000;
    private const int WS_EX_TRANSPARENT = 0x00000020;
    private const uint SWP_NOSIZE = 0x0001;
    private const uint SWP_NOMOVE = 0x0002;
    private const uint SWP_NOACTIVATE = 0x0010;
    private const uint SWP_FRAMECHANGED = 0x0020;
    private static readonly IntPtr HWND_TOPMOST = new(-1);

    [DllImport("user32.dll", EntryPoint = "GetWindowLongPtrW", SetLastError = true)]
    private static extern IntPtr GetWindowLongPtr64(IntPtr hWnd, int nIndex);

    [DllImport("user32.dll", EntryPoint = "GetWindowLongW", SetLastError = true)]
    private static extern IntPtr GetWindowLong32(IntPtr hWnd, int nIndex);

    [DllImport("user32.dll", EntryPoint = "SetWindowLongPtrW", SetLastError = true)]
    private static extern IntPtr SetWindowLongPtr64(IntPtr hWnd, int nIndex, IntPtr dwNewLong);

    [DllImport("user32.dll", EntryPoint = "SetWindowLongW", SetLastError = true)]
    private static extern IntPtr SetWindowLong32(IntPtr hWnd, int nIndex, IntPtr dwNewLong);

    [DllImport("user32.dll", SetLastError = true)]
    private static extern bool SetWindowPos(
        IntPtr hWnd, IntPtr hWndInsertAfter, int X, int Y, int cx, int cy, uint uFlags);

    private static IntPtr GetWindowLongPtr(IntPtr hWnd, int nIndex) =>
        IntPtr.Size == 8 ? GetWindowLongPtr64(hWnd, nIndex) : GetWindowLong32(hWnd, nIndex);

    private static IntPtr SetWindowLongPtr(IntPtr hWnd, int nIndex, IntPtr dwNewLong) =>
        IntPtr.Size == 8 ? SetWindowLongPtr64(hWnd, nIndex, dwNewLong) : SetWindowLong32(hWnd, nIndex, dwNewLong);

    private static void SetWindowsClickThrough(IntPtr hwnd, bool clickThrough)
    {
        try
        {
            long style = GetWindowLongPtr(hwnd, GWL_EXSTYLE).ToInt64();
            if (clickThrough)
                style |= WS_EX_LAYERED | WS_EX_TRANSPARENT;
            else
                style = (style | WS_EX_LAYERED) & ~WS_EX_TRANSPARENT;

            SetWindowLongPtr(hwnd, GWL_EXSTYLE, new IntPtr(style));
            SetWindowPos(hwnd, HWND_TOPMOST, 0, 0, 0, 0, SWP_NOSIZE | SWP_NOMOVE | SWP_NOACTIVATE | SWP_FRAMECHANGED);
        }
        catch
        {
            // Ignore Win32 interop failures
        }
    }

    #endregion

    #region macOS (AppKit / Objective-C Runtime)

    [DllImport("/usr/lib/libobjc.dylib", EntryPoint = "sel_registerName")]
    private static extern IntPtr SelRegisterName(string name);

    [DllImport("/usr/lib/libobjc.dylib", EntryPoint = "objc_msgSend")]
    private static extern void ObjcMsgSendBool(IntPtr receiver, IntPtr selector, [MarshalAs(UnmanagedType.I1)] bool arg);

    [DllImport("/usr/lib/libobjc.dylib", EntryPoint = "objc_msgSend")]
    private static extern void ObjcMsgSendLong(IntPtr receiver, IntPtr selector, long arg);

    private static void SetMacOsClickThrough(IntPtr nsWindow, bool clickThrough)
    {
        try
        {
            var sel = SelRegisterName("setIgnoresMouseEvents:");
            ObjcMsgSendBool(nsWindow, sel, clickThrough);
        }
        catch
        {
            // Ignore ObjC interop failures
        }
    }

    private static void ConfigureMacOsOverlay(IntPtr nsWindow)
    {
        try
        {
            // Allow overlay to appear over full-screen apps and across all Spaces
            // NSWindowCollectionBehaviorCanJoinAllSpaces (1 << 0) | NSWindowCollectionBehaviorFullScreenAuxiliary (1 << 8)
            var selBehavior = SelRegisterName("setCollectionBehavior:");
            ObjcMsgSendLong(nsWindow, selBehavior, (1L << 0) | (1L << 8));

            // Raise above normal windows (NSStatusWindowLevel = 25)
            var selLevel = SelRegisterName("setLevel:");
            ObjcMsgSendLong(nsWindow, selLevel, 25L);
        }
        catch
        {
            // Ignore ObjC interop failures
        }
    }

    #endregion

    #region Linux (X11 Shape Extension)

    private const int ShapeInput = 2;
    private const int ShapeSet = 0;

    [StructLayout(LayoutKind.Sequential)]
    private struct XRectangle
    {
        public short x, y;
        public ushort width, height;
    }

    [DllImport("libX11.so.6")]
    private static extern IntPtr XOpenDisplay(IntPtr display);

    [DllImport("libX11.so.6")]
    private static extern int XCloseDisplay(IntPtr display);

    [DllImport("libX11.so.6")]
    private static extern int XFlush(IntPtr display);

    [DllImport("libXext.so.6")]
    private static extern void XShapeCombineRectangles(
        IntPtr display, IntPtr dest, int destKind, int xOff, int yOff,
        XRectangle[]? rectangles, int nRects, int op, int ordering);

    [DllImport("libXext.so.6")]
    private static extern void XShapeCombineMask(
        IntPtr display, IntPtr dest, int destKind, int xOff, int yOff, IntPtr src, int op);

    private static void SetLinuxX11ClickThrough(IntPtr xid, bool clickThrough)
    {
        IntPtr display = IntPtr.Zero;
        try
        {
            display = XOpenDisplay(IntPtr.Zero);
            if (display == IntPtr.Zero) return;

            if (clickThrough)
            {
                // Empty input region makes the window completely click-through on X11
                XShapeCombineRectangles(display, xid, ShapeInput, 0, 0, Array.Empty<XRectangle>(), 0, ShapeSet, 0);
            }
            else
            {
                // Passing None (0) resets the input shape back to the full window bounds
                XShapeCombineMask(display, xid, ShapeInput, 0, 0, IntPtr.Zero, ShapeSet);
            }
            XFlush(display);
        }
        catch
        {
            // Wayland or missing libXext — gracefully ignore
        }
        finally
        {
            if (display != IntPtr.Zero)
            {
                try { XCloseDisplay(display); } catch { }
            }
        }
    }

    #endregion
}
