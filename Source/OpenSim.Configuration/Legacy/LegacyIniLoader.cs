/*
 * Copyright (c) 2025, Tranquillity - OpenSimulator NGC
 * Utopia Skye LLC
 *
 * This Source Code Form is subject to the terms of the
 * Mozilla Public License, v. 2.0. If a copy of the MPL was not distributed
 * with this file, You can obtain one at http://mozilla.org/MPL/2.0/.
 */

using OpenSim.Configuration.Providers;

namespace OpenSim.Configuration.Legacy;

public enum IncludeBase
{
    /// <summary>Relative <c>Include-*</c> paths are resolved against <see cref="LegacyIniLoadOptions.BaseDirectory"/> (legacy behaviour).</summary>
    ConfigDirectory,

    /// <summary>Relative <c>Include-*</c> paths are resolved against the directory of the including file.</summary>
    IncludingFile
}

public sealed class LegacyIniLoadOptions
{
    /// <summary>Directory that relative file names (master, ini files, includes) are resolved against.</summary>
    public string BaseDirectory { get; set; } = Directory.GetCurrentDirectory();

    /// <summary>Lowest-precedence "master" file; must exist if set. Files or URLs.</summary>
    public string? Master { get; set; }

    /// <summary>Additional files or URLs in increasing precedence. Missing local files are skipped.</summary>
    public IList<string> IniFiles { get; } = new List<string>();

    /// <summary>Optional directory whose <c>*.ini</c> files override everything loaded so far.</summary>
    public string? IniDirectory { get; set; }

    /// <summary>When true a missing master file is skipped instead of failing (the Grid and Money servers always behaved this way).</summary>
    public bool MasterOptional { get; set; }

    /// <summary>When true, finding no file at all yields empty data instead of an error.</summary>
    public bool AllowNoSources { get; set; }

    public IncludeBase IncludeBase { get; set; } = IncludeBase.ConfigDirectory;

    public UrlConfigLoaderOptions Url { get; } = new();

    public StringComparer SectionComparer { get; set; } = StringComparer.OrdinalIgnoreCase;

    public StringComparer KeyComparer { get; set; } = StringComparer.OrdinalIgnoreCase;

    /// <summary>Receives informational and warning messages (for example a missing include file).</summary>
    public Action<string>? Log { get; set; }
}

/// <summary>
/// Loads a legacy OpenSimulator INI configuration set into one <see cref="IniData"/>, reproducing
/// the algorithm of the original <c>RegionServer/ConfigurationLoader</c>:
/// <list type="number">
///   <item>The master file, then each INI file, are merged in order (later wins).</item>
///   <item>After each file, every <c>Include-*</c> key in the merged configuration names more files
///   (relative to <see cref="LegacyIniLoadOptions.BaseDirectory"/>; wildcards allowed; URLs allowed)
///   that are appended to the end of the source list, so included files override the files that
///   included them. Each file is loaded once, which also terminates include cycles.</item>
///   <item>Files in <see cref="LegacyIniLoadOptions.IniDirectory"/> are loaded the same way into a
///   separate document that is merged on top.</item>
/// </list>
/// Deliberate differences from the old loader: failures throw instead of exiting the process,
/// wildcard matches are sorted for deterministic order, and remote sources go through
/// <see cref="UrlConfigLoader"/> (HTTPS only by default).
/// </summary>
public sealed class LegacyIniLoader
{
    private readonly LegacyIniLoadOptions _options;
    private readonly UrlConfigLoader _url;

    public LegacyIniLoader(LegacyIniLoadOptions options, HttpClient? httpClient = null)
    {
        _options = options ?? throw new ArgumentNullException(nameof(options));
        _url = new UrlConfigLoader(options.Url, httpClient);
    }

    /// <summary>The files and URLs that were loaded, in load order (populated by <see cref="Load"/>).</summary>
    public IReadOnlyList<string> LoadedSources => _loaded;

    private readonly List<string> _loaded = new();

