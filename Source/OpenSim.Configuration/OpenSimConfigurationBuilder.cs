/*
 * Copyright (c) 2025, Tranquillity - OpenSimulator NGC
 * Utopia Skye LLC
 *
 * This Source Code Form is subject to the terms of the
 * Mozilla Public License, v. 2.0. If a copy of the MPL was not distributed
 * with this file, You can obtain one at http://mozilla.org/MPL/2.0/.
 */

using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.Configuration.Memory;
using Nini.Config;
using OpenSim.Configuration.Legacy;
using OpenSim.Configuration.Manifest;
using OpenSim.Configuration.PostProcessing;
using OpenSim.Configuration.Providers;

namespace OpenSim.Configuration;

/// <summary>The fully built, immutable-by-convention result of <see cref="OpenSimConfigurationBuilder.Build"/>.</summary>
public sealed class OpenSimConfiguration
{
    internal OpenSimConfiguration(IniData data, IConfigurationRoot root, IReadOnlyList<string> sources, ConfigManifest? manifest)
    {
        Data = data;
        Root = root;
        Sources = sources;
        Manifest = manifest;
    }

    /// <summary>The merged, reference-resolved configuration in file order (Nini-compatible, case-sensitive by default).</summary>
    public IniData Data { get; }

    /// <summary>Microsoft.Extensions.Configuration view of the same data (<c>Section:Key</c>, case-insensitive).</summary>
    public IConfigurationRoot Root { get; }

    /// <summary>Files/URLs that contributed, in load order.</summary>
    public IReadOnlyList<string> Sources { get; }

    /// <summary>The manifest if one was added (the last one wins), else null.</summary>
    public ConfigManifest? Manifest { get; }

    /// <summary>
    /// Creates a new Nini-compatible <see cref="IConfigSource"/> over a copy of the data. Each call
    /// returns an independent instance, so runtime <c>Set</c> calls never leak between consumers.
    /// </summary>
    public IConfigSource ToConfigSource() => ConfigSourceFactory.FromData(Data.Clone());
}

/// <summary>
/// The single entry point that composes configuration sources in increasing precedence and
/// produces the final configuration before any service starts. Layers added later override earlier ones.
/// </summary>
public sealed class OpenSimConfigurationBuilder
{
    private readonly List<Func<IniData>> _layers = new();
    private readonly List<string> _sources = new();
    private ConfigManifest? _manifest;
    private HttpClient? _httpClient;

    public UnresolvedReferencePolicy UnresolvedReferences { get; set; } = UnresolvedReferencePolicy.Warn;

    /// <summary>Receives warnings such as unresolved <c>${}</c> references and missing include files.</summary>
    public Action<string>? Log { get; set; }

    public UrlConfigLoaderOptions Url { get; } = new();

    /// <summary>Keys and sections are case-insensitive by default (a documented change from legacy Nini); set false for legacy case-sensitive matching.</summary>
    public bool CaseInsensitive { get; set; } = true;

    /// <summary>Supplies the HttpClient used for URL sources (primarily for tests).</summary>
    public OpenSimConfigurationBuilder UseHttpClient(HttpClient client)
    {
        _httpClient = client;
        return this;
    }

    private StringComparer Comparer => CaseInsensitive ? StringComparer.OrdinalIgnoreCase : StringComparer.Ordinal;

    /// <summary>Adds a legacy INI set (master + files + include expansion + config directory), see <see cref="LegacyIniLoader"/>.</summary>
    public OpenSimConfigurationBuilder AddLegacyIni(Action<LegacyIniLoadOptions> configure)
    {
        ArgumentNullException.ThrowIfNull(configure);
        _layers.Add(() =>
        {
            var options = new LegacyIniLoadOptions
            {
                SectionComparer = Comparer,
                KeyComparer = Comparer,
                Log = Log
            };
            configure(options);
            options.Url.AllowInsecureHttp |= Url.AllowInsecureHttp;
            var loader = new LegacyIniLoader(options, _httpClient);
            IniData data = loader.Load();
            _sources.AddRange(loader.LoadedSources);
            return data;
        });
        return this;
    }

