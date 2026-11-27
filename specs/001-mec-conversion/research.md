# Research: Nini to Microsoft.Extensions.Configuration (Phases 0-2)

## T004 Nini API inventory
- 751 `.cs` files use `using Nini`. `new IniConfigSource()` ~472 (mostly tests), `AddConfig` ~319, `Save(` 30, `Merge(` 9, `XmlConfigSource` 9 sites, `Configs.Remove` 3, `Configs.Add` 2, `ReplaceKeyValues` 2, `ExpandKeyValues` 1, `GetExpanded` 1.
- `ArgvConfigSource`/`Alias.AddSwitch` only appear in uncompiled legacy code. `Nini.Ini.*` and `Nini.Util.*` are unused.
- Removing the package and adding the facade (namespace `Nini.Config`) produced one compile error (`ConfigCollection.Remove(string)`), now fixed; `Tranquillity.sln` builds with 0 errors.

## Measured Nini behaviour (pinned by `Tests/OpenSim.Configuration.Tests/Golden`)
- Nini keys/sections are case-sensitive; decision: the new system is case-insensitive (documented in Docs/Configuration.md).
- Only `;` starts a comment; `#` lines are errors; quoted values end at the closing quote; first duplicate key wins; a repeated `[Section]` replaced the earlier one in Nini (decision: now merged); keys before a section are dropped; a line without `=` is an error.
- Typed getters throw `ArgumentException` for missing keys without a default; defaults apply only to missing keys, not malformed values; booleans resolve through `AliasText` (only true/false by default).
- `${Section|key}` / `${key}` expand recursively; unresolved references throw in Nini (new pipeline warns by default).

## T007 Parser decision
Custom Nini-compatible parser (`Legacy/LegacyIniParser`), not the stock MEC INI provider: stock rejects duplicate keys, treats `#` and `/` as comments, loses order, and has no `Include-*`. Verified with 43 differential cases.

## Other defaults
- Include paths resolve against the config directory (legacy); `IncludeBase.IncludingFile` is available.
- `OpenSim.xml` legacy fallback not ported. Facade `Save` drops comments.
