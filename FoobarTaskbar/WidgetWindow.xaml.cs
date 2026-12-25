using System.Diagnostics;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Documents;
using System.Windows.Input;
using System.Windows.Interop;
using System.Windows.Media;
using System.Windows.Threading;
using Microsoft.Win32;

namespace FoobarTaskbar;

public partial class WidgetWindow : Window
{
    private const double MaxWidthDip = 220, MinWidthDip = 90, GapDip = 4;
    private const uint NoActivate = 0x10, ShowIt = 0x40, HideIt = 0x80, NoMove = 2, NoSize = 1, NoZOrder = 4;

    private readonly NowPlaying _player = new();
    private readonly DispatcherTimer _timer = new(DispatcherPriority.Normal) { Interval = TimeSpan.FromMilliseconds(250) };
    private readonly Taskbar.WinEventProc _onForeground; // Field: keeps the native callback alive.
    private nint _hwnd;
    private Track? _track;
    private bool _shown;
    private (int X, int Y, int W, int H) _placed;
    private int _buttonsRight;
    private bool _scanning;
    private int _tick;

    public WidgetWindow()
    {
        InitializeComponent();
        _onForeground = (_, _, _, _, _, _, _) => Place();

        Root.MouseEnter += (_, _) => Root.Background = Hover;
        Root.MouseLeave += (_, _) => Root.Background = Idle;
        Root.MouseLeftButtonUp += (_, _) => ShowFoobar();
        ArtBox.MouseEnter += (_, _) => PlayOverlay.Visibility = Visibility.Visible;
        ArtBox.MouseLeave += (_, _) => PlayOverlay.Visibility = Visibility.Collapsed;
        ArtBox.MouseLeftButtonUp += (_, e) => { e.Handled = true; _ = _player.PlayPause(); };
        Root.MouseRightButtonUp += (_, _) => OpenMenu();
    }

    private static readonly Brush Idle = new SolidColorBrush(Color.FromArgb(1, 128, 128, 128));
    private static readonly Brush Hover = new SolidColorBrush(Color.FromArgb(40, 128, 128, 128));

    public async void Start()
    {
        _hwnd = new WindowInteropHelper(this).EnsureHandle();
        // Tool window (not in Alt+Tab) that never takes focus.
        Taskbar.SetWindowLongPtr(_hwnd, -20, Taskbar.GetWindowLongPtr(_hwnd, -20) | 0x80 | 0x08000000);
        ApplyTheme();
        SystemEvents.UserPreferenceChanged += (_, _) => Dispatcher.BeginInvoke(ApplyTheme);

        Show();
        Taskbar.SetWindowPos(_hwnd, 0, 0, 0, 0, 0, NoActivate | NoMove | NoSize | NoZOrder | HideIt);

        // Clicking the taskbar raises it above other windows, so go back on top right away.
        Taskbar.SetWinEventHook(3, 3, 0, _onForeground, 0, 0, 0);
        _timer.Tick += (_, _) => Place();
        _timer.Start();

        _player.Changed += t => Dispatcher.BeginInvoke(() => ShowTrack(t));
        await _player.StartAsync();
    }

    private void ShowTrack(Track? track)
    {
        _track = track;
        if (track is not null)
        {
            TitleText.Text = track.Title;
            ArtistText.Text = track.Artist;
            ArtistText.Visibility = track.Artist.Length > 0 ? Visibility.Visible : Visibility.Collapsed;
            Art.ImageSource = track.Art;
            Placeholder.Visibility = track.Art is null ? Visibility.Visible : Visibility.Collapsed;
            PlayGlyph.Text = track.Playing ? "\uE769" : "\uE768";
            Texts.Opacity = track.Playing ? 1 : 0.55;
            Root.ToolTip = string.Join("\n",
                new[] { track.Title, track.Artist, track.Album, track.Playing ? "" : "Paused" }.Where(s => s.Length > 0));
        }
        Place();
    }