    /// <summary>Adds a single file; the format comes from the extension (.json, .xml, else legacy INI without includes).</summary>
    public OpenSimConfigurationBuilder AddFile(string path, bool optional = false)
    {
        _layers.Add(() =>
        {
            if (!File.Exists(path))
            {
                if (optional)
                    return new IniData(Comparer, Comparer);
                throw new FileNotFoundException($"Configuration file not found: {path}", path);
            }
            _sources.Add(Path.GetFullPath(path));
            return ReadFile(path, Comparer);
        });
        return this;
    }

    /// <summary>Adds an http(s) document (JSON, Nini XML or INI).</summary>
    public OpenSimConfigurationBuilder AddUrl(string url)
    {
        _layers.Add(() =>
        {
            _sources.Add(url);
            return new UrlConfigLoader(Url, _httpClient).Load(url, Comparer, Comparer);
        });
        return this;
    }

    /// <summary>Adds all sources listed in a top-level manifest (file or URL) in their listed order.</summary>
    public OpenSimConfigurationBuilder AddManifest(string pathOrUrl)
    {
        _layers.Add(() =>
        {
            ConfigManifest manifest = ConfigManifest.Load(pathOrUrl, Url, _httpClient);
            _manifest = manifest;
            _sources.Add(pathOrUrl);

            IniData merged = new(Comparer, Comparer);
            foreach (ManifestSource source in manifest.Sources)
                merged.Merge(LoadManifestSource(source));
            return merged;
        });
        return this;
    }

    /// <summary>Adds an in-memory layer (for example programmatic defaults or test data).</summary>
    public OpenSimConfigurationBuilder AddData(IniData data)
    {
        ArgumentNullException.ThrowIfNull(data);
        _layers.Add(() => data.Clone(Comparer, Comparer));
        return this;
    }

    /// <summary>
    /// Adds environment variables named <c>{prefix}Section__Key</c> (a further <c>__</c> becomes <c>:</c>
    /// inside the key). Default prefix <c>OPENSIM_</c>.
    /// </summary>
    public OpenSimConfigurationBuilder AddEnvironmentVariables(string prefix = "OPENSIM_", IDictionary<string, string?>? environment = null)
    {
        _layers.Add(() =>
        {
            var data = new IniData(Comparer, Comparer);
            IEnumerable<KeyValuePair<string, string?>> vars = environment
                ?? Environment.GetEnvironmentVariables().Cast<System.Collections.DictionaryEntry>()
                    .Select(e => new KeyValuePair<string, string?>((string)e.Key, (string?)e.Value));

            foreach (var kv in vars.OrderBy(v => v.Key, StringComparer.Ordinal))
            {
                if (!kv.Key.StartsWith(prefix, StringComparison.OrdinalIgnoreCase))
                    continue;

                string[] parts = kv.Key.Substring(prefix.Length).Split("__", StringSplitOptions.RemoveEmptyEntries);
                if (parts.Length < 2)
                    continue;
                data.Set(parts[0], string.Join(':', parts.Skip(1)), kv.Value ?? string.Empty);
            }
            return data;
        });
        return this;
    }

    /// <summary>
    /// Adds command-line switches: <c>--Section:Key=value</c>, <c>--Section:Key value</c> or
    /// <c>/Section:Key=value</c>. A switch without a section (<c>--physics=ubode</c>) is placed in
    /// <c>[Startup]</c>, matching the legacy command-line source.
    /// </summary>
    public OpenSimConfigurationBuilder AddCommandLine(IEnumerable<string> args)
    {
        string[] arguments = args.ToArray();
        _layers.Add(() => ParseCommandLine(arguments, Comparer));
        return this;
    }

