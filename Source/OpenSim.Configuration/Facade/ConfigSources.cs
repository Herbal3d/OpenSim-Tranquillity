/*
 * Copyright (c) 2025, Tranquillity - OpenSimulator NGC
 * Utopia Skye LLC
 *
 * This Source Code Form is subject to the terms of the
 * Mozilla Public License, v. 2.0. If a copy of the MPL was not distributed
 * with this file, You can obtain one at http://mozilla.org/MPL/2.0/.
 */

using System.Text;
using OpenSim.Configuration.Legacy;
using OpenSim.Configuration.PostProcessing;

namespace Nini.Config;

public class ConfigSourceBase : IConfigSource
{
    private bool _caseSensitive;

    public ConfigSourceBase() => Configs = new ConfigCollection(this);

    public ConfigCollection Configs { get; }

    public bool AutoSave { get; set; }

    public AliasText Alias { get; } = new();

    public event EventHandler? Reloaded;

    public event EventHandler? Saved;

    /// <summary>Legacy Nini was case-sensitive; the default is now case-insensitive (see docs/Configuration.md).</summary>
    public bool CaseSensitive
    {
        get => _caseSensitive;
        set => _caseSensitive = value;
    }

    internal StringComparer KeyComparer => _caseSensitive ? StringComparer.Ordinal : StringComparer.OrdinalIgnoreCase;

    internal StringComparer SectionComparer => KeyComparer;

    public virtual void Merge(IConfigSource source)
    {
        ArgumentNullException.ThrowIfNull(source);
        if (ReferenceEquals(source, this))
            throw new ArgumentException("IConfig already exists");

        foreach (IConfig incoming in source.Configs)
        {
            IConfig target = Configs[incoming.Name] ?? Configs.Add(incoming.Name);
            foreach (string key in incoming.GetKeys())
                target.Set(key, incoming.Get(key) ?? string.Empty);
        }
    }

    public virtual void Save() => throw new ArgumentException("Source cannot be saved in this state");

    public virtual void Reload() => throw new ArgumentException("Source cannot be reloaded in this state");

    public IConfig AddConfig(string name) => Configs.Add(name);

    public string? GetExpanded(IConfig config, string key)
    {
        string? value = config.Get(key);
        if (value is null)
            return null;
        return new ReferenceResolver(UnresolvedReferencePolicy.Throw).ResolveValue(ToIniData(), config.Name, key);
    }

    public void ExpandKeyValues()
    {
        IniData data = ToIniData();
        new ReferenceResolver(UnresolvedReferencePolicy.Throw).Resolve(data);
        foreach (IConfig config in Configs)
        {
            IniSectionData? section = data.GetSection(config.Name);
            if (section is null)
                continue;
            foreach (string key in config.GetKeys())
            {
                string expanded = section.Values[key];
                if (!string.Equals(config.Get(key), expanded, StringComparison.Ordinal))
                    ((ConfigBase)config).RawValues[key] = expanded;
            }
        }
    }

    public void ReplaceKeyValues() => ExpandKeyValues();

    protected void OnSaved() => Saved?.Invoke(this, EventArgs.Empty);

    protected void OnReloaded() => Reloaded?.Invoke(this, EventArgs.Empty);

    internal IniData ToIniData()
    {
        var data = new IniData(SectionComparer, KeyComparer);
        foreach (IConfig config in Configs)
        {
            IniSectionData section = data.GetOrAddSection(config.Name);
            foreach (string key in config.GetKeys())
                section.Values[key] = config.Get(key) ?? string.Empty;
        }
        return data;
    }

    internal void LoadFrom(IniData data)
    {
        foreach (IniSectionData section in data.Sections)
        {
            ConfigBase config = (ConfigBase)(Configs[section.Name] ?? Configs.Add(section.Name));
            foreach (var kv in section.Values)
                config.RawValues[kv.Key] = kv.Value;
        }
    }

    internal static string ToIniText(IniData data)
    {
        var sb = new StringBuilder();
        foreach (IniSectionData section in data.Sections)
        {
            sb.Append('[').Append(section.Name).Append("]\n");
            foreach (var kv in section.Values)
                sb.Append(kv.Key).Append(" = ").Append(kv.Value).Append('\n');
            sb.Append('\n');
        }
        return sb.ToString();
    }
}

/// <summary>Section type for INI-backed sources (kept for source compatibility).</summary>
public class IniConfig : ConfigBase
{
    public IniConfig(string name, IConfigSource source) : base(name, source)
    {
    }
}

/// <summary>Source backed by legacy INI text. Comments are not preserved on <see cref="Save()"/>.</summary>
public class IniConfigSource : ConfigSourceBase
{
    public IniConfigSource()
    {
    }

    public IniConfigSource(string filePath) => Load(filePath);

    public IniConfigSource(TextReader reader) => Load(reader);

