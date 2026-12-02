# Focus timer

A Pomodoro timer in the island: focus sessions, short breaks and a long break after every few sessions, with custom lengths, a task name, and today's totals.

## What the user sees

- **Today tab card:** the ring, the time left, the state ("Ready to focus", "Focusing", "Paused", "Break is ready", "On a break"), one dot per session in the cycle, and three buttons: Start / Pause / Resume, Skip, Reset. Clicking the card anywhere else opens the Focus view.
- **Focus view** (opened from the card; the Today tab stays highlighted, the back chevron returns to Today):
  - a large ring in the phase colour (warm orange for focus, green for breaks) with a moving head and a soft glow while it runs, the time left, the phase name and the cycle dots;
  - − / + steppers under the ring, and the mouse wheel anywhere in the view: one minute per step;
  - a task line ("What are you working on?"): click it and type, Enter saves, Esc cancels;
  - preset chips for the current phase: focus 15 · 25 · 45 · 60 min, short break 5 · 10 · 15 · 20, long break 10 · 15 · 20 · 30;
  - today's focus time, sessions against the daily goal with a progress bar, and a bar per day for the last 7 days;
  - Start / Pause / Resume, +5 min (while a phase is in progress), Skip and Reset.
- **Compact island:** while a phase runs or is paused, a live activity with a small progress ring, the task name (or the phase name) and the time left. Hovering opens the Focus view, unless media is playing. "Stay hidden" tucks it like other live activities.
- **Phase end:** a chime (optional), a Windows notification and a HUD: "Focus done · 5 min break", "Cycle done · 15 min long break" or "Break over · back to focus". The HUD is skipped while the Today tab or Focus view is already open.

## How it works

- `FocusTimer` (Core) runs on the wall clock (`DateTimeOffset`). It holds the phase (focus, short break, long break), the state (idle, running, paused), the phase length including added time, and the sessions done in the current cycle.
  - When a phase ends, the next one is chosen: a short break after focus, a long break after every Nth focus session, focus after any break. A long break resets the cycle.
  - With "Start the next phase automatically" the next phase starts from the moment the last one ended, so a check that comes late (after sleep) does not stretch it. Otherwise it waits, idle, with "Start break" on the button.
  - Skip moves on without counting the session. Reset returns to focus with an empty cycle.
  - The wheel, steppers and chips change the length of the phase while it is idle, and that length is saved as the setting. While a phase is in progress they move its end instead (never below one minute left), and the setting is left alone.
- `FocusHistory` (Core) keeps finished focus sessions (time, minutes, task) for 60 days, for today's totals and the 7-day chart.
- The timer state and history are saved to `%APPDATA%\Islet\focus.json` on every change. On start the timer is restored: a running phase continues if it has not ended; one that ended while the app was closed is counted, without an alert.
- The island checks the timer every frame and every stats tick (once a second).
- Typing the task uses the same keyboard-hook capture as notes: keys are taken only while the task line is active.

## Key files

- `src/Islet.Core/Widgets/FocusTimer.cs` (`FocusTimer`, `FocusSettings`, `PhaseEnd`, `FocusSnapshot`)
- `src/Islet.Core/Widgets/FocusHistory.cs`
- `src/Islet.Core/Island/IslandLayout.cs` (`IslandPanel.Focus`, `FocusRing`, `FocusStep`, `FocusTask`, `FocusChip`, `FocusStats`, `FocusControl`, `TimerCard`)
- `src/Islet.App/Window/IslandWindow.Focus.cs`
- `src/Islet.App/Scene/IslandScene.Today.cs`
- `tests/Islet.Core.Tests/FocusTimerTests.cs`

## Settings

Media and widgets > Focus timer: focus length, short break, long break (1–180 minutes each), sessions before a long break (1–12), daily goal, start the next phase automatically (off by default), chime when a phase ends (on by default). Lengths changed in the island show up here too.

## Testing by hand

1. Set `ISLET_PIN_PANEL=Focus` before starting the app to open the Focus view without hovering.
2. Set the focus length to 1 minute (Settings, or the − stepper), start, and wait: chime, notification and HUD (close the island first to see the HUD), then "Start break" on the button.
3. Turn on auto-start and run two 1-minute cycles with "Sessions before a long break" at 2: the second break is the long one and the dots reset after it.
4. Start a 25-minute session, quit the app from the tray and start it again: the countdown continues.
5. Type a task name: it shows in the compact island while the session runs.

## Known limits

- The task line takes plain typing only (no paste, no cursor movement), like notes.
- History counts finished focus sessions only; skipped or reset sessions are not recorded.
- There is no per-task breakdown in the island yet, although each entry in `focus.json` keeps its task name.
