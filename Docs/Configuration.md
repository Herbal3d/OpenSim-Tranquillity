# Configuration System

Configuration is assembled once, before any service starts, by `OpenSimConfigurationBuilder`
(`Source/OpenSim.Configuration`). The result is exposed as a Microsoft.Extensions.Configuration
`IConfigurationRoot` (keys `Section:Key`) and, for existing code, as a Nini-compatible
`IConfigSource` facade (namespace `Nini.Config`).

## Single entry point (planned, Phase 3)

All hosts will call one function, `HostConfiguration.Build(...)`, once before the host builder is
created. DI registration (Autofac) and the host only consume the result through `IConfiguration`
and `IConfigSource`; nothing else reads configuration files.

## How the configuration is built

Layers are applied in order; later layers override earlier ones.

1. **Manifest (optional).** An INI file (or https URL) with `[Sources]` listing files/URLs in
   increasing precedence (`?` prefix = optional; `ini:`, `json:`, `xml:`, `url:` prefix or the file
   extension selects the format) and `[Options]` naming option classes (binding comes in a later phase).
2. **Legacy INI set.** Master file (`RegionServerDefaults.ini`), then each ini file, in order.
   After every file, all `Include-*` keys in the merged result name more files (wildcards allowed);
   each is loaded once and overrides the including file. Relative includes resolve against the
   config directory (or the including file with `IncludeBase.IncludingFile`). Then an optional
   override directory is applied.
3. **Other files.** `.json` (nested keys joined with `:`), `.xml` (Nini XML format) or INI.
4. **Remote sources.** https URLs (JSON, Nini XML or INI), 30 s timeout, 4 MB cap, optional
   Authorization header, fail closed.
5. **Environment variables** `OPENSIM_Section__Key=value`.
6. **Command line** `--Section:Key=value` (no section means `[Startup]`).
7. **Reference resolution.** `${Section|key}` and `${key}` are expanded recursively with cycle
   detection. Unresolved references log a warning and are left as written.

Within one source: only `;` starts a comment, quoted values end at the closing quote, the first
duplicate key wins, a line without `=` is an error.

## Changes from Legacy

| Area | Legacy (Nini) | Now |
|---|---|---|
| Case sensitivity | Section and key names case-sensitive | **Case-insensitive** (`CaseSensitive = true` on a facade source restores legacy matching) |
| Duplicate sections | A repeated `[Section]` discarded the earlier one | Repeated sections are **merged** (first duplicate key wins) |
| Remote configuration | `http` or `https` | **HTTPS only** (plain http refused unless `AllowInsecureHttp` is set) |
| Unresolved `${}` | Threw an exception | **Warning**; text left unchanged |
| `Save` | Preserved comments | **Comments are lost**; data only (for now) |
| XML | Nini XML | Still accepted; to move to Microsoft.Extensions.Configuration.Xml eventually |
| `OpenSim.xml` fallback | Supported | Not ported |
