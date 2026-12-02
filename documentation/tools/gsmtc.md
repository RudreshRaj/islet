# Global System Media Transport Controls (GSMTC)

- API: https://learn.microsoft.com/uwp/api/windows.media.control.globalsystemmediatransportcontrolssessionmanager
- Session: https://learn.microsoft.com/uwp/api/windows.media.control.globalsystemmediatransportcontrolssession

## How it is used (`Services/MediaService.cs`)

- `GlobalSystemMediaTransportControlsSessionManager.RequestAsync()` once, then follow `CurrentSessionChanged`.
- On the current session, `MediaPropertiesChanged` and `PlaybackInfoChanged` trigger a refresh: `TryGetMediaPropertiesAsync()` for title, artist and thumbnail, and `GetPlaybackInfo().PlaybackStatus` for playing/paused.
- Thumbnails are read with `OpenReadAsync()` + `AsStreamForRead()` and re-read only when app, title or artist change.
- Controls: `TrySkipPreviousAsync`, `TryTogglePlayPauseAsync`, `TrySkipNextAsync`.

## Project notes

- No package needed; it comes with the `net10.0-windows10.0.19041.0` TFM.
- Any app that publishes SMTC works: Spotify, browsers (YouTube etc.), Windows Media Player.
- Events fire on thread-pool threads; results are posted to the UI thread through the `DispatcherQueue`.
- A session can vanish mid-call (`COMException`); the refresh is dropped and the next event fixes the state.
