/*
 * Copyright (c) 2025, Tranquillity - OpenSimulator NGC
 * Utopia Skye LLC
 *
 * This Source Code Form is subject to the terms of the
 * Mozilla Public License, v. 2.0. If a copy of the MPL was not distributed
 * with this file, You can obtain one at http://mozilla.org/MPL/2.0/.
 */

using OpenSim.Configuration.Legacy;

namespace OpenSim.Configuration;

/// <summary>Everything a server host needs to tell <see cref="HostConfiguration.Build"/> where its configuration comes from.</summary>
public sealed class HostConfigurationOptions
{
    /// <summary>A manifest file or https URL (<c>--config</c>). When set it replaces the legacy ini options.</summary>
    public string? Manifest { get; set; }

    /// <summary>Lowest-precedence ini file or URL (<c>--inimaster</c>); <c>none</c> or empty disables it.</summary>
    public string? Master { get; set; }

    /// <summary>When false (RegionServer) a missing master file is an error; Grid and Money skip it.</summary>
    public bool MasterOptional { get; set; } = true;

    /// <summary>Ini files or URLs in increasing precedence (<c>--inifile</c>).</summary>
    public IList<string> IniFiles { get; } = new List<string>();

    /// <summary>Used when <see cref="IniFiles"/> is empty (the RegionServer reads <c>OpenSim.ini</c>).</summary>
    public string? DefaultIniFile { get; set; }

    /// <summary>Directory whose <c>*.ini</c> files override the rest (<c>--inidirectory</c>).</summary>
    public string? IniDirectory { get; set; }

    /// <summary>Directory that relative file names are resolved against.</summary>
    public string BaseDirectory { get; set; } = Directory.GetCurrentDirectory();

    /// <summary>When true, finding no configuration file at all is not an error.</summary>
    public bool AllowNoSources { get; set; } = true;

    /// <summary>Highest-precedence values, keyed <c>Section:Key</c> (the parsed command line).</summary>
    public IDictionary<string, string> Overrides { get; } = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);

    /// <summary>Sections that must exist even if no file defines them (the legacy code dereferences them).</summary>
    public IList<string> EnsureSections { get; } = new List<string>();

    /// <summary>Prefix of environment variables that override settings (<c>OPENSIM_Section__Key</c>); null disables.</summary>
    public string? EnvironmentPrefix { get; set; } = "OPENSIM_";

    public bool AllowInsecureHttp { get; set; }

    public Action<string>? Log { get; set; }
}

/// <summary>
/// The one function that builds a server's configuration. It runs once, before the generic host is
/// created: locate the manifest or ini set, read files and URLs, expand includes, apply environment
/// and command-line values, import <c>[Environment]</c>, and resolve <c>${}</c> references.
/// Nothing else in a host reads configuration files.
/// </summary>
public static class HostConfiguration
{
    public static OpenSimConfiguration Build(HostConfigurationOptions options)
    {
        ArgumentNullException.ThrowIfNull(options);

        var builder = new OpenSimConfigurationBuilder { Log = options.Log };
        builder.Url.AllowInsecureHttp = options.AllowInsecureHttp;

        if (!string.IsNullOrWhiteSpace(options.Manifest))
        {
            builder.AddManifest(options.Manifest);
        }
        else
        {
            builder.AddLegacyIni(legacy =>
            {
                legacy.BaseDirectory = Path.GetFullPath(options.BaseDirectory);
                legacy.MasterOptional = options.MasterOptional;
                legacy.AllowNoSources = options.AllowNoSources;
                legacy.IniDirectory = options.IniDirectory;

                if (!string.IsNullOrWhiteSpace(options.Master)
                    && !string.Equals(options.Master, "none", StringComparison.OrdinalIgnoreCase))
                    legacy.Master = options.Master;

                IEnumerable<string> files = options.IniFiles.Count > 0
                    ? options.IniFiles
                    : string.IsNullOrWhiteSpace(options.DefaultIniFile) ? [] : [options.DefaultIniFile];
                foreach (string file in files)
                    legacy.IniFiles.Add(file);
            });
        }

        if (options.EnvironmentPrefix is not null)
            builder.AddEnvironmentVariables(options.EnvironmentPrefix);

        var overrides = new IniData(StringComparer.OrdinalIgnoreCase, StringComparer.OrdinalIgnoreCase);
        foreach (string section in options.EnsureSections)
            overrides.GetOrAddSection(section);
        foreach (var kv in options.Overrides)
        {
            int colon = kv.Key.IndexOf(':');
            if (colon > 0)
                overrides.Set(kv.Key[..colon], kv.Key[(colon + 1)..], kv.Value);
        }
        builder.AddData(overrides);

        return builder.Build();
    }
}
