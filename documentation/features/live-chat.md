# Live chat

Twitch and YouTube live chat in the island, for following a stream without keeping the chat window open.

## What the user sees

- **Chat tab:** appears next to Media while a channel is set (the tab row then has 11 slightly smaller tabs in the same width).
  - One row per message: the author's name in their chat colour, the message under it, and how long ago.
  - Newest at the bottom. Scroll up to read back; new messages keep your place until you scroll down again.
  - The bottom line shows the connection: `#channel`, "Connecting…", "The channel isn't live", or a problem.
  - With both Twitch and YouTube set, a small purple or red dot marks each message's source.
- **Compact island:** while messages keep arriving (within the last 2 minutes) the chat keeps the island out like playing media. It shows the latest message for 20 s ("Name  message"); with media playing, the message replaces the lyric line next to the artwork. With "Stay hidden" on, the island stays tucked like every other live activity.
- Hovering opens the island on the Chat tab while chat is active (recording and calls take precedence).

## How it works

- **Twitch** (`ChatService.RunTwitchAsync`): anonymous read-only IRC over WebSocket (`wss://irc-ws.chat.twitch.tv:443`). It sends `CAP REQ :twitch.tv/tags`, `PASS SCHMOOPIIE`, `NICK justinfan<random>` and `JOIN #channel`, answers `PING`, and reconnects with backoff (2 s doubling to 1 min) or on `RECONNECT`. No account, token or client id. `TwitchIrc` (Core) parses tags (`display-name`, `color`, escaped values) and `PRIVMSG`, including `/me` actions. Twitch chat works whether or not the stream is live; an offline channel is just quiet.
- **YouTube** (`ChatService.RunYouTubeAsync`): the official YouTube Data API v3, which needs an API key.
  - A video link is used directly. A `@handle` is resolved with `channels?forHandle=`, then `search?eventType=live` finds the current stream.
  - `videos?part=liveStreamingDetails` gives the `activeLiveChatId`, then `liveChat/messages` is polled at the interval YouTube asks for, but never faster than every 10 s.
  - Quota: a key has 10,000 units a day. A live search costs 100, so a channel that isn't live is re-checked only every 20 minutes (a video every 5). Chat polling uses the rest; expect a few hours of chat per day per key. When the quota runs out the status says so and it retries in an hour.
  - There is no key-free route that is officially supported. YouTube's own web chat uses an internal API that other tools scrape; it was left out on purpose because it is undocumented and breaks without notice.
- `ChatLog` (Core) keeps the last 200 messages across both sources.
- `IslandController.SetChat(tab, live)` adds the Chat tab and makes chat a compact live activity; `IslandLayout.Tabs(chat)` returns the tab list with or without Chat.

## Key files

- `src/Islet.Core/Streams/ChatMessage.cs` (`ChatMessage`, `ChatLog`)
- `src/Islet.Core/Streams/TwitchIrc.cs`, `YouTubeChat.cs`
- `src/Islet.App/Services/Streams/ChatService.cs`
- `src/Islet.App/Window/IslandWindow.Chat.cs`
- `src/Islet.App/Scene/IslandScene.Chat.cs`
- `tests/Islet.Core.Tests/StreamsTests.cs`

## Settings

Settings > Streams:

- **Show chat in the island** (on by default; nothing connects until a channel is set).
- **Twitch channel:** a name or a twitch.tv link.
- **YouTube live stream or channel:** a watch / live / youtu.be link, a video id, a `@handle` or a `/channel/UC…` link.
- **YouTube Data API key:** create a project in Google Cloud Console, enable "YouTube Data API v3", and create an API key. The key is stored in `settings.json` in plain text, like the rest of the settings.

## Testing by hand

- Set a Twitch channel that is live and busy: the Chat tab fills within a few seconds, and the compact island shows the newest message when the pointer is away (turn "Stay hidden" off to see it).
- Clear the channel: the tab disappears and the island goes back to Media.
- YouTube: set a key and a live stream link. Without a key the status reads "YouTube chat needs an API key".

## Known limits

- Read-only: no sending messages, no emotes as images (emote names show as text), no badges.
- YouTube needs a key and its daily quota limits how long chat can be followed.
- YouTube reading with only an API key has not been tried end to end here; the response parsing is covered by tests built from the documented format.
