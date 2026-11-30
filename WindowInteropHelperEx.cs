using System.Runtime.InteropServices;
using System.Windows;
using System.Windows.Interop;
using System.Windows.Media;

namespace BawahSaja;

public static class WindowInteropHelperEx
{
    private const int GWL_EXSTYLE = -20;
    private const long WS_EX_TOOLWINDOW = 0x00000080L;
    private const long WS_EX_TRANSPARENT = 0x00000020L;

    [DllImport("user32.dll", EntryPoint = "GetWindowLongPtrW", SetLastError = true, ExactSpelling = true)]
    private static extern IntPtr GetWindowLongPtr64(IntPtr hWnd, int nIndex);

    [DllImport("user32.dll", EntryPoint = "SetWindowLongPtrW", SetLastError = true, ExactSpelling = true)]
    private static extern IntPtr SetWindowLongPtr64(IntPtr hWnd, int nIndex, IntPtr dwNewLong);

    [DllImport("user32.dll", EntryPoint = "GetWindowLongW", SetLastError = true, ExactSpelling = true)]
    private static extern int GetWindowLong32(IntPtr hWnd, int nIndex);

    [DllImport("user32.dll", EntryPoint = "SetWindowLongW", SetLastError = true, ExactSpelling = true)]
    private static extern int SetWindowLong32(IntPtr hWnd, int nIndex, int dwNewLong);

    [StructLayout(LayoutKind.Sequential)]
    private struct NativePoint
    {
        public int X;
        public int Y;
    }

    [DllImport("user32.dll")]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static extern bool GetCursorPos(out NativePoint point);

    private static IntPtr GetWindowLongAuto(IntPtr hWnd, int nIndex)
    {
        return IntPtr.Size == 8
            ? GetWindowLongPtr64(hWnd, nIndex)
            : new IntPtr(GetWindowLong32(hWnd, nIndex));
    }

    private static IntPtr SetWindowLongAuto(IntPtr hWnd, int nIndex, IntPtr dwNewLong)
    {
        return IntPtr.Size == 8
            ? SetWindowLongPtr64(hWnd, nIndex, dwNewLong)
            : new IntPtr(SetWindowLong32(hWnd, nIndex, dwNewLong.ToInt32()));
    }

    public static void HideFromAltTab(Window window)
    {
        var helper = new WindowInteropHelper(window);
        IntPtr hwnd = helper.Handle;
        if (hwnd == IntPtr.Zero)
            return;

        long currentStyle = GetWindowLongAuto(hwnd, GWL_EXSTYLE).ToInt64();
        long updatedStyle = currentStyle | WS_EX_TOOLWINDOW;
        SetWindowLongAuto(hwnd, GWL_EXSTYLE, new IntPtr(updatedStyle));
    }

    public static void SetMouseInputTransparent(Window window, bool transparent)
    {
        IntPtr hwnd = new WindowInteropHelper(window).Handle;
        if (hwnd == IntPtr.Zero)
            return;

        long currentStyle = GetWindowLongAuto(hwnd, GWL_EXSTYLE).ToInt64();
        long updatedStyle = transparent
            ? currentStyle | WS_EX_TRANSPARENT
            : currentStyle & ~WS_EX_TRANSPARENT;
        if (updatedStyle != currentStyle)
            SetWindowLongAuto(hwnd, GWL_EXSTYLE, new IntPtr(updatedStyle));
    }

    public static bool TryGetCursorPositionInScreenDips(Visual visual, out Point position)
    {
        position = default;
        if (!GetCursorPos(out NativePoint nativePoint))
            return false;

        PresentationSource? source = PresentationSource.FromVisual(visual);
        CompositionTarget? target = source?.CompositionTarget;
        if (target is null)
            return false;

        position = target.TransformFromDevice.Transform(new Point(nativePoint.X, nativePoint.Y));
        return true;
    }
}