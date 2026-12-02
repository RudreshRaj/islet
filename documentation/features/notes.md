# Notes and reminders

Quick notes typed straight into the island. A note with a time in it becomes a reminder.

## What the user sees

- **Notes tab** (the page glyph): an input line "Add a note or reminder" above the list of notes, newest first.
- Click the input line and type. Enter saves, Esc cancels. While typing the card stays open, even if the pointer leaves; it closes after 20 s without a key press.
- Click the circle on a row (or right-click the row) to remove a note.
- A note with a time in it shows when it is due. When it comes due: a sound, an island alert ("Reminder · text") and a Windows notification.

Times that are understood:

| Typed | Reminder |
|---|---|
| `call mum in 10m`, `in 1h30m stretch` | Relative: s, m, h or d, combinable |
| `standup at 9:30am`, `at 5pm` | Today at that time, or tomorrow if it has passed |
| `tomorrow at 10am review` | Tomorrow at that time |
| `at 5` | 5 pm when it is already afternoon |

Text such as "look at 3 files" is not treated as a time: a bare hour only counts at the end of the note. The time words are removed from the note's text ("call mum").

## How it works

- `NoteBook` (Core) keeps up to 50 notes and hands out reminders that have come due, each once. `ReminderParser` (Core) turns the typed text into the note text and an optional time.
- The island never takes keyboard focus. While the input line is active, `KeyboardHookService` turns key presses into characters with `ToUnicodeEx` and keeps them from the app that has focus; keys held with Ctrl, Alt or Win pass through. Capture stops as soon as the input ends or the tab changes.
- Reminders are checked on the island's one-second stats tick (`IslandWindow.Notes.cs`, `CheckReminders`). The Windows notification goes through `OwnToast`, so it needs the package identity ([packaging.md](packaging.md)); the island alert works without it.
- Notes are saved to `%APPDATA%\Islet\notes.json`.

## Key files

- `src/Islet.Core/Notes/NoteBook.cs` (`NoteBook`, `ReminderParser`)
- `src/Islet.App/Window/IslandWindow.Notes.cs`
- `src/Islet.App/Scene/IslandScene.Notes.cs`
- `src/Islet.App/Services/Input/KeyboardHookService.cs`

## Testing by hand

1. Open the Notes tab (`ISLET_PIN_PANEL=Notes` opens it at start), click the input line and type `test in 1m`, then Enter.
2. Type a plain note with Shift and punctuation, and check the characters (also with another keyboard layout if you use one).
3. Wait a minute: the sound, the island alert and the Windows notification arrive.
4. Switch tabs while typing: keys go back to the focused app at once.

## Known limits

- No editing of a saved note; remove it and add it again.
- No repeating reminders or dates beyond tomorrow.
