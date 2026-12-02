# Package identity and releases

## Sparse package (identity for the installed app)

Some Windows APIs only work for apps with a package identity: the notification listener (mirroring other apps' toasts into the island) and the appointments store (next calendar event on the Today tab). We keep the normal install in `%LOCALAPPDATA%\Programs\Islet` and add a **sparse package**: a tiny signed MSIX that holds only a manifest and logos and points at that folder (`uap10:AllowExternalContent`).

| Piece | Where |
|---|---|
| Package manifest | `packaging/sparse/AppxManifest.xml` (identity `Islet`, publisher `CN=Islet Dev`, capabilities `runFullTrust`, `unvirtualizedResources`, `appointments`, `userNotificationListener`, devices `radios`, `wiFiControl`, `location`, `webcam`, `microphone`) |
| Link from the exe | `<msix>` element in `src/Islet.App/app.manifest`; publisher and package name must match the manifest |
| Build, sign, register | `scripts/register-package.ps1` |
| Signing certificate | Self-signed code-signing cert in `%LOCALAPPDATA%\Islet\signing` (never in the repo); its public part is imported into `LocalMachine\TrustedPeople` once, which needs admin rights |

Commands:

```powershell
scripts\install.ps1                 # normal install first
scripts\register-package.ps1        # first run: creates the cert, one UAC prompt to trust it
Get-AppxPackage Islet        # check
Get-AppxPackage Islet | Remove-AppxPackage   # undo
```

Tools: `makeappx.exe` and `signtool.exe` from the Windows SDK (`C:\Program Files (x86)\Windows Kits\10\bin\<version>\x64`).

Notes:

- Re-run the script only when the manifest changes (the `webcam` capability for the Call panel and the `microphone` capability for recording sound each need one re-run of `scripts
egister-package.ps1`). App updates replace files in the install folder and keep the identity.
- On first start with identity Windows asks for notification access. Change it later in Settings > Privacy & security > Notifications.
- The calendar reads accounts added to Windows' own calendar store. The new Outlook does not write there, so its events may not appear.
- Docs: https://learn.microsoft.com/windows/apps/desktop/modernize/grant-identity-to-nonpackaged-apps

## Releases and auto-update

- `Directory.Build.props` holds `<Version>`.
- `scripts/release.ps1 -Version x.y.z -Notes "..."` does the whole release:
  1. sets the version;
  2. runs the tests;
  3. publishes the self-contained single-file build;
  4. zips it as `Islet-win-x64.zip`;
  5. commits, tags `vx.y.z` and pushes;
  6. creates the GitHub release with the zip on `RudreshRaj/islet`.
- The installed app (only the copy in the install folder, never a dev build) checks `releases/latest` 30 s after start and then every 6 h. If the tag is newer, it downloads and unzips into `%LOCALAPPDATA%\Islet\updates\<tag>`. It then shows "Update ready" and adds **Restart to update** to the tray menu.
- Restarting starts the new exe with `--apply-update <install folder> <old pid>`. The new exe:
  1. waits for the old process to quit (it hands the taskbar back cleanly);
  2. copies itself over the install;
  3. starts the installed copy.
- Turn it off in Settings > Advanced.
