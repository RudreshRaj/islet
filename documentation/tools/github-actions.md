# GitHub Actions

- Docs: https://docs.github.com/actions
- setup-dotnet: https://github.com/actions/setup-dotnet

## Workflow (`.github/workflows/build.yml`)

Runs on push to `main` and on pull requests, on `windows-latest`:

1. `actions/setup-dotnet` with `global-json-file: global.json`
2. `dotnet restore Islet.slnx`
3. `dotnet format --verify-no-changes`
4. `dotnet build -c Release`
5. `dotnet test` (Core tests)

## Project notes

- Windows runner is required: the App targets `net10.0-windows` and generates Win32 bindings.
- `.gitattributes` forces LF so the format check matches `.editorconfig` on the Windows runner.
- Not active until the repo has a GitHub remote: `git remote add origin <url>`, then `git push -u origin main`.
