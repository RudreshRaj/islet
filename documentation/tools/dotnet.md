# .NET 10

- Docs: https://learn.microsoft.com/dotnet/core/whats-new/dotnet-10/overview
- CLI reference: https://learn.microsoft.com/dotnet/core/tools/
- Central package management: https://learn.microsoft.com/nuget/consume-packages/central-package-management
- `.slnx` solutions: https://learn.microsoft.com/visualstudio/ide/reference/solution-file-slnx

## Commands

```powershell
dotnet build Islet.slnx
dotnet build Islet.slnx -c Release
dotnet test tests/Islet.Core.Tests
dotnet run --project src/Islet.App
dotnet format Islet.slnx                       # fix style
dotnet format Islet.slnx --verify-no-changes   # check only
dotnet list package --outdated                        # update candidates
dotnet add src/Islet.App package <Id> --version <v>
```

## Project notes

- SDK pinned in `global.json` (10.0.404, rolls forward within the feature band).
- `Directory.Build.props` applies to every project: `TreatWarningsAsErrors`, nullable, `EnforceCodeStyleInBuild`. A new warning fails the build.
- Package versions live only in `Directory.Packages.props`; `<PackageReference>` items have no `Version`.
- `nuget.config` clears inherited sources and uses nuget.org only. This machine's user-level NuGet.Config is empty, so restore depends on the repo file.
- Core targets plain `net10.0` (no Windows APIs, testable anywhere). The App targets `net10.0-windows10.0.19041.0`, which brings in the WinRT projections (Composition, GSMTC), and builds `x64` only.
- The App's assembly name is `Islet` (exe: `src/Islet.App/bin/Debug/net10.0-windows10.0.19041.0/win-x64/Islet.exe`).
