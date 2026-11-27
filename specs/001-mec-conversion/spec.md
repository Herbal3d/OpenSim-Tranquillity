# Feature Specification: Convert Configuration from Nini to Microsoft.Extensions.Configuration

**Feature Branch**: `001-mec-conversion`
**Created**: 2026-11-22
**Status**: Draft
**Input**: "Convert the configuration system from Nini to Microsoft.Extensions.Configuration (MEC). Move all configuration out of `bin/` into `config.d/`, support multiple sources (INI, XML, JSON, URL, environment, command line), a top-level INI manifest, legacy INI compatibility, and typed per-service option classes available through DI."

## Background

Roughly 770 source files use `Nini.Config` (`IConfigSource`/`IConfig`), including about 220 `Initialise(IConfigSource)` module entry points. Config loading (`Include-*` expansion and `${Section|key}` substitution) is duplicated in `RegionServer/ConfigurationLoader.cs`, `GridServer/GridServerConfigSource.cs` and `Server.Base/Hosting/LegacyIniConfigSourceAccessor.cs`. `Server.Base` already has `AddOpenSimIniFiles` (MEC INI provider) used by MoneyServer. Nini has no `IOptions` or DI integration.

## User Scenarios & Testing *(mandatory)*

### User Story 1 - Existing deployments keep working (Priority: P1)

A grid operator with existing INI files (`OpenSim.ini`-style, `config-include/*.ini`, `Regions/*.ini`) upgrades and starts the server with no config changes beyond an optional legacy top-level file.

**Why this priority**: Without behavioural parity the conversion is a regression for all users.

**Independent Test**: Load each shipped configuration set (Standalone, StandaloneHypergrid, Grid, GridHypergrid) with the old Nini loader and the new pipeline; the resolved key/value maps are identical.

**Acceptance Scenarios**:

1. **Given** a legacy configuration using `Include-*` directives, **When** the server starts, **Then** all included files are loaded in the same precedence order as before.
2. **Given** values using `${Section|key}` (e.g. `${OSSL|osslParcelOG}` macros), **When** configuration is built, **Then** each reference is replaced with the referenced value, including nested references.
3. **Given** a key looked up with different casing, **When** read, **Then** the same value is returned as with Nini.

---

### User Story 2 - Top-level manifest selects configuration (Priority: P1)

An operator provides a top-level INI file (or URL) via a command-line parameter. It lists the config files/sources to load and the option classes to bind for DI.

**Why this priority**: It is the core organizing mechanism for multiple configs and remote-only configuration.

**Independent Test**: Start with `--config=<manifest>` pointing at two different manifests; each produces its own effective configuration.

**Acceptance Scenarios**:

1. **Given** a manifest listing files A, B, C, **When** loaded, **Then** later entries override earlier ones.
2. **Given** a manifest URL, **When** the server starts with no local config files, **Then** all configuration comes from the remote source.
3. **Given** a legacy layout and no manifest, **When** started, **Then** a built-in legacy manifest reproduces the old include order.

---

### User Story 3 - Config relocated to `config.d/` (Priority: P2)

A Docker/packaging user mounts a single `config.d/` directory (sibling of `bin/`) to replace all configuration, including `Regions/` and `config-include/`.

**Independent Test**: A container started with only a mounted `config.d/` runs with that configuration; `bin/` holds no configuration files.

**Acceptance Scenarios**:

1. **Given** a build output, **When** inspected, **Then** no INI/Region/config-include files remain in `bin/`.
2. **Given** `compose.yaml`, **When** a `config.d/` volume is mounted, **Then** the services use it.

---

### User Story 4 - Layered sources and overrides (Priority: P2)

An operator overrides settings with JSON/XML files, environment variables or command-line arguments without editing INI files.

**Acceptance Scenarios**:

1. **Given** the same key in INI, environment and command line, **When** read, **Then** command line wins over environment, which wins over files.
2. **Given** a JSON or XML file listed in the manifest, **When** loaded, **Then** its values appear as `Section:Key`.
3. **Given** a URL returning JSON or XML, **When** loaded, **Then** its values are merged like a file.

---

### User Story 5 - Typed options for services (Priority: P3)

A developer gets a service's settings from an injected `IOptions<TOptions>` bound at startup instead of calling `IConfigSource.GetString(...)`.

**Acceptance Scenarios**:

1. **Given** an options class registered in the manifest, **When** the host builds, **Then** it is populated and injectable.
2. **Given** missing required values, **When** the host starts, **Then** startup fails with a clear validation error.

---

### Edge Cases

