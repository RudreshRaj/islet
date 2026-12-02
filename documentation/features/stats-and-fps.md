# System stats and FPS

## What the user sees

- **Stats tab:** four cards for CPU, GPU, memory and network (down / up). Each has its current value and a 60-second graph. The GPU card also shows the frame rate and name of the app in front, for example "144 fps · game".
- **Corner counter** (optional): a small click-through FPS counter in the top-left corner while the app in front presents frames.

## How it works

- `SystemStatsService` samples once a second on a pool thread:
  - CPU from `GetSystemTimes`;
  - GPU from the PDH counter `\GPU Engine(*engtype_3D)\Utilization Percentage`;
  - memory from `GlobalMemoryStatusEx`;
  - network from `NetworkInterface` byte counters.
- `SystemStats` (Core) turns the raw counters into percentages and rates, and keeps a 60-sample ring buffer (`History`) per series.
- `FpsService` counts Present events from a real-time ETW session (TraceEvent), the same DXGI and D3D9 events PresentMon uses, filtered to the foreground process, and reports once a second.
  - Real-time ETW needs admin rights or membership of "Performance Log Users".
  - Without either, the status becomes `NeedsPermission` and the card says "FPS: see Settings".
- `FpsOverlay` is a small top-most, click-through WPF window. It shows over windowed and borderless games; exclusive full-screen games draw over it.

## Key files

- `src/Islet.Core/Stats/SystemStats.cs`
- `src/Islet.App/Services/System/SystemStatsService.cs`, `FpsService.cs`, `FpsOverlay.cs`
- `src/Islet.App/Window/IslandWindow.Widgets.cs` (`ApplyFpsSettings`), `IslandWindow.Panels.cs` (stats sampling)
- `src/Islet.App/Scene/IslandScene.Stats.cs`

## Settings

Gaming: Count frames per second, Corner counter.

One-time permission for FPS, in an admin terminal, then sign out and in:

```powershell
Add-LocalGroupMember -Group 'Performance Log Users' -Member $env:USERNAME
```

## Testing by hand

Open the Stats tab (`ISLET_PIN_PANEL=Stats`) and start a game or a WebGL demo in the foreground. The GPU card shows its fps. Turn the corner counter on.

## Known limits

- Without the group membership, FPS stays off.
- No per-process CPU or temperatures.
