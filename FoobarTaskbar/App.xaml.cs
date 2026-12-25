using System.Windows;

namespace FoobarTaskbar;

public partial class App : Application
{
    private Mutex? _single;

    protected override void OnStartup(StartupEventArgs e)
    {
        base.OnStartup(e);
        _single = new Mutex(true, "FoobarTaskbar.SingleInstance", out bool first);
        if (!first) { Shutdown(); return; }
        Autostart.RefreshPath();
        new WidgetWindow().Start();
    }
}