- Missing optional file or section (Nini returns null for a missing section; MEC returns an empty section; the facade must preserve existing behaviour).
- Include cycles and `${}` reference cycles must be detected and reported, not loop.
- Unresolvable `${Section|key}` reference: warn and leave or fail (configurable; default warn).
- Remote source unreachable, slow, non-HTTPS or malformed: fail closed with a clear error and a timeout.
- Duplicate `[Section]` across files must merge per key.
- Per-region `Regions/*.ini` files must not pollute global configuration.
- Runtime `Set`/`Save` calls (about 120 and 44 call sites) must keep working or have a defined replacement.
- Third-party plugins/addons still compiled against `IConfigSource`.

## Requirements *(mandatory)*

### Functional Requirements

- **FR-001**: System MUST build configuration with `Microsoft.Extensions.Configuration` (`IConfigurationRoot`) before any service or module starts; no component may read configuration until it is complete.
- **FR-002**: System MUST support INI, XML, JSON, URL (XML or JSON), environment variable and command-line sources.
- **FR-003**: System MUST support a top-level INI manifest that lists configuration sources in precedence order and names option classes to bind and register for DI.
- **FR-004**: System MUST accept a command-line parameter naming the top-level manifest file or URL.
- **FR-005**: System MUST support a legacy manifest/loader that preserves existing INI file placement and order, and MUST provide a replacement for Nini's `Include-*` directive (resolved relative to the including file, with cycle detection).
- **FR-006**: System MUST implement post-processing that replaces `${Section|key}` with the referenced value (nested and recursive).
- **FR-007**: System MUST provide a custom configuration provider that fetches configuration from a URL.
- **FR-008**: System MUST move all configuration files (INI, `Regions/`, `config-include/`) from `bin/` to `config.d/` and update build output, Docker and packaging accordingly.
- **FR-009**: System MUST support typed options classes bound via `IOptions<T>` for services, with validation on start.
- **FR-010**: System MUST provide a Nini-compatible facade (`IConfigSource`/`IConfig` over MEC) so existing modules compile and behave the same during migration.
- **FR-011**: System MUST remove the Nini dependency and the three duplicate loaders when migration is complete.
- **FR-012**: System MUST define behaviour for runtime `Set` and `Save`.
- **FR-013**: Configuration keys MUST remain case-insensitive.

### Key Entities

- **Manifest**: Top-level INI naming sources, order and option classes.
- **Configuration Source**: INI, JSON, XML, URL, env or command-line input.
- **Options Class**: Typed per-service settings bound from a section.
- **Facade**: Nini-compatible adapter over `IConfiguration`.

## Success Criteria *(mandatory)*

### Measurable Outcomes

- **SC-001**: Golden-file comparison of resolved configuration for all four shipped config sets is identical between the Nini and MEC pipelines.
- **SC-002**: The full existing test suite passes with the facade and no Nini package reference.
- **SC-003**: Zero configuration files in `bin/` of the build output.
- **SC-004**: One configuration loader implementation is used by RegionServer, GridServer, MoneyServer and ConsoleClient.
- **SC-005**: A server starts using only a remote manifest URL plus environment variables in a container.
- **SC-006**: At least the Server.Handlers and Services.* projects use `IOptions<T>` by the end of the first release.

## Assumptions

- .NET 10 (`Microsoft.Extensions.Configuration.*` 10.x) is used, consistent with the existing `Server.Base` reference.
- The `Initialise(IConfigSource)` plugin interface stays supported through the facade until a later major version.
- Environment variables use an `OPENSIM_` prefix with `__` as the section separator.

## Open Questions

- DECISION (default, revisit): runtime `Save` in the facade writes data only (comments are not preserved) to the original path; no overrides file yet (Phase 7 may add `config.d/`).
- DECISION (default): remote config is HTTPS-only (opt-in `AllowInsecureHttp`), 30s timeout, 4 MB cap, optional Authorization header, fail closed. Signing is not implemented.
- DECISION (default): the `Nini.Config` facade stays public through the next release; deprecate after typed options land.
- DECISION (default): `Regions/*.ini` stays INI.
- DECISION (default): live reload is out of scope (`reloadOnChange=false`).

## Decisions (user-confirmed)
- Case-insensitive keys and sections (changed from Nini).
- HTTPS-only remote configuration.
- Duplicate sections are merged.
- Unresolved `${}` references warn only.
- XML format stays accepted; migrate to Microsoft.Extensions.Configuration.Xml eventually.
- `Save` may lose comments for now.
All are listed in `Docs/Configuration.md` under "Changes from Legacy".
