# Implementation Plan: Convert Configuration from Nini to Microsoft.Extensions.Configuration

**Branch**: `001-mec-conversion` | **Date**: 2026-11-22 | **Spec**: [spec.md](./spec.md)
**Input**: Feature specification from `specs/001-mec-conversion/spec.md`

## Summary

Replace Nini with `Microsoft.Extensions.Configuration` using a strangler approach. Build one shared configuration pipeline, put a Nini-compatible facade over it so ~770 files compile unchanged, remove Nini, then migrate services to typed `IOptions<T>` incrementally. Relocate configuration files to `config.d/`.

## Technical Context

**Language/Version**: C# / .NET 10 (`global.json`)
**Primary Dependencies**: `Microsoft.Extensions.Configuration` (+ `.Ini`, `.Json`, `.Xml`, `.EnvironmentVariables`, `.CommandLine`), `Microsoft.Extensions.Options(.ConfigurationExtensions)`, `Microsoft.Extensions.Hosting`
**Storage**: N/A (config files; optional remote HTTP source)
**Testing**: Existing test projects under `Tests/`, plus new golden-file tests
**Target Platform**: Linux/Windows, Docker (`compose.yaml`)
**Project Type**: Multi-project server solution (Region, Grid, Money servers, console client)
**Performance Goals**: Config build at startup only; negligible overhead for `GetString` lookups through the facade
**Constraints**: No behavioural regression for existing INI deployments; module API `Initialise(IConfigSource)` preserved during migration; configuration complete before any service starts
**Scale/Scope**: ~770 files use `Nini.Config`; ~220 module `Initialise(IConfigSource)`; ~166 test files; 3 duplicated loaders

## Constitution Check

No project constitution file exists. Applicable repository guidance: `AGENTS.md`, `ARCHITECTURE.md`, `Docs/PLUGIN_MIGRATION_PLAN.md`, `Docs/HostedService*.md`. Gates:

- Preserve plugin compatibility: PASS (facade).
- Tests accompany behaviour changes: PASS (golden tests).
- No secrets committed to config: needs review in Phase 4.

## Project Structure

### Documentation (this feature)

```text
specs/001-mec-conversion/
├── spec.md
├── plan.md
└── tasks.md
```

### Source Code (repository root)

```text
Source/
├── OpenSim.Configuration/            # NEW: pipeline, providers, facade, options
│   ├── Manifest/                     # top-level INI manifest parser
│   ├── Providers/                    # legacy INI (Include-*), URL provider
│   ├── PostProcessing/               # ${Section|key} resolver
│   ├── Facade/                       # IConfigSource/IConfig over IConfiguration
│   └── Options/                      # option classes + registration
├── OpenSim.Server.Base/Hosting/      # existing AddOpenSimIniFiles -> delegate to new project
├── OpenSim.Server.RegionServer/      # remove ConfigurationLoader.cs
├── OpenSim.Server.GridServer/        # remove GridServerConfigSource.cs
├── OpenSim.Server.MoneyServer/       # MoneyServerConfigSource.cs -> new pipeline
config.d/                             # NEW: INI, Regions/, config-include/
Tests/
└── OpenSim.Configuration.Tests/      # NEW: golden, provider, resolver, facade tests
```

**Structure Decision**: Add a dedicated `OpenSim.Configuration` project referenced by `OpenSim.Framework` consumers and the host projects, so the facade lives below modules and the hosts share one builder.

## Phases

### Phase 0: Research and baseline
Inventory Nini API usage (`GetKeys`, `GetValues`, `Set`, `Save`, `Merge`, `AddConfig`, aliases, null-section checks). Decide INI parser semantics (comments, quotes, case, duplicate sections). Capture golden key/value maps from Nini for all four shipped configs. Resolve the spec open questions.

### Phase 1: Core pipeline
Create `OpenSim.Configuration`. Implement the manifest parser, the legacy INI source with `Include-*`, the `${Section|key}` post-processor, the URL provider, and the builder that layers files, URL, environment and command line. Configuration must be fully built before the host starts any service.

### Phase 2: Nini-compatible facade
Implement `IConfigSource`/`IConfig` over MEC with Nini semantics (null on missing section, case-insensitive keys, in-memory `Set` via a top-precedence memory layer, defined `Save` behaviour). Swap the Nini package for the facade; solution compiles unchanged. Run golden and full test suites.

### Phase 3: Host consolidation (single configuration entry point)
Today configuration is spread over three stages in each host `Program.cs`: (1) `ConfigureAppConfiguration` adds ini files to the host `IConfiguration`, (2) `ConfigureContainer`/Autofac registration (`RegisterServices`) reads and adjusts configuration while registering plugins, and (3) `ConfigurationLoader`/`GridServerConfigSource`/`LegacyIniConfigSourceAccessor` re-read files into a Nini source.

Target: one function, `HostConfiguration.Build(HostConfigurationOptions)` (in `OpenSim.Configuration`, a thin wrapper over `OpenSimConfigurationBuilder`), called exactly once at the top of each host `Program.cs` before `Host.CreateDefaultBuilder`. It performs every step: locate manifest/`--config`, read all files and URLs, includes, environment, command line, `${}` resolution, and returns `OpenSimConfiguration` (MEC root plus facade). The host then does only:
- `builder.ConfigureAppConfiguration(c => c.Sources.Clear(); c.AddConfiguration(cfg.Root))` (no file reading),
- `services.AddSingleton(cfg)`, `AddSingleton<IConfiguration>`, and `AddSingleton<IConfigSource>(_ => cfg.ToConfigSource())` for the facade,
- Autofac `ConfigureContainer` registers plugins only and reads configuration solely from injected `IConfiguration`/`IConfigSource`; it never opens files.

Delete `ConfigurationLoader`, `GridServerConfigSource`, `MoneyServerConfigSource` and `LegacyIniConfigSourceAccessor`. Add the `--config` command-line parameter. Success criterion: a repo-wide search finds file reads of configuration in only `OpenSim.Configuration`.

### Phase 4: Layout migration
Move config to `config.d/`; update csproj copy rules, Dockerfiles, `compose.yaml`, `compose.mounts.yaml`, packaging, and `RegionLoaderFileSystem`. Provide a legacy manifest and migration notes.

### Phase 5: Typed options
Add option classes and `IOptions<T>` registration driven by the manifest, with `ValidateOnStart`. Convert `Server.Handlers` and `Services.*` first, then modules over time.

### Phase 6: Cleanup and docs
Remove the Nini license entry and any remaining references; update `ARCHITECTURE.md`, `AGENTS.md`, and the plugin docs.

## Risks

| Risk | Mitigation |
|------|------------|
| Parser differences between Nini and MEC INI | Golden tests; custom parser if needed |
| Missing section semantics (null vs empty) | Facade preserves Nini behaviour |
| Runtime `Set`/`Save` usage | Decide in Phase 0; overrides file |
| Per-region config polluting global config | Separate builder/source for `Regions/` |
| Third-party plugins break | Keep facade public through the next release |
| Remote config security | HTTPS-only default, timeout, fail closed |
| Large diff / merge conflicts | Facade first; per-project option conversions in small PRs |

## Complexity Tracking

| Violation | Why Needed | Simpler Alternative Rejected Because |
|-----------|------------|--------------------------------------|
| New facade layer | Avoids touching ~770 files at once | Big-bang rewrite is too risky to review and test |