    public IniData Load()
    {
        _loaded.Clear();
        var sources = new List<string>();

        if (!string.IsNullOrWhiteSpace(_options.Master))
        {
            string master = Resolve(_options.Master);
            bool missing = !UrlConfigLoader.IsHttpUri(master) && !File.Exists(master);
            if (missing && !_options.MasterOptional)
                throw new FileNotFoundException($"Master ini file not found: {master}", master);
            if (!missing)
                sources.Add(master);
        }

        foreach (string file in _options.IniFiles)
        {
            if (string.IsNullOrWhiteSpace(file))
                continue;
            string path = Resolve(file);
            if ((UrlConfigLoader.IsHttpUri(path) || File.Exists(path)) && !sources.Contains(path))
                sources.Add(path);
        }

        IniData result = NewData();
        bool loadedAny = ReadAll(result, sources);

        if (!string.IsNullOrWhiteSpace(_options.IniDirectory))
        {
            string dir = Resolve(_options.IniDirectory);
            if (Directory.Exists(dir))
            {
                _options.Log?.Invoke($"Searching folder {dir} for config ini files");
                var overrides = new List<string>();
                foreach (string file in Directory.GetFiles(dir, "*.ini").OrderBy(f => f, StringComparer.OrdinalIgnoreCase))
                {
                    string full = Path.GetFullPath(file);
                    if (!sources.Contains(full))
                    {
                        overrides.Add(full);
                        sources.Add(full);
                    }
                }

                if (overrides.Count > 0)
                {
                    IniData overrideData = NewData();
                    loadedAny |= ReadAll(overrideData, overrides, sources);
                    result.Merge(overrideData);
                }
            }
        }

        if (!loadedAny && !_options.AllowNoSources)
            throw new InvalidOperationException("Could not load any configuration");

        return result;
    }

    private IniData NewData() => new(_options.SectionComparer, _options.KeyComparer);

    private bool ReadAll(IniData target, List<string> queue, List<string>? allSources = null)
    {
        allSources ??= queue;
        bool any = false;
        for (int i = 0; i < queue.Count; i++)
        {
            string source = queue[i];
            IniData file = ReadSource(source);
            _loaded.Add(source);
            target.Merge(file);
            any = true;

            IniData scan = _options.IncludeBase == IncludeBase.ConfigDirectory ? target : file;
            string baseDir = _options.IncludeBase == IncludeBase.ConfigDirectory || UrlConfigLoader.IsHttpUri(source)
                ? Path.GetFullPath(_options.BaseDirectory)
                : Path.GetDirectoryName(Path.GetFullPath(source))!;
            AddIncludes(scan, baseDir, queue, allSources);
        }
        return any;
    }

    private IniData ReadSource(string source)
    {
        if (UrlConfigLoader.IsHttpUri(source))
        {
            _options.Log?.Invoke($"{source} is an http(s) URI, fetching ...");
            return _url.Load(source, _options.SectionComparer, _options.KeyComparer);
        }

        _options.Log?.Invoke($"Reading configuration file {source}");
        return LegacyIniParser.ParseFile(source, _options.SectionComparer, _options.KeyComparer);
    }

    private void AddIncludes(IniData scan, string baseDir, List<string> queue, List<string> allSources)
    {
        foreach (IniSectionData section in scan.Sections.ToList())
        {
            foreach (var kv in section.Values.ToList())
            {
                if (!kv.Key.StartsWith("Include-", StringComparison.Ordinal))
                    continue;

                string file = kv.Value;
                if (UrlConfigLoader.IsHttpUri(file))
                {
                    Enqueue(file, queue, allSources);
                    continue;
                }

                foreach (string path in ExpandInclude(file, baseDir))
                    Enqueue(path, queue, allSources);
            }
        }
    }

    private static void Enqueue(string path, List<string> queue, List<string> allSources)
    {
        if (!allSources.Contains(path))
        {
            allSources.Add(path);
            if (!ReferenceEquals(queue, allSources))
                queue.Add(path);
        }
    }

    private IEnumerable<string> ExpandInclude(string file, string baseDir)
    {
        int wildcard = file.IndexOfAny(new[] { '*', '?' });
        string without = wildcard == -1 ? file : file.Substring(0, wildcard);
        string with = wildcard == -1 ? string.Empty : file.Substring(wildcard);
        string path = Path.GetFullPath(Path.Combine(baseDir, without)) + with;

        if (wildcard == -1)
        {
            if (File.Exists(path))
                return new[] { path };
            _options.Log?.Invoke($"Could not find include file {path}");
            return Array.Empty<string>();
        }

        string? dir = Path.GetDirectoryName(path);
        if (dir is null || !Directory.Exists(dir))
            return Array.Empty<string>();
        return Directory.GetFiles(dir, Path.GetFileName(path)).OrderBy(p => p, StringComparer.Ordinal).ToArray();
    }

    private string Resolve(string file)
        => UrlConfigLoader.IsHttpUri(file) ? file : Path.GetFullPath(Path.Combine(_options.BaseDirectory, file));
}
