# Media

Now playing from any app that publishes to the Windows media controls (Spotify, browsers, media players).

## What the user sees

- **Compact island** while something plays: artwork, an equaliser that follows the actual sound, and optionally the current lyric line.
- **Media tab** (expanded): artwork, title and artist, previous / play-pause / next, and a progress bar that seeks when clicked.

## How it works

- `MediaService` uses the Global System Media Transport Controls (GSMTC) session manager to read the current session: title, artist, thumbnail and timeline. On every change it re-reads the session and posts a `MediaInfo` to the island.
- `AudioVisualizer` captures what the speakers play (WASAPI loopback), runs an FFT and reduces it to 4 smoothed bands. It runs only while the compact island shows the bars.
- `LyricsService` fetches synced lyrics from LRCLIB (`lrclib.net`) by title, artist and length, and only when lyrics are turned on. `Lyrics` (Core) parses the LRC text and finds the line for the current position.

## Key files

- `src/Islet.Core/Media/MediaInfo.cs` (timeline maths), `Lyrics.cs`
- `src/Islet.App/Services/Media/MediaService.cs`, `AudioVisualizer.cs`, `LyricsService.cs`
- `src/Islet.App/Window/IslandWindow.cs` (`UpdateLyrics`, and the visualiser start and stop in `RenderFrame`)
- `src/Islet.App/Scene/IslandScene.cs` (compact and media drawing)

## Settings

Media and widgets > Synced lyrics.

## Testing by hand

1. Play a song in Spotify or a browser, and turn "Stay hidden" off to see the compact pill.
2. Hover to get the controls, and click the progress bar to seek.
3. Turn lyrics on.

## Known limits

- Only the session Windows considers current is shown.
- Some apps don't publish a timeline; they get no progress bar and no lyrics.
- LRCLIB doesn't have every song.
