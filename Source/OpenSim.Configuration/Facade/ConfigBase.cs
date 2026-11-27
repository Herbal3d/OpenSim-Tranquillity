/*
 * Copyright (c) 2025, Tranquillity - OpenSimulator NGC
 * Utopia Skye LLC
 *
 * This Source Code Form is subject to the terms of the
 * Mozilla Public License, v. 2.0. If a copy of the MPL was not distributed
 * with this file, You can obtain one at http://mozilla.org/MPL/2.0/.
 */

using System.Collections;
using System.Globalization;

namespace Nini.Config;

/// <summary>Ordered key/value section. Getter semantics replicate Nini 0.9 (verified by characterization tests).</summary>
public class ConfigBase : IConfig
{
    private readonly OrderedDictionary<string, string> _values;
    private AliasText? _alias;

    public ConfigBase(string name, IConfigSource source)
    {
        Name = name;
        ConfigSource = source;
        _values = new OrderedDictionary<string, string>((source as ConfigSourceBase)?.KeyComparer ?? StringComparer.OrdinalIgnoreCase);
    }

    public string Name { get; set; }

    public IConfigSource ConfigSource { get; }

    public AliasText Alias => _alias ??= new AliasText();

    public event ConfigKeyEventHandler? KeySet;

    public event ConfigKeyEventHandler? KeyRemoved;

    public bool Contains(string key) => _values.ContainsKey(key);

    public virtual string? Get(string key) => _values.TryGetValue(key, out var v) ? v : null;

    public virtual string? Get(string key, string? defaultValue) => Get(key) ?? defaultValue;

    public string? GetExpanded(string key) => ConfigSource.GetExpanded(this, key);

    public string? GetString(string key) => Get(key);

    public string? GetString(string key, string? defaultValue) => Get(key, defaultValue);

    public int GetInt(string key) => GetInt(key, false);

    public int GetInt(string key, bool fromAlias)
    {
        string text = GetRequired(key);
        if (fromAlias)
            return ConfigAliases.GetInt(this, key, text);
        return Convert.ToInt32(text, CultureInfo.InvariantCulture);
    }

    public int GetInt(string key, int defaultValue) => GetInt(key, defaultValue, false);

    public int GetInt(string key, int defaultValue, bool fromAlias)
        => Get(key) is null ? defaultValue : GetInt(key, fromAlias);

    public long GetLong(string key) => Convert.ToInt64(GetRequired(key), CultureInfo.InvariantCulture);

    public long GetLong(string key, long defaultValue) => Get(key) is null ? defaultValue : GetLong(key);

    public bool GetBoolean(string key)
    {
        string text = GetRequired(key);
        return ConfigAliases.GetBoolean(this, text);
    }

    public bool GetBoolean(string key, bool defaultValue) => Get(key) is null ? defaultValue : GetBoolean(key);

    public float GetFloat(string key) => Convert.ToSingle(GetRequired(key), NumberFormatInfo.InvariantInfo);

    public float GetFloat(string key, float defaultValue) => Get(key) is null ? defaultValue : GetFloat(key);

    public double GetDouble(string key) => Convert.ToDouble(GetRequired(key), NumberFormatInfo.InvariantInfo);

    public double GetDouble(string key, double defaultValue) => Get(key) is null ? defaultValue : GetDouble(key);

    public string[] GetKeys() => _values.Keys.ToArray();

    public string[] GetValues() => _values.Values.ToArray();

    public void Set(string key, object value)
    {
        ArgumentNullException.ThrowIfNull(value);
        string text = value.ToString() ?? string.Empty;
        _values[key] = text;

        KeySet?.Invoke(this, new ConfigKeyEventArgs(key, text));
        if (ConfigSource.AutoSave)
            ConfigSource.Save();
    }

    public void Remove(string key)
    {
        if (_values.Remove(key))
        {
            KeyRemoved?.Invoke(this, new ConfigKeyEventArgs(key, null));
            if (ConfigSource.AutoSave)
                ConfigSource.Save();
        }
    }

    internal OrderedDictionary<string, string> RawValues => _values;

    private string GetRequired(string key)
        => Get(key) ?? throw new ArgumentException($"Value not found: {key}");
}

internal static class ConfigAliases
{
    // Nini consults the config's alias table first, then the source's.
    public static bool GetBoolean(IConfig config, string text)
    {
        if (config.Alias.ContainsBoolean(text))
            return config.Alias.GetBoolean(text);
        return config.ConfigSource.Alias.GetBoolean(text);
    }

    public static int GetInt(IConfig config, string key, string text)
    {
        if (config.Alias.ContainsInt(key, text))
            return config.Alias.GetInt(key, text);
        return config.ConfigSource.Alias.GetInt(key, text);
    }
}

/// <summary>The sections of a config source, in file order.</summary>
public class ConfigCollection : ICollection, IEnumerable
{
    private readonly List<IConfig> _configs = new();
    private readonly ConfigSourceBase _owner;

    public ConfigCollection(ConfigSourceBase owner) => _owner = owner;

    public event ConfigEventHandler? ConfigAdded;

    public event ConfigEventHandler? ConfigRemoved;

    public int Count => _configs.Count;

    public bool IsSynchronized => false;

    public object SyncRoot => this;

    public IConfig this[int index] => _configs[index];

    public IConfig? this[string configName] => _configs.FirstOrDefault(c => _owner.SectionComparer.Equals(c.Name, configName));

    public IConfig Add(string name)
    {
        if (this[name] is not null)
            throw new ArgumentException("An IConfig of that name already exists");

        IConfig config = new ConfigBase(name, _owner);
        Add(config);
        return config;
    }

    public void Add(IConfig config)
    {
        if (_configs.Contains(config))
            throw new ArgumentException("IConfig already exists");
        if (this[config.Name] is not null)
            throw new ArgumentException("An IConfig of that name already exists");

        _configs.Add(config);
        ConfigAdded?.Invoke(this, new ConfigEventArgs(config));
    }

    public void Remove(IConfig config)
    {
        if (_configs.Remove(config))
            ConfigRemoved?.Invoke(this, new ConfigEventArgs(config));
    }

    public void Remove(string name)
    {
        IConfig? config = this[name];
        if (config is not null)
            Remove(config);
    }

    public void RemoveAt(int index)
    {
        IConfig config = _configs[index];
        _configs.RemoveAt(index);
        ConfigRemoved?.Invoke(this, new ConfigEventArgs(config));
    }

    public void Clear() => _configs.Clear();

    public bool Contains(IConfig config) => _configs.Contains(config);

    public void CopyTo(Array array, int index) => ((ICollection)_configs).CopyTo(array, index);

    public void CopyTo(IConfig[] array, int index) => _configs.CopyTo(array, index);

    public IEnumerator GetEnumerator() => _configs.GetEnumerator();
}
