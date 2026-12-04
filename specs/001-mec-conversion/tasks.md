# Tasks: Convert Configuration from Nini to Microsoft.Extensions.Configuration

**Input**: Design documents from `specs/001-mec-conversion/`
**Prerequisites**: plan.md, spec.md

**Format**: `[ID] [P?] [Story] Description`. `[P]` = can run in parallel; `[USn]` maps to a user story in spec.md.

## Phase 1: Setup

- [x] T001 Create `Source/OpenSim.Configuration/OpenSim.Configuration.csproj` and add it to `Tranquillity.sln`
- [x] T002 [P] Create `Tests/OpenSim.Configuration.Tests/` project and add it to the solution
- [x] T003 [P] Add `Microsoft.Extensions.Configuration.*` and `Microsoft.Extensions.Options.*` package references (Ini, Json, Xml, EnvironmentVariables, CommandLine)

## Phase 2: Foundational (blocks all user stories)

- [x] T004 Inventory Nini API usage across `Source/`, `Addons/` and `Tests/` (`GetKeys`, `GetValues`, `Set`, `Save`, `Merge`, `AddConfig`, aliases, null-section checks); record in `specs/001-mec-conversion/research.md`
- [x] T005 Resolve spec open questions (Save behaviour, HTTPS policy, facade lifetime, Regions format, live reload) and update spec.md
- [x] T006 Write a tool/test that loads each shipped config set (Standalone, StandaloneHypergrid, Grid, GridHypergrid) with Nini and writes golden key/value maps to `Tests/OpenSim.Configuration.Tests/Golden/`
- [x] T007 Document INI parser semantic differences (comments, quotes, case, duplicate sections) between Nini and MEC INI; decide on stock vs custom parser
- [x] T008 Implement the shared `ConfigurationBuilder` entry point in `Source/OpenSim.Configuration/OpenSimConfigurationBuilder.cs` (config complete before host start)

**Checkpoint**: baseline captured; pipeline skeleton exists.

## Phase 3: User Story 1 - Existing deployments keep working (P1)

- [ ] T009 [P] [US1] Tests for `Include-*` expansion (relative paths, nesting, cycles) in `Tests/OpenSim.Configuration.Tests/IncludeTests.cs`
- [ ] T010 [P] [US1] Tests for `${Section|key}` resolution (nested, missing, cycles) using `osslEnable.ini` macros in `Tests/OpenSim.Configuration.Tests/ReferenceResolverTests.cs`
- [x] T011 [US1] Implement legacy INI source with `Include-*` in `Source/OpenSim.Configuration/Providers/LegacyIniConfigurationSource.cs`
- [x] T012 [US1] Implement `${Section|key}` post-processor in `Source/OpenSim.Configuration/PostProcessing/ReferenceResolver.cs`
- [ ] T013 [US1] Golden comparison test: new pipeline vs Nini maps for all four configs
- [ ] T014 [US1] Case-insensitivity and duplicate-section merge tests

**Checkpoint**: legacy configs resolve identically (SC-001).

## Phase 4: User Story 2 - Top-level manifest (P1)

- [ ] T015 [P] [US2] Manifest parser tests in `Tests/OpenSim.Configuration.Tests/ManifestTests.cs`
- [x] T016 [US2] Implement manifest parser (source list, order, option class names) in `Source/OpenSim.Configuration/Manifest/`
- [ ] T017 [US2] Add `--config=<file|url>` command-line parameter handling in `OpenSim.Server.Base/Hosting`
- [ ] T018 [US2] Author a built-in legacy manifest reproducing current include order for Standalone and Grid
- [ ] T019 [US2] Test: two manifests yield two distinct effective configurations

## Phase 5: User Story 4 - Layered sources and URL (P2)

- [ ] T020 [P] [US4] URL provider tests (JSON, XML, timeout, non-HTTPS, malformed) in `Tests/OpenSim.Configuration.Tests/UrlProviderTests.cs`
- [x] T021 [US4] Implement URL configuration provider in `Source/OpenSim.Configuration/Providers/UrlConfigurationProvider.cs`
- [ ] T022 [US4] Wire JSON/XML file sources and `OPENSIM_` environment and command-line layers; test precedence (command line > env > files)

## Phase 6: Nini-compatible facade (foundation for migration, P1)

