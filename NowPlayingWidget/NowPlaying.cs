using System.IO;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using Windows.Media.Control;
using Session = Windows.Media.Control.GlobalSystemMediaTransportControlsSession;
using Manager = Windows.Media.Control.GlobalSystemMediaTransportControlsSessionManager;
using Status = Windows.Media.Control.GlobalSystemMediaTransportControlsSessionPlaybackStatus;

namespace NowPlayingWidget;

/// <param name="Source">App id of the player, e.g. "foobar2000.exe" or "Chrome".</param>
internal sealed record Track(string Source, string Title, string Artist, string Album, bool Playing, ImageSource? Art);

/// <summary>
/// Follows the players in the Windows media controls. The one that started playing last wins;
/// when everything is paused, the last one stays.
/// </summary>
internal sealed class NowPlaying
{
    private readonly object _lock = new();
    private readonly Dictionary<string, (bool Playing, int Started)> _history = [];
    private List<Session> _sessions = [];
    private Manager? _manager;
    private Session? _shown;
    private string? _shownSource;
    private int _starts;
    private int _version;

    /// <summary>Raised on a background thread; null when no player has a track.</summary>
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
            foreach (var s in _sessions)
            {
                s.MediaPropertiesChanged -= OnMedia;
                s.PlaybackInfoChanged -= OnPlayback;
            }
            _sessions = [.. _manager!.GetSessions()];
            foreach (var s in _sessions)
            {
                s.MediaPropertiesChanged += OnMedia;
                s.PlaybackInfoChanged += OnPlayback;
            }
        }
        _ = RefreshAsync();
    }

    private void OnMedia(Session s, MediaPropertiesChangedEventArgs e) => _ = RefreshAsync();
    private void OnPlayback(Session s, PlaybackInfoChangedEventArgs e) => _ = RefreshAsync();

    private async Task RefreshAsync()
    {
        int version = Interlocked.Increment(ref _version);
        var (session, track) = await ReadAsync();
        if (_shownSource is not null && track?.Source != _shownSource)
        {
            // Players can stop for an instant between tracks. Only switch if it lasts.
            await Task.Delay(300);
            if (version != Volatile.Read(ref _version)) return;
            (session, track) = await ReadAsync();
        }
        lock (_lock)
        {
            // Drop results that a newer refresh has overtaken.
            if (version != _version) return;
            _shown = session;
            _shownSource = track?.Source;
        }
        Changed?.Invoke(track);
    }

    private async Task<(Session?, Track?)> ReadAsync()
    {
        try
        {
            if (Pick() is not { } s) return default;
            var p = await s.TryGetMediaPropertiesAsync();
            if (string.IsNullOrWhiteSpace(p.Title)) return default;
            string artist = string.IsNullOrWhiteSpace(p.Artist) ? p.AlbumArtist : p.Artist;
            return (s, new Track(s.SourceAppUserModelId, p.Title, artist ?? "", p.AlbumTitle ?? "",
                IsPlaying(s), await LoadArtAsync(p)));
        }
        catch (Exception)
        {
            return default; // The player closed mid-query. SessionsChanged brings the state up to date.
        }
    }

    private Session? Pick()
    {
        lock (_lock)
        {
            string? system = _manager!.GetCurrentSession()?.SourceAppUserModelId;
            // Windows' own choice goes last, so it wins when several were already playing at startup.
            foreach (var app in _sessions.GroupBy(s => s.SourceAppUserModelId).OrderBy(g => g.Key == system))
            {
                bool playing = app.Any(IsPlaying);
                var (was, started) = _history.GetValueOrDefault(app.Key);
                _history[app.Key] = (playing, playing && !was ? ++_starts : started);
            }
            return _sessions
                .Where(s => s.GetPlaybackInfo().PlaybackStatus is not (Status.Stopped or Status.Closed))
                .OrderByDescending(IsPlaying)
                .ThenByDescending(s => _history[s.SourceAppUserModelId].Started)
                .ThenByDescending(s => s.SourceAppUserModelId == system)
                .FirstOrDefault();
        }
    }

    private static bool IsPlaying(Session s) => s.GetPlaybackInfo().PlaybackStatus is Status.Playing or Status.Changing;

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
        try { if (_shown is { } s) await command(s); }
        catch (Exception) { /* The player just closed. */ }
    }
}
