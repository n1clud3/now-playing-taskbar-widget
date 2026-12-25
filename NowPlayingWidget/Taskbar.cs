using System.Runtime.InteropServices;
using System.Text;
using System.Windows.Automation;

namespace NowPlayingWidget;

/// <summary>Where the primary taskbar is and how much of it is free. All values are physical pixels.</summary>
internal static class Taskbar
{
    [StructLayout(LayoutKind.Sequential)]
    public struct Rect { public int Left, Top, Right, Bottom; public readonly int Height => Bottom - Top; }

    [StructLayout(LayoutKind.Sequential)]
    private struct MonitorInfo { public int Size; public Rect Monitor, Work; public uint Flags; }

    public delegate void WinEventProc(nint hook, uint ev, nint hwnd, int obj, int child, uint thread, uint time);

    [DllImport("user32.dll", CharSet = CharSet.Unicode)] private static extern nint FindWindow(string cls, string? title);
    [DllImport("user32.dll", CharSet = CharSet.Unicode)] private static extern nint FindWindowEx(nint parent, nint after, string cls, string? title);
    [DllImport("user32.dll", CharSet = CharSet.Unicode)] private static extern int GetClassName(nint hwnd, StringBuilder text, int max);
    [DllImport("user32.dll")] private static extern bool GetWindowRect(nint hwnd, out Rect rect);
    [DllImport("user32.dll")] private static extern bool IsWindowVisible(nint hwnd);
    [DllImport("user32.dll")] private static extern nint GetForegroundWindow();
    [DllImport("user32.dll")] private static extern nint GetWindow(nint hwnd, uint cmd);
    [DllImport("user32.dll")] private static extern nint MonitorFromWindow(nint hwnd, uint flags);
    [DllImport("user32.dll")] private static extern bool GetMonitorInfo(nint monitor, ref MonitorInfo info);
    [DllImport("user32.dll")] public static extern uint GetDpiForWindow(nint hwnd);
    [DllImport("user32.dll", EntryPoint = "GetWindowLongPtrW")] public static extern nint GetWindowLongPtr(nint hwnd, int index);
    [DllImport("user32.dll", EntryPoint = "SetWindowLongPtrW")] public static extern nint SetWindowLongPtr(nint hwnd, int index, nint value);
    [DllImport("user32.dll")] public static extern bool SetWindowPos(nint hwnd, nint after, int x, int y, int w, int h, uint flags);
    [DllImport("user32.dll")] public static extern bool SetForegroundWindow(nint hwnd);
    [DllImport("user32.dll")] public static extern nint SetWinEventHook(uint min, uint max, nint mod, WinEventProc proc, uint pid, uint tid, uint flags);

    public static nint Handle => FindWindow("Shell_TrayWnd", null);

    public static bool TryGetBounds(nint bar, out Rect bounds, out int trayLeft)
    {
        trayLeft = 0;
        if (!GetWindowRect(bar, out bounds) || !IsWindowVisible(bar)) return false;
        nint tray = FindWindowEx(bar, 0, "TrayNotifyWnd", null);
        if (tray == 0 || !GetWindowRect(tray, out var t)) return false;
        trayLeft = t.Left;
        return true;
    }

    /// <summary>True while auto-hide has slid the taskbar off the screen.</summary>
    public static bool IsHidden(nint bar, in Rect bounds)
    {
        var m = GetMonitor(bar);
        return bounds.Top + bounds.Height / 2 >= m.Bottom;
    }

    /// <summary>True when a borderless window (game, video, F11) covers the taskbar's monitor.</summary>
    public static bool IsCoveredByFullscreen(nint bar)
    {
        nint fg = GetForegroundWindow();
        if (fg == 0 || MonitorFromWindow(fg, 2) != MonitorFromWindow(bar, 2)) return false;

        const long caption = 0x00C00000;
        if ((GetWindowLongPtr(fg, -16) & caption) == caption) return false;

        var name = new StringBuilder(128);
        GetClassName(fg, name, name.Capacity);
        // Desktop, Start, search, Task View: full-size windows that leave the taskbar visible.
        if (name.ToString() is "Progman" or "WorkerW" or "Shell_TrayWnd" or "Windows.UI.Core.CoreWindow"
            or "XamlExplorerHostIslandWindow" or "ForegroundStaging") return false;

        GetWindowRect(fg, out var r);
        var m = GetMonitor(bar);
        return r.Left <= m.Left && r.Top <= m.Top && r.Right >= m.Right && r.Bottom >= m.Bottom;
    }

    public static bool IsAbove(nint hwnd, nint bar)
    {
        for (nint h = GetWindow(bar, 3); h != 0; h = GetWindow(h, 3))
            if (h == hwnd) return true;
        return false;
    }

    /// <summary>Right edge of the last app button. Slow-ish (UI Automation): call off the UI thread.</summary>
    public static int? FindButtonsRight(nint bar, int trayLeft)
    {
        try
        {
            var buttons = AutomationElement.FromHandle(bar).FindAll(TreeScope.Descendants,
                new PropertyCondition(AutomationElement.ControlTypeProperty, ControlType.Button));
            double right = 0;
            foreach (AutomationElement b in buttons)
            {
                var r = b.Current.BoundingRectangle;
                if (!r.IsEmpty && r.Right <= trayLeft + 2) right = Math.Max(right, r.Right);
            }
            return right > 0 ? (int)right : null;
        }
        catch (Exception)
        {
            return null; // Explorer is restarting or rearranging its buttons; try again next time.
        }
    }

    private static Rect GetMonitor(nint hwnd)
    {
        var info = new MonitorInfo { Size = Marshal.SizeOf<MonitorInfo>() };
        GetMonitorInfo(MonitorFromWindow(hwnd, 2), ref info);
        return info.Monitor;
    }
}