    public IniConfigSource(Stream stream) => Load(stream);

    /// <summary>Creates an independent copy of another source.</summary>
    public IniConfigSource(IConfigSource source)
    {
        if (source is ConfigSourceBase b)
            CaseSensitive = b.CaseSensitive;
        Merge(source);
    }

    public string? SavePath { get; private set; }

    public void Load(string filePath)
    {
        using var reader = new StreamReader(filePath, Encoding.UTF8, true);
        Load(reader);
        SavePath = filePath;
    }

    public void Load(TextReader reader)
    {
        LoadFrom(LegacyIniParser.Parse(reader, null, SectionComparer, KeyComparer));
        SavePath = null;
    }

    public void Load(Stream stream) => Load(new StreamReader(stream));

    public override void Save()
    {
        if (SavePath is null)
            throw new ArgumentException("Source cannot be saved in this state");
        Save(SavePath);
    }

    public void Save(string path)
    {
        using var writer = new StreamWriter(path, false, new UTF8Encoding(false));
        Save(writer);
        SavePath = path;
    }

    public void Save(TextWriter writer)
    {
        writer.Write(ToIniText(ToIniData()));
        writer.Flush();
        OnSaved();
    }

    public void Save(Stream stream)
    {
        var writer = new StreamWriter(stream, new UTF8Encoding(false), 1024, true);
        Save(writer);
    }

    public override void Reload()
    {
        if (SavePath is null)
            throw new ArgumentException("Source cannot be reloaded in this state");
        Configs.Clear();
        Load(SavePath);
        OnReloaded();
    }
}

/// <summary>Source backed by the Nini XML format.</summary>
public class XmlConfigSource : ConfigSourceBase
{
    public XmlConfigSource()
    {
    }

    public XmlConfigSource(string filePath) => Load(filePath);

    public XmlConfigSource(System.Xml.XmlReader reader) => Load(reader);

    public string? SavePath { get; private set; }

    public void Load(string filePath)
    {
        LoadFrom(NiniXmlFormat.ParseFile(filePath, SectionComparer, KeyComparer));
        SavePath = filePath;
    }

    public void Load(System.Xml.XmlReader reader)
    {
        LoadFrom(NiniXmlFormat.Parse(reader, SectionComparer, KeyComparer));
        SavePath = null;
    }

    public override void Save()
    {
        if (SavePath is null)
            throw new ArgumentException("Source cannot be saved in this state");
        Save(SavePath);
    }

    public void Save(string path)
    {
        using var writer = new StreamWriter(path, false, new UTF8Encoding(false));
        Save(writer);
        SavePath = path;
    }

    public void Save(TextWriter writer)
    {
        NiniXmlFormat.Write(ToIniData(), writer);
        writer.Flush();
        OnSaved();
    }

    public override void Reload()
    {
        if (SavePath is null)
            throw new ArgumentException("Source cannot be reloaded in this state");
        Configs.Clear();
        Load(SavePath);
        OnReloaded();
    }

    public override string ToString()
    {
        using var writer = new StringWriter();
        NiniXmlFormat.Write(ToIniData(), writer);
        return writer.ToString();
    }
}

/// <summary>Minimal command-line source: <c>--key=value</c> / <c>-k value</c> go into one section.</summary>
public class ArgvConfigSource : ConfigSourceBase
{
    private readonly string[] _args;

    public ArgvConfigSource(string[] arguments) => _args = arguments;

    public void AddSwitch(string configName, string longName) => Parse(configName, longName);

    public void AddSwitch(string configName, string longName, string shortName) => Parse(configName, longName, shortName);

    public string[] GetArguments() => _args;

    private void Parse(string configName, string longName, string? shortName = null)
    {
        IConfig config = Configs[configName] ?? Configs.Add(configName);
        for (int i = 0; i < _args.Length; i++)
        {
            string a = _args[i];
            string? value = null;
            bool match = false;
            foreach (string prefix in new[] { "--" + longName, "-" + longName, "/" + longName }.Concat(
                         shortName is null ? Array.Empty<string>() : new[] { "-" + shortName, "/" + shortName }))
            {
                if (a == prefix)
                {
                    match = true;
                    value = i + 1 < _args.Length && !_args[i + 1].StartsWith('-') ? _args[++i] : "true";
                    break;
                }
                if (a.StartsWith(prefix + "=") || a.StartsWith(prefix + ":"))
                {
                    match = true;
                    value = a.Substring(prefix.Length + 1);
                    break;
                }
            }
            if (match)
                config.Set(longName, value!);
        }
    }
}

internal static class ConfigSourceFactory
{
    public static IConfigSource FromData(IniData data)
    {
        var source = new IniConfigSource { CaseSensitive = ReferenceEquals(data.KeyComparer, StringComparer.Ordinal) };
        source.LoadFrom(data);
        return source;
    }
}
