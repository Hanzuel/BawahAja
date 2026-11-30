using System.ComponentModel;
using System.Diagnostics;
using System.Runtime.InteropServices;
using System.Text;

namespace BawahSaja;

public sealed record RunningAppInfo(IntPtr Handle, string Title, string ExePath);

public static class WindowTracker
{
    private delegate bool EnumWindowsProc(IntPtr hWnd, IntPtr lParam);

    [DllImport("user32.dll")]
    private static extern bool EnumWindows(EnumWindowsProc lpEnumFunc, IntPtr lParam);

    [DllImport("user32.dll")]
    private static extern bool IsWindowVisible(IntPtr hWnd);

    [DllImport("user32.dll", CharSet = CharSet.Unicode)]
    private static extern int GetWindowText(IntPtr hWnd, StringBuilder lpString, int nMaxCount);

    [DllImport("user32.dll", EntryPoint = "GetWindowTextLengthW", CharSet = CharSet.Unicode, ExactSpelling = true)]
    private static extern int GetWindowTextLength(IntPtr hWnd);

    [DllImport("user32.dll")]
    private static extern IntPtr GetWindow(IntPtr hWnd, uint uCmd);

    [DllImport("user32.dll", EntryPoint = "GetWindowLongW", ExactSpelling = true)]
    private static extern int GetWindowLong(IntPtr hWnd, int nIndex);

    [DllImport("user32.dll")]
    private static extern uint GetWindowThreadProcessId(IntPtr hWnd, out uint lpdwProcessId);

    private const uint GW_OWNER = 4;
    private const int GWL_EXSTYLE = -20;
    private const int WS_EX_TOOLWINDOW = 0x00000080;

    public static List<RunningAppInfo> GetRunningApps()
    {
        var results = new List<RunningAppInfo>();
        var seenPaths = new HashSet<string>(StringComparer.OrdinalIgnoreCase);

        EnumWindows((hWnd, _) =>
        {
            if (!IsWindowVisible(hWnd))
                return true;

            int length = GetWindowTextLength(hWnd);
            if (length == 0)
                return true;

            if (GetWindow(hWnd, GW_OWNER) != IntPtr.Zero)
                return true;

            int exStyle = GetWindowLong(hWnd, GWL_EXSTYLE);
            if ((exStyle & WS_EX_TOOLWINDOW) != 0)
                return true;

            var sb = new StringBuilder(length + 1);
            GetWindowText(hWnd, sb, sb.Capacity);
            string title = sb.ToString();

            // Abaikan beberapa overlay/sistem internal umum
            if (title is "Program Manager" or "BawahSaja")
                return true;

            GetWindowThreadProcessId(hWnd, out uint pid);
            if (pid == 0)
                return true;

            try
            {
                using var proc = Process.GetProcessById((int)pid);
                string? exePath = proc.MainModule?.FileName;
                if (!string.IsNullOrWhiteSpace(exePath) && seenPaths.Add(exePath))
                {
                    results.Add(new RunningAppInfo(hWnd, title, exePath));
                }
            }
            catch (Win32Exception)
            {
                // Windows can deny access to elevated or protected processes.
            }
            catch (InvalidOperationException)
            {
                // The process may exit while its window is being enumerated.
            }
            catch (ArgumentException)
            {
                // The process may exit between reading its window PID and opening it.
            }
            catch (NotSupportedException)
            {
                // Some process modules cannot be queried from this process architecture.
            }

            return true;
        }, IntPtr.Zero);

        return results;
    }
}