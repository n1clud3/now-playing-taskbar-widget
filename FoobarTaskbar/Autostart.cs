using Microsoft.Win32;

namespace FoobarTaskbar;

/// <summary>"Start with Windows" via the per-user Run key.</summary>
internal static class Autostart
{
    private const string RunKey = @"Software\Microsoft\Windows\CurrentVersion\Run";
    private const string Name = "FoobarTaskbar";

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

    /// <summary>Keeps the entry valid if the exe was moved since it was enabled.</summary>
    public static void RefreshPath()
    {
        if (Enabled) Enabled = true;
    }
}
