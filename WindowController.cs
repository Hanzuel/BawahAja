using System.Runtime.InteropServices;

namespace BawahSaja;

public static class WindowController
{
    private const int SW_MINIMIZE = 6;
    private const int SW_RESTORE = 9;

    [DllImport("user32.dll")]
    private static extern IntPtr GetForegroundWindow();

    [DllImport("user32.dll")]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static extern bool IsIconic(IntPtr hWnd);

    [DllImport("user32.dll")]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static extern bool ShowWindow(IntPtr hWnd, int nCmdShow);

    [DllImport("user32.dll")]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static extern bool SetForegroundWindow(IntPtr hWnd);

    public static void ToggleWindow(IntPtr hWnd)
    {
        if (hWnd == IntPtr.Zero)
            return;

        if (IsIconic(hWnd))
        {
            ShowWindow(hWnd, SW_RESTORE);
            SetForegroundWindow(hWnd);
            return;
        }

        if (GetForegroundWindow() == hWnd)
        {
            ShowWindow(hWnd, SW_MINIMIZE);
            return;
        }

        SetForegroundWindow(hWnd);
    }
}