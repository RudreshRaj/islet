# Setup runbook

Every command used to create this repository's base, in order. Run from PowerShell. Following it on a clean machine reproduces the same scaffold; the source files themselves are in git.

## Prerequisites

| Tool | Version used | Notes |
|---|---|---|
| Windows | 11 (any Windows 10 2004+ works) | Needs a Direct3D 12 GPU |
| .NET SDK | 10.0.404 | Pinned in `global.json` (roll forward: latest feature band) |
| Git | any recent | |
| Free RAM | ~5 GB during SDK install and first build | The SDK installer was killed by low memory once; close browsers/IDEs first |

Install the SDK (needs an admin/UAC approval; the installer waits silently until you click Yes):

```powershell
winget install --id Microsoft.DotNet.SDK.10 --silent --accept-package-agreements --accept-source-agreements
dotnet --list-sdks   # expect 10.0.404
```

Optional, telemetry and banner off for the session:

```powershell
$env:DOTNET_CLI_TELEMETRY_OPTOUT = '1'; $env:DOTNET_NOLOGO = '1'
```

## 1. Repository and solution

```powershell
cd C:\work\personal-projects\islet
git init -b main                                                    # new repo on main
dotnet new globaljson --sdk-version 10.0.404 --roll-forward latestFeature   # pin the SDK
dotnet new sln --name Islet --format slnx                    # XML solution file
dotnet new gitignore                                                # Visual Studio / .NET ignore rules
```

Then append editor/OS entries (`.vscode/`, `.idea/`, `Thumbs.db`, ...) to `.gitignore`.

## 2. Projects

```powershell
dotnet new classlib -n Islet.Core -o src/Islet.Core -f net10.0          # pure logic
dotnet new console  -n Islet.App  -o src/Islet.App  -f net10.0          # Win32 host (switched to WinExe below)
dotnet new xunit    -n Islet.Core.Tests -o tests/Islet.Core.Tests -f net10.0
dotnet sln Islet.slnx add src/Islet.Core src/Islet.App tests/Islet.Core.Tests
dotnet add src/Islet.App reference src/Islet.Core
dotnet add tests/Islet.Core.Tests reference src/Islet.Core
```

The xunit template's restore fails on a fresh machine with `NU1100: Unable to resolve ...` because the user-level NuGet.Config has no sources. Fix it inside the repo so every machine and CI restore the same way:

```powershell
dotnet new nugetconfig        # repo nuget.config pointing at nuget.org only
dotnet restore Islet.slnx
```

## 3. Shared build configuration (hand-written files)

| File | Purpose |
|---|---|
| `Directory.Build.props` | `net10.0`, latest C#, nullable, implicit usings, warnings as errors, code style enforced in build |
| `Directory.Packages.props` | Central package management (`ManagePackageVersionsCentrally`); versions live here, csprojs have none |
| `.editorconfig` | 4-space C#, LF line endings, file-scoped namespaces, `_camelCase` private fields |
| `.gitattributes` | `* text=auto eol=lf` so Windows checkouts (and CI) match `.editorconfig` |
| `src/Islet.App/Islet.App.csproj` | `WinExe`, `net10.0-windows10.0.19041.0`, `x64` / `win-x64` (CsWin32 needs a fixed architecture for `Shell_NotifyIcon`), unsafe blocks, `app.manifest` |
| `src/Islet.App/app.manifest` | Per-monitor-v2 DPI awareness, Windows 10+ compatibility |
| `src/Islet.App/NativeMethods.txt` | Win32 APIs CsWin32 generates |

Delete the template placeholders `src/Islet.Core/Class1.cs` and `tests/Islet.Core.Tests/UnitTest1.cs`.

## 4. Packages

With central package management on, `dotnet add package` writes the version into `Directory.Packages.props`.

```powershell
$app = 'src/Islet.App'
dotnet add $app package Microsoft.Windows.CsWin32 --version 0.3.371     # Win32 P/Invoke source generator
dotnet add $app package Vortice.Direct3D12 --version 3.8.3              # D3D12 device, queue, fences
dotnet add $app package Vortice.DXGI --version 3.8.3                    # factory, adapters, composition swap chain
dotnet add $app package SkiaSharp --version 4.157.0                     # 2D drawing
dotnet add $app package SkiaSharp.Direct3D.Vortice --version 4.157.0    # Skia GPU backend on our D3D12 device
dotnet add $app package SkiaSharp.HarfBuzz --version 4.157.0            # text shaping (Devanagari, CJK titles)
dotnet add $app package NAudio.Wasapi --version 3.3.0                   # endpoint volume / mute / device changes
dotnet add $app package ManagedShell --version 0.0.374                  # glass taskbar: window list, tray icons, appbar (Apache-2.0)

$t = 'tests/Islet.Core.Tests'
dotnet add $t package Microsoft.NET.Test.Sdk --version 17.14.1
dotnet add $t package xunit --version 2.9.3
dotnet add $t package xunit.runner.visualstudio --version 3.1.4
dotnet add $t package coverlet.collector --version 6.0.4
```

Finding current versions (how the numbers above were chosen):

```powershell
dotnet package search SkiaSharp.Direct3D.Vortice --exact-match --prerelease --format json
```

## 5. Build, test, format, run

```powershell
dotnet build Islet.slnx                          # must be clean: warnings are errors
dotnet test tests/Islet.Core.Tests               # 22 tests
dotnet format Islet.slnx                         # apply .editorconfig
dotnet format Islet.slnx --verify-no-changes     # what CI runs
dotnet run --project src/Islet.App               # launch the island
```

Results on the setup machine: build clean, 22/22 tests pass, idle CPU 0%, working set about 135 MB.

## 6. App icon and install (M2)

```powershell
.\scripts\make-icon.ps1    # draws src\Islet.App\Assets\app.ico (16-256 px, PNG entries) with System.Drawing
.\scripts\install.ps1      # self-contained single-file publish (~49 MB) to %LOCALAPPDATA%\Programs\Islet
```

Publish flags used by the script: `-c Release -r win-x64 --self-contained -p:PublishSingleFile=true -p:IncludeNativeLibrariesForSelfExtract=true -p:EnableCompressionInSingleFile=true -p:DebugType=none`. It then deletes the native `.pdb` files the Skia packages ship (~120 MB).

## 7. M3 packages

```powershell
dotnet add src/Islet.App package System.Management   # WMI brightness events (version pinned in Directory.Packages.props)
```

## 8. M4: settings window

No new packages. `<UseWPF>true</UseWPF>` and `<Using Include="System.IO" />` were added to the App csproj (see wpf.md).

## 9. CI and first commit

`.github/workflows/build.yml` runs restore, format check, Release build and tests on `windows-latest`. There is no remote yet; add one with `git remote add origin <url>` when ready.

```powershell
git add -A
git commit -m "Scaffold islet: Core logic, Win32/D3D12/Skia host, tests, docs"
```
