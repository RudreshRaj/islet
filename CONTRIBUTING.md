# Contributing

Thanks for helping make Islet better. Bug reports, ideas and pull requests are all welcome.

## Before you start

- Read [documentation/architecture.md](documentation/architecture.md). It explains how the app is put together, and its **How to add a feature** section is the checklist for new work.
- For anything bigger than a fix, open an issue first so we can agree on the shape.

## Setup

You need Windows 10 2004+ (build 19041) or Windows 11, a Direct3D 12 GPU and the .NET 10 SDK.

```powershell
dotnet build Islet.slnx -c Release
dotnet test
dotnet run --project src/Islet.App     # quit any installed copy first; only one instance runs
```

[documentation/README.md](documentation/README.md) lists the developer switches that open a panel, flyout or the launcher without hovering, and the demo mode used for screenshots.

## Conventions

- **Logic in Core, Windows calls in App.** `Islet.Core` has no OS calls and is covered by xUnit tests. `Islet.App` wraps Windows APIs in services under `Services/<Feature>/`.
- **One feature, one set of files.** `Window/IslandWindow.<Feature>.cs`, `Scene/IslandScene.<Feature>.cs`, `Services/<Feature>/`, `documentation/features/<feature>.md`.
- **User-visible text** goes in `src/Islet.App/Strings/Strings.resx` with a translation in every `Strings.<lang>.resx`. A test checks that they match.
- **Comments explain why, not what.** Name things so the code reads on its own.
- **Formatting** is enforced: run `dotnet format Islet.slnx` before committing. CI runs the format check, the build (warnings are errors) and the tests.
- **Commit messages** are short and in the imperative, describing what changed for the user.

## Pull requests

- Keep each PR to one change, with tests for Core logic.
- Update the feature page in `documentation/features/` when behaviour changes.
- Add a screenshot or short clip for visual changes.