    /// <summary>Keeps the widget left of the tray, matching the taskbar's current size, position and visibility.</summary>
    private void Place()
    {
        nint bar = Taskbar.Handle;
        if (_track is null || bar == 0 || !Taskbar.TryGetBounds(bar, out var bounds, out int trayLeft)
            || Taskbar.IsHidden(bar, bounds) || Taskbar.IsCoveredByFullscreen(bar))
        {
            SetShown(false);
            return;
        }

        if (_tick++ % 8 == 0) ScanButtons(bar, trayLeft);

        double scale = Taskbar.GetDpiForWindow(bar) / 96.0;
        int right = trayLeft - (int)(GapDip * scale);
        int room = right - Math.Max(bounds.Left, _buttonsRight) - (int)(GapDip * scale);
        int width = Math.Min((int)(MaxWidthDip * scale), room);
        if (width < MinWidthDip * scale) { SetShown(false); return; }

        var target = (right - width, bounds.Top, width, bounds.Height);
        if (target != _placed)
        {
            _placed = target;
            Taskbar.SetWindowPos(_hwnd, 0, target.Item1, target.Item2, target.Item3, target.Item4, NoActivate | NoZOrder);
            FitHeight(bounds.Height / scale);
        }
        SetShown(true);
        if (!Taskbar.IsAbove(_hwnd, bar))
            Taskbar.SetWindowPos(_hwnd, -1, 0, 0, 0, 0, NoActivate | NoMove | NoSize);
    }

    /// <summary>Small taskbar (32): 24px cover and 11/10px text. Normal taskbar (48): slightly larger.</summary>
    private void FitHeight(double height)
    {
        bool small = height < 40;
        ArtBox.Width = ArtBox.Height = Math.Max(16, small ? height - 8 : height - 14);
        TitleText.FontSize = small ? 11 : 12;
        TitleText.LineHeight = small ? 14 : 16;
        ArtistText.FontSize = small ? 10 : 11;
        ArtistText.LineHeight = small ? 13 : 15;
    }

    private void SetShown(bool show)
    {
        if (_shown == show) return;
        _shown = show;
        Taskbar.SetWindowPos(_hwnd, 0, 0, 0, 0, 0, NoActivate | NoMove | NoSize | NoZOrder | (show ? ShowIt : HideIt));
    }

    private async void ScanButtons(nint bar, int trayLeft)
    {
        if (_scanning) return;
        _scanning = true;
        int? right = await Task.Run(() => Taskbar.FindButtonsRight(bar, trayLeft));
        _scanning = false;
        if (right is { } r) _buttonsRight = r;
    }

    private void ApplyTheme()
    {
        using var key = Registry.CurrentUser.OpenSubKey(@"Software\Microsoft\Windows\CurrentVersion\Themes\Personalize");
        bool light = key?.GetValue("SystemUsesLightTheme") is 1;
        TextElement.SetForeground(Root, light ? Brushes.Black : Brushes.White);
    }

    private static void ShowFoobar()
    {
        try
        {
            var running = Process.GetProcessesByName("foobar2000").FirstOrDefault();
            if (running?.MainModule?.FileName is { } exe) Process.Start(exe, "/show");
        }
        catch (Exception)
        {
            // foobar2000 closed, or runs elevated and cannot be reached.
        }
    }

    private void OpenMenu()
    {
        var menu = new ContextMenu { PlacementTarget = Root, Placement = PlacementMode.Top };
        void Add(string text, Action action, bool? check = null)
        {
            var item = new MenuItem { Header = text, IsChecked = check == true };
            item.Click += (_, _) => action();
            menu.Items.Add(item);
        }
        Add(_track?.Playing == true ? "Pause" : "Play", () => _ = _player.PlayPause());
        Add("Next", () => _ = _player.Next());
        Add("Previous", () => _ = _player.Previous());
        menu.Items.Add(new Separator());
        Add("Show foobar2000", ShowFoobar);
        Add("Start with Windows", () => Autostart.Enabled = !Autostart.Enabled, Autostart.Enabled);
        menu.Items.Add(new Separator());
        Add("Exit", () => Application.Current.Shutdown());

        Taskbar.SetForegroundWindow(_hwnd); // Lets a click elsewhere close the menu.
        menu.IsOpen = true;
    }
}
