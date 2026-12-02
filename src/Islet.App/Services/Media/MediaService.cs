using System.Runtime.InteropServices;
using Islet.Core.Island;
using Islet.Core.Media;
using Windows.Media.Control;
using Windows.Storage.Streams;
using Session = Windows.Media.Control.GlobalSystemMediaTransportControlsSession;
using SessionManager = Windows.Media.Control.GlobalSystemMediaTransportControlsSessionManager;

namespace Islet.App.Services;

internal sealed class MediaService(Action<MediaInfo?> onChanged) : IDisposable
{
    private static readonly TimeSpan ArtworkRetryDelay = TimeSpan.FromSeconds(1.5);

    private SessionManager? _manager;
    private Session? _session;
    private string? _sourceFor;
    private SourceApp? _source;
    private int _version;
    private string? _artworkKey;
    private byte[]? _artwork;
    private bool _retryScheduled;

    public async Task StartAsync()
    {
        _manager = await SessionManager.RequestAsync();
        _manager.CurrentSessionChanged += OnSessionChanged;
        Attach();
    }

    public async Task ExecuteAsync(MediaHit hit)
    {
        if (_session is not { } session)
            return;

        try
        {
            _ = hit.Action switch
            {
                MediaAction.Previous => await session.TrySkipPreviousAsync(),
                MediaAction.Next => await session.TrySkipNextAsync(),
                MediaAction.Seek => await SeekAsync(session, hit.SeekFraction),
                _ => await session.TryTogglePlayPauseAsync(),
            };
        }
        catch (COMException)
        {
            // The media app closed between the click and the call.
        }
    }

    public void Dispose()
    {
        if (_manager is not null)
            _manager.CurrentSessionChanged -= OnSessionChanged;
        Detach();
    }

    private static async Task<bool> SeekAsync(Session session, float fraction)
    {
        var timeline = session.GetTimelineProperties();
        var target = timeline.StartTime + (timeline.EndTime - timeline.StartTime) * fraction;
        return await session.TryChangePlaybackPositionAsync(target.Ticks);
    }

    private void OnSessionChanged(SessionManager sender, CurrentSessionChangedEventArgs args) => Attach();

    private void OnMediaChanged(Session sender, object args) => _ = RefreshAsync();

    private void Attach()
    {
        Detach();
        _session = _manager?.GetCurrentSession();
        if (_session is not null)
        {
            _session.MediaPropertiesChanged += OnMediaChanged;
            _session.PlaybackInfoChanged += OnMediaChanged;
            _session.TimelinePropertiesChanged += OnMediaChanged;
        }
        _ = RefreshAsync();
    }

    private void Detach()
    {
        if (_session is null)
            return;
        _session.MediaPropertiesChanged -= OnMediaChanged;
        _session.PlaybackInfoChanged -= OnMediaChanged;
        _session.TimelinePropertiesChanged -= OnMediaChanged;
        _session = null;
    }

    private async Task RefreshAsync()
    {
        var version = Interlocked.Increment(ref _version);
        var session = _session;
        if (session is null)
        {
            onChanged(null);
            return;
        }

        try
        {
            var properties = await session.TryGetMediaPropertiesAsync();
            var playing = session.GetPlaybackInfo()?.PlaybackStatus == GlobalSystemMediaTransportControlsSessionPlaybackStatus.Playing;
            var title = properties.Title ?? "";
            var artist = properties.Artist ?? "";

            var key = $"{session.SourceAppUserModelId}|{title}|{artist}";
            if (key != _artworkKey)
            {
                _artwork = properties.Thumbnail is { } thumbnail ? await ReadAsync(thumbnail) : null;
                // Browsers publish the title first and the thumbnail a moment later, so only cache a real image.
                if (_artwork is not null)
                    _artworkKey = key;
                else
                    ScheduleRetry();
            }

            var t = session.GetTimelineProperties();
            var timeline = new MediaTimeline(t.Position - t.StartTime, t.EndTime - t.StartTime, t.LastUpdatedTime);

            var appId = session.SourceAppUserModelId ?? "";
            if (appId != _sourceFor)
            {
                _sourceFor = appId;
                _source = null;
                MediaSourceApp.Resolve(appId, app =>
                {
                    if (_sourceFor != appId)
                        return;
                    _source = app;
                    _ = RefreshAsync();
                });
            }

            if (version == Volatile.Read(ref _version))
                onChanged(new MediaInfo(title, artist, playing, _artwork, timeline, _source?.Name ?? "", _source?.Icon));
        }
        catch (COMException)
        {
            // GSMTC throws when the session disappears mid-query; the next session event refreshes state.
        }
    }

    private void ScheduleRetry()
    {
        if (_retryScheduled)
            return;
        _retryScheduled = true;
        _ = Task.Delay(ArtworkRetryDelay).ContinueWith(_ =>
        {
            _retryScheduled = false;
            return RefreshAsync();
        }, TaskScheduler.Default);
    }

    private static async Task<byte[]?> ReadAsync(IRandomAccessStreamReference reference)
    {
        using var stream = await reference.OpenReadAsync();
        if (stream.Size == 0)
            return null;
        await using var source = stream.AsStreamForRead();
        using var buffer = new MemoryStream();
        await source.CopyToAsync(buffer);
        return buffer.ToArray();
    }
}