- [ ] T023 [P] Facade tests for `GetString/GetInt/GetBoolean/GetFloat/GetDouble/GetLong`, `Get`, `Set`, `GetKeys`, `GetValues`, null-section behaviour
- [x] T024 Implement `IConfigSource`/`IConfig` over `IConfiguration` in `Source/OpenSim.Configuration/Facade/`
- [x] T025 Implement `Set` (in-memory top layer), `Merge`, `AddConfig`, and `Save` per T005 decision
- [x] T026 Replace the Nini package reference with the facade; fix compile errors solution-wide
- [ ] T027 Run the full test suite and golden tests; fix regressions

**Checkpoint**: Nini removed from dependencies, behaviour unchanged (SC-002).

## Phase 7: Host consolidation (P1)

- [x] T027a Add `HostConfiguration.Build(HostConfigurationOptions)` in `OpenSim.Configuration`: the one function that performs all configuration steps and returns `OpenSimConfiguration`
- [x] T028 [P] Switch RegionServer `Program.cs` to call `HostConfiguration.Build` once before the host builder; remove file reading from `ConfigureAppConfiguration`, configuration access from Autofac registration, and `ConfigurationLoader.cs`
- [x] T029 [P] Switch GridServer to the shared builder; remove `GridServerConfigSource.cs`
- [x] T030 [P] Switch MoneyServer (`MoneyServerConfigSource.cs`, `Program.cs`) to the shared builder
- [ ] T031 [P] Switch `OpenSim.ConsoleClient` and `ServerUtils`/`ServerBase` usages
- [x] T032 Remove `LegacyIniConfigSourceAccessor`; register `IConfiguration` and the facade in DI
- [ ] T033 Move per-region `Regions/*.ini` loading (`RegionLoaderFileSystem`) onto a separate source

**Checkpoint**: single loader implementation (SC-004).

## Phase 8: User Story 3 - `config.d/` layout (P2)

- [ ] T034 [US3] Create `config.d/` and move INI files, `Regions/` and `config-include/`; reorganize and rename files
- [ ] T035 [US3] Update csproj copy rules so output `bin/` holds no configuration (SC-003)
- [ ] T036 [P] [US3] Update Dockerfiles, `compose.yaml` and `compose.mounts.yaml` for the `config.d/` mount
- [ ] T037 [P] [US3] Update packaging/installer and `appveyor.yml` paths
- [ ] T038 [US3] Container smoke test with only a mounted `config.d/` and with only a remote manifest URL (SC-005)
- [ ] T039 [US3] Migration notes in release notes and docs

## Phase 9: User Story 5 - Typed options (P3)

- [ ] T040 [P] [US5] Options registration infrastructure (manifest-driven class binding, `ValidateOnStart`) in `Source/OpenSim.Configuration/Options/`
- [ ] T041 [P] [US5] Options tests: binding, defaults, validation failure
- [ ] T042 [US5] Convert `Source/OpenSim.Server.Handlers` to `IOptions<T>`
- [ ] T043 [US5] Convert `Source/OpenSim.Services.*` to `IOptions<T>`
- [ ] T044 [US5] Convert region modules (`Region.CoreModules`, `OptionalModules`, `LindenCaps`) in batches; one PR per project

## Phase 10: Polish

- [ ] T045 Remove the Nini license entry and stale references (`ThirdPartyLicenses/Nini.txt`)
- [ ] T046 [P] Update `ARCHITECTURE.md`, `AGENTS.md`, `Docs/PLUGIN_MIGRATION_PLAN.md`, `Docs/HostedService*.md`
- [ ] T047 [P] Security review of the URL provider and secrets handling
- [ ] T048 Final full-solution build, test run, and Docker smoke test

## Dependencies and Order

- Phase 1 → Phase 2 → everything else.
- US1 and US2 (Phases 3–4) and the URL work (Phase 5) can proceed in parallel after Phase 2.
- Phase 6 (facade) needs Phases 3–5; Phase 7 needs Phase 6; Phase 8 needs Phase 7; Phase 9 can start after Phase 7 and continues past release.
- `[P]` tasks touch different files and can be done concurrently.

## MVP

Phases 1–3 and 6 (legacy configs resolve identically and Nini is removed behind the facade).
