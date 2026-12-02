# WMI (System.Management)

- Package: https://www.nuget.org/packages/System.Management
- `WmiMonitorBrightnessEvent`: https://learn.microsoft.com/windows/win32/wmicoreprov/wmimonitorbrightnessevent
- `WmiMonitorBrightnessMethods`: https://learn.microsoft.com/windows/win32/wmicoreprov/wmimonitorbrightnessmethods

## How it is used (`Services/BrightnessService.cs`)

A `ManagementEventWatcher` on `root\WMI` with `SELECT * FROM WmiMonitorBrightnessEvent`. It fires for brightness keys, the Settings slider and auto-brightness on laptop panels, and the island shows the brightness HUD.

## Useful commands

```powershell
Get-CimInstance -Namespace root/WMI -ClassName WmiMonitorBrightness                 # current level
Get-CimInstance -Namespace root/WMI -ClassName WmiMonitorBrightnessMethods |
  Invoke-CimMethod -MethodName WmiSetBrightness -Arguments @{ Timeout = 1; Brightness = [byte]80 }   # set (fires the event)
```

## Project notes

- Setting the *same* value raises no event. To test, change it and then set it back.
- Desktops with only external monitors have no provider; the service catches `ManagementException` and stays off. External monitors need DDC/CI (`dxva2` `SetMonitorBrightness`), which is on the roadmap.
- Events arrive on a WMI worker thread and are posted to the UI thread.
