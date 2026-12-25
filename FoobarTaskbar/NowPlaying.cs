using System.IO;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using Windows.Media.Control;
using Session = Windows.Media.Control.GlobalSystemMediaTransportControlsSession;
using Manager = Windows.Media.Control.GlobalSystemMediaTransportControlsSessionManager;
using Status = Windows.Media.Control.GlobalSystemMediaTransportControlsSessionPlaybackStatus;

namespace FoobarTaskbar;

internal sealed record Track(string Title, string Artist, string Album, bool Playing, ImageSource? Art);

/// <summary>Follows foobar2000's session in the Windows media controls. Other players are ignored.</summary>
internal sealed class NowPlaying
{
    private readonly object _lock = new();
    private Manager? _manager;
    private Session? _session;
    private int _version;

    /// <summary>Raised on a background thread; null when nothing is loaded in foobar2000.</summary>
    public event Action<Track?>? Changed;

    public async Task StartAsync()
    {
        _manager = await Manager.RequestAsync();
        _manager.SessionsChanged += (_, _) => Attach();
        Attach();
    }

    private void Attach()
    {
        lock (_lock)
        {
            if (_session is not null)
            {
                _session.MediaPropertiesChanged -= OnMedia;
                _session.PlaybackInfoChanged -= OnPlayback;
            }
            _session = _manager!.GetSessions().FirstOrDefault(s =>
                s.SourceAppUserModelId.Contains("foobar2000", StringComparison.OrdinalIgnoreCase));
            if (_session is not null)
            {
                _session.MediaPropertiesChanged += OnMedia;
                _session.PlaybackInfoChanged += OnPlayback;
            }
        }
        _ = RefreshAsync();
    }

    private void OnMedia(Session s, MediaPropertiesChangedEventArgs e) => _ = RefreshAsync();
    private void OnPlayback(Session s, PlaybackInfoChangedEventArgs e) => _ = RefreshAsync();

    private async Task RefreshAsync()
    {
        int version = Interlocked.Increment(ref _version);
        Track? track = null;
        try
        {
            if (_session is { } s)
            {
                var status = s.GetPlaybackInfo().PlaybackStatus;
                var p = await s.TryGetMediaPropertiesAsync();
                if (status is not (Status.Stopped or Status.Closed) && !string.IsNullOrWhiteSpace(p.Title))
                {
                    string artist = string.IsNullOrWhiteSpace(p.Artist) ? p.AlbumArtist : p.Artist;
                    track = new Track(p.Title, artist ?? "", p.AlbumTitle ?? "",
                        status != Status.Paused, await LoadArtAsync(p));
                }
            }
        }
        catch (Exception)
        {
            // foobar2000 closed mid-query. SessionsChanged brings the state up to date.
        }
        // Drop results that a newer refresh has overtaken.
        if (version == Volatile.Read(ref _version)) Changed?.Invoke(track);
    }

    private static async Task<ImageSource?> LoadArtAsync(GlobalSystemMediaTransportControlsSessionMediaProperties p)
    {
        if (p.Thumbnail is null) return null;
        try
        {
            using var source = await p.Thumbnail.OpenReadAsync();
            using var buffer = new MemoryStream();
            await source.AsStreamForRead().CopyToAsync(buffer);
            buffer.Position = 0;
            var image = new BitmapImage();
            image.BeginInit();
            image.CacheOption = BitmapCacheOption.OnLoad;
            image.DecodePixelHeight = 96;
            image.StreamSource = buffer;
            image.EndInit();
            image.Freeze();
            return image;
        }
        catch (Exception)
        {
            return null; // Missing or unreadable cover: the placeholder is shown.
        }
    }

    public Task PlayPause() => Send(s => s.TryTogglePlayPauseAsync().AsTask());
    public Task Next() => Send(s => s.TrySkipNextAsync().AsTask());
    public Task Previous() => Send(s => s.TrySkipPreviousAsync().AsTask());

    private async Task Send(Func<Session, Task<bool>> command)
    {
        try { if (_session is { } s) await command(s); }
        catch (Exception) { /* foobar2000 just closed */ }
    }
}