    /// <summary>
    /// When true (the default) every key in an <c>[Environment]</c> section is replaced by the value of the
    /// environment variable of that name (empty if unset), as the legacy servers did, before <c>${}</c> resolution.
    /// </summary>
    public bool ImportEnvironmentSection { get; set; } = true;

    public OpenSimConfiguration Build()
    {
        _sources.Clear();
        _manifest = null;

        IniData merged = new(Comparer, Comparer);
        foreach (Func<IniData> layer in _layers)
            merged.Merge(layer());

        if (ImportEnvironmentSection && merged.GetSection("Environment") is { } environment)
        {
            foreach (string key in environment.Values.Keys.ToList())
                environment.Values[key] = Environment.GetEnvironmentVariable(key) ?? string.Empty;
        }

        new ReferenceResolver(UnresolvedReferences, Log).Resolve(merged);

        var root = new ConfigurationBuilder()
            .Add(new MemoryConfigurationSource { InitialData = merged.ToFlatDictionary() })
            .Build();

        return new OpenSimConfiguration(merged, root, _sources.ToArray(), _manifest);
    }

    private IniData LoadManifestSource(ManifestSource source)
    {
        try
        {
            switch (source.Kind)
            {
                case ManifestSourceKind.Url:
                    _sources.Add(source.Location);
                    return new UrlConfigLoader(Url, _httpClient).Load(source.Location, Comparer, Comparer);

                case ManifestSourceKind.LegacyIni:
                    if (!File.Exists(source.Location))
                        break;
                    var options = new LegacyIniLoadOptions
                    {
                        SectionComparer = Comparer,
                        KeyComparer = Comparer,
                        BaseDirectory = Path.GetDirectoryName(source.Location)!,
                        IncludeBase = IncludeBase.IncludingFile,
                        Log = Log
                    };
                    options.IniFiles.Add(source.Location);
                    var loader = new LegacyIniLoader(options, _httpClient);
                    IniData loaded = loader.Load();
                    _sources.AddRange(loader.LoadedSources);
                    return loaded;

                default:
                    if (!File.Exists(source.Location))
                        break;
                    _sources.Add(source.Location);
                    return ReadFile(source.Location, Comparer);
            }
        }
        catch (FileNotFoundException) when (source.Optional)
        {
        }

        if (!source.Optional)
            throw new FileNotFoundException($"Configuration file listed in manifest not found: {source.Location}", source.Location);
        return new IniData(Comparer, Comparer);
    }

    private static IniData ReadFile(string path, StringComparer comparer)
        => Path.GetExtension(path).ToLowerInvariant() switch
        {
            ".json" => JsonConfigFormat.Parse(File.ReadAllText(path), comparer, comparer),
            ".xml" => NiniXmlFormat.ParseFile(path, comparer, comparer),
            _ => LegacyIniParser.ParseFile(path, comparer, comparer)
        };

    private static IniData ParseCommandLine(string[] args, StringComparer comparer)
    {
        var data = new IniData(comparer, comparer);
        for (int i = 0; i < args.Length; i++)
        {
            string arg = args[i];
            if (!(arg.StartsWith("--") || arg.StartsWith('/')))
                continue;

            string body = arg.StartsWith("--") ? arg.Substring(2) : arg.Substring(1);
            string name;
            string value;
            int eq = body.IndexOf('=');
            if (eq >= 0)
            {
                name = body.Substring(0, eq);
                value = body.Substring(eq + 1);
            }
            else
            {
                name = body;
                value = i + 1 < args.Length && !args[i + 1].StartsWith("--") && !args[i + 1].StartsWith('/')
                    ? args[++i]
                    : "true";
            }

            int colon = name.IndexOf(':');
            string section = colon > 0 ? name.Substring(0, colon) : "Startup";
            string key = colon > 0 ? name.Substring(colon + 1) : name;
            if (key.Length > 0)
                data.Set(section, key, value);
        }
        return data;
    }
}
