# xUnit

- Docs: https://xunit.net/docs/getting-started/v2/getting-started
- `dotnet test`: https://learn.microsoft.com/dotnet/core/tools/dotnet-test

## Commands

```powershell
dotnet test tests/Islet.Core.Tests
dotnet test tests/Islet.Core.Tests --filter "FullyQualifiedName~IslandController"
dotnet test tests/Islet.Core.Tests --collect:"XPlat Code Coverage"   # coverlet, writes coverage.cobertura.xml
```

## Project notes

- Only Core is unit-tested. It takes time as a `TimeSpan` argument (no clock inside), so tests drive animation and timeouts deterministically.
- Files: `SpringTests` (settling, stability), `IslandControllerTests` (mode transitions, collapse delay, HUD precedence and expiry, occlusion), `RulesAndLayoutTests` (fullscreen detection, hit-testing, layout bounds).
- App behaviour (window, GPU, composition, services) is verified manually; see the checklist in the root README.
