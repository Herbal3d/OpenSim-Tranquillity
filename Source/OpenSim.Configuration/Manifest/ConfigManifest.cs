/*
 * Copyright (c) 2025, Tranquillity - OpenSimulator NGC
 * Utopia Skye LLC
 *
 * This Source Code Form is subject to the terms of the
 * Mozilla Public License, v. 2.0. If a copy of the MPL was not distributed
 * with this file, You can obtain one at http://mozilla.org/MPL/2.0/.
 */

using OpenSim.Configuration.Legacy;
using OpenSim.Configuration.Providers;

namespace OpenSim.Configuration.Manifest;

public enum ManifestSourceKind
{
    /// <summary>Legacy INI with <c>Include-*</c> expansion.</summary>
    LegacyIni,
    Json,
    Xml,
    /// <summary>Remote http(s) document (format detected from the response).</summary>
    Url
}

public sealed record ManifestSource(string Location, ManifestSourceKind Kind, bool Optional);

/// <summary>An option class (by type name) bound from a configuration section; consumed by the typed-options phase.</summary>
public sealed record ManifestOption(string TypeName, string Section);

/// <summary>
/// Top-level INI file that lists the configuration sources to load (in increasing precedence)
/// and the option classes to bind. Example:
/// <code>
/// [Sources]
/// Defaults  = RegionServerDefaults.ini
/// Site      = config.d/OpenSim.ini
/// Overrides = json:config.d/overrides.json
/// Remote    = https://config.example.org/region.json
/// Optional1 = ?config.d/local.ini
///
/// [Options]
/// OpenSim.Server.Handlers.GridServiceOptions = GridService
/// </code>
/// A source is a file path (relative to the manifest) or http(s) URL. The kind is taken from an
/// optional <c>ini:</c>, <c>json:</c>, <c>xml:</c> or <c>url:</c> prefix, else from the extension
/// (.json, .xml; everything else is legacy INI). A leading <c>?</c> marks the source optional.
/// </summary>
public sealed class ConfigManifest
{
    public IReadOnlyList<ManifestSource> Sources { get; init; } = Array.Empty<ManifestSource>();

    public IReadOnlyList<ManifestOption> Options { get; init; } = Array.Empty<ManifestOption>();

    public static ConfigManifest Parse(string text, string? baseLocation = null)
    {
        IniData data = LegacyIniParser.Parse(text, baseLocation, StringComparer.OrdinalIgnoreCase, StringComparer.OrdinalIgnoreCase);
        return FromData(data, baseLocation);
    }

    public static ConfigManifest Load(string pathOrUrl, UrlConfigLoaderOptions? urlOptions = null, HttpClient? client = null)
    {
        if (UrlConfigLoader.IsHttpUri(pathOrUrl))
        {
            IniData data = new UrlConfigLoader(urlOptions, client).Load(pathOrUrl, StringComparer.OrdinalIgnoreCase, StringComparer.OrdinalIgnoreCase);
            return FromData(data, pathOrUrl);
        }

        return Parse(File.ReadAllText(pathOrUrl), Path.GetFullPath(pathOrUrl));
    }

    private static ConfigManifest FromData(IniData data, string? baseLocation)
    {
        var sources = new List<ManifestSource>();
        IniSectionData? s = data.GetSection("Sources");
        if (s is not null)
            foreach (var kv in s.Values)
                if (!string.IsNullOrWhiteSpace(kv.Value))
                    sources.Add(ParseSource(kv.Value.Trim(), baseLocation));

        var options = new List<ManifestOption>();
        IniSectionData? o = data.GetSection("Options");
        if (o is not null)
            foreach (var kv in o.Values)
                options.Add(new ManifestOption(kv.Key, kv.Value));
        return new ConfigManifest { Sources = sources, Options = options };
    }

    private static ManifestSource ParseSource(string value, string? baseLocation)
    {
        bool optional = false;
        if (value.StartsWith('?'))
        {
            optional = true;
            value = value.Substring(1).TrimStart();
        }

        ManifestSourceKind? kind = null;
        foreach (var (prefix, k) in new[]
                 {
                     ("ini:", ManifestSourceKind.LegacyIni), ("json:", ManifestSourceKind.Json),
                     ("xml:", ManifestSourceKind.Xml), ("url:", ManifestSourceKind.Url)
                 })
        {
            if (value.StartsWith(prefix, StringComparison.OrdinalIgnoreCase))
            {
                kind = k;
                value = value.Substring(prefix.Length).TrimStart();
                break;
            }
        }

        string location = Absolute(value, baseLocation);
        kind ??= UrlConfigLoader.IsHttpUri(location)
            ? ManifestSourceKind.Url
            : Path.GetExtension(location).ToLowerInvariant() switch
            {
                ".json" => ManifestSourceKind.Json,
                ".xml" => ManifestSourceKind.Xml,
                _ => ManifestSourceKind.LegacyIni
            };

        return new ManifestSource(location, kind.Value, optional);
    }

    private static string Absolute(string location, string? baseLocation)
    {
        if (UrlConfigLoader.IsHttpUri(location) || baseLocation is null)
            return location;

        if (UrlConfigLoader.IsHttpUri(baseLocation))
            return new Uri(new Uri(baseLocation), location).ToString();

        return Path.GetFullPath(Path.Combine(Path.GetDirectoryName(baseLocation)!, location));
    }
}
