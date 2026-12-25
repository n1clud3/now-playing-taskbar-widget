using Microsoft.Win32;

namespace NowPlayingWidget;

/// <summary>"Start with Windows" via the per-user Run key.</summary>
internal static class Autostart
{
    private const string RunKey = @"Software\Microsoft\Windows\CurrentVersion\Run";
    private const string Name = "NowPlayingWidget";

    public static bool Enabled
    {
        get
        {
            using var key = Registry.CurrentUser.OpenSubKey(RunKey);
            return key?.GetValue(Name) is not null;
        }
        set
        {
            using var key = Registry.CurrentUser.CreateSubKey(RunKey);
            if (value) key.SetValue(Name, $"\"{Environment.ProcessPath}\"");
            else key.DeleteValue(Name, false);
        }
    }

    /// <summary>Keeps the entry valid if the exe was moved or renamed since it was enabled.</summary>
    public static void RefreshPath()
    {
        const string oldName = "FoobarTaskbar"; // The app's name up to 1.1.0.
        using var key = Registry.CurrentUser.CreateSubKey(RunKey);
        bool hadOld = key.GetValue(oldName) is not null;
        if (hadOld || Enabled) Enabled = true;
        if (hadOld) key.DeleteValue(oldName, false);
    }
}
