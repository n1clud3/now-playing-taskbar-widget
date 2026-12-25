using System.Diagnostics;
using System.Runtime.InteropServices;
using System.Text;

namespace NowPlayingWidget;

/// <summary>Brings the window of the player behind a track to the front.</summary>
internal static class PlayerWindow
{
    private delegate bool EnumProc(nint hwnd, nint param);

    [StructLayout(LayoutKind.Sequential, Pack = 4)]
    private struct PropertyKey { public Guid Format; public uint Id; }

    [ComImport, Guid("886D8EEB-8CF2-4446-8D02-CDBA1DBDCF99"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
    private interface IPropertyStore
    {
        void GetCount(out uint count);
        void GetAt(uint index, out PropertyKey key);
        void GetValue(ref PropertyKey key, nint variant);
    }

    [DllImport("user32.dll")] private static extern bool EnumWindows(EnumProc proc, nint param);
    [DllImport("user32.dll")] private static extern bool IsWindowVisible(nint hwnd);
    [DllImport("user32.dll")] private static extern bool IsIconic(nint hwnd);
    [DllImport("user32.dll")] private static extern bool ShowWindow(nint hwnd, int cmd);
    [DllImport("user32.dll")] private static extern uint GetWindowThreadProcessId(nint hwnd, out int pid);
    [DllImport("user32.dll", CharSet = CharSet.Unicode)] private static extern int GetWindowText(nint hwnd, StringBuilder text, int max);
    [DllImport("shell32.dll")] private static extern int SHGetPropertyStoreForWindow(nint hwnd, ref Guid iid, out IPropertyStore store);
    [DllImport("propsys.dll", CharSet = CharSet.Unicode)] private static extern int PropVariantToString(nint variant, StringBuilder text, int max);
    [DllImport("ole32.dll")] private static extern int PropVariantClear(nint variant);

    public static void Show(Track track)
    {
        try
        {
            // foobar2000 may be hidden in the tray, where only its own command can bring it back.
            if (track.Source.Contains("foobar2000", StringComparison.OrdinalIgnoreCase)
                && Process.GetProcessesByName("foobar2000").FirstOrDefault()?.MainModule?.FileName is { } exe)
            {
                Process.Start(exe, "/show");
                return;
            }
            nint hwnd = Find(track);
            if (hwnd != 0)
            {
                if (IsIconic(hwnd)) ShowWindow(hwnd, 9);
                Taskbar.SetForegroundWindow(hwnd);
            }
            else if (track.Source.Contains('!')) // Store app: activating it brings up its window.
            {
                Process.Start("explorer.exe", $"shell:AppsFolder\\{track.Source}");
            }
        }
        catch (Exception)
        {
            // The player closed, or runs elevated and cannot be reached.
        }
    }

    /// <summary>Best window of the player. With several browser windows, the one showing the track's tab.</summary>
    private static nint Find(Track track)
    {
        string processName = ProcessName(track.Source);
        nint best = 0;
        int bestScore = 0;
        EnumWindows((hwnd, _) =>
        {
            if (!IsWindowVisible(hwnd)) return true;
            var title = new StringBuilder(512);
            if (GetWindowText(hwnd, title, title.Capacity) == 0) return true;

            int score = string.Equals(GetAppId(hwnd), track.Source, StringComparison.OrdinalIgnoreCase) ? 2
                : IsProcess(hwnd, processName) ? 1 : 0;
            if (score == 0) return true;
            if (title.ToString().Contains(track.Title, StringComparison.OrdinalIgnoreCase)) score += 2;
            if (score > bestScore) (best, bestScore) = (hwnd, score);
            return true;
        }, 0);
        return best;
    }

    /// <summary>"vlc.exe" → vlc, "Chrome.UserData.Profile1" → Chrome. Firefox reports a hash instead of a name.</summary>
    private static string ProcessName(string source) =>
        source.StartsWith("308046B0AF4A39CB", StringComparison.OrdinalIgnoreCase) ? "firefox"
        : source.EndsWith(".exe", StringComparison.OrdinalIgnoreCase) ? source[(source.LastIndexOf('\\') + 1)..^4]
        : source.Split('.')[0];

    private static bool IsProcess(nint hwnd, string name)
    {
        GetWindowThreadProcessId(hwnd, out int pid);
        try
        {
            using var p = Process.GetProcessById(pid);
            return p.ProcessName.Equals(name, StringComparison.OrdinalIgnoreCase);
        }
        catch (ArgumentException)
        {
            return false; // Exited since the window was listed.
        }
    }

    private static string? GetAppId(nint hwnd)
    {
        var iid = typeof(IPropertyStore).GUID;
        if (SHGetPropertyStoreForWindow(hwnd, ref iid, out var store) != 0) return null;
        nint variant = Marshal.AllocCoTaskMem(24);
        try
        {
            Marshal.Copy(new byte[24], 0, variant, 24);
            var key = new PropertyKey { Format = new Guid("9F4C2855-9F79-4B39-A8D0-E1D42DE1D5F3"), Id = 5 };
            store.GetValue(ref key, variant);
            var text = new StringBuilder(256);
            return PropVariantToString(variant, text, text.Capacity) == 0 && text.Length > 0 ? text.ToString() : null;
        }
        catch (COMException)
        {
            return null;
        }
        finally
        {
            PropVariantClear(variant);
            Marshal.FreeCoTaskMem(variant);
            Marshal.ReleaseComObject(store);
        }
    }
}
