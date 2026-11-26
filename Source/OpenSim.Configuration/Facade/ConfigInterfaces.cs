/*
 * Copyright (c) 2025, Tranquillity - OpenSimulator NGC
 * Utopia Skye LLC
 *
 * This Source Code Form is subject to the terms of the
 * Mozilla Public License, v. 2.0. If a copy of the MPL was not distributed
 * with this file, You can obtain one at http://mozilla.org/MPL/2.0/.
 */

// The Nini-compatible facade deliberately lives in the Nini.Config namespace so that the ~750
// existing "using Nini.Config;" files compile unchanged once the Nini package is removed.
namespace Nini.Config;

public class ConfigEventArgs : EventArgs
{
    public ConfigEventArgs(IConfig config) => Config = config;

    public IConfig Config { get; }
}

public class ConfigKeyEventArgs : EventArgs
{
    public ConfigKeyEventArgs(string keyName, string? keyValue)
    {
        KeyName = keyName;
        KeyValue = keyValue;
    }

    public string KeyName { get; }

    public string? KeyValue { get; }
}

public delegate void ConfigEventHandler(object sender, ConfigEventArgs e);

public delegate void ConfigKeyEventHandler(object sender, ConfigKeyEventArgs e);

/// <summary>A named group of key/value settings (an INI <c>[Section]</c>).</summary>
public interface IConfig
{
    string Name { get; set; }

    IConfigSource ConfigSource { get; }

    AliasText Alias { get; }

    event ConfigKeyEventHandler KeySet;

    event ConfigKeyEventHandler KeyRemoved;

    bool Contains(string key);

    string? Get(string key);

    string? Get(string key, string? defaultValue);

    string? GetExpanded(string key);

    string? GetString(string key);

    string? GetString(string key, string? defaultValue);

    int GetInt(string key);

    int GetInt(string key, bool fromAlias);

    int GetInt(string key, int defaultValue);

    int GetInt(string key, int defaultValue, bool fromAlias);

    long GetLong(string key);

    long GetLong(string key, long defaultValue);

    bool GetBoolean(string key);

    bool GetBoolean(string key, bool defaultValue);

    float GetFloat(string key);

    float GetFloat(string key, float defaultValue);

    double GetDouble(string key);

    double GetDouble(string key, double defaultValue);

    string[] GetKeys();

    string[] GetValues();

    void Set(string key, object value);

    void Remove(string key);
}

/// <summary>A collection of <see cref="IConfig"/> sections loaded from one or more files.</summary>
public interface IConfigSource
{
    ConfigCollection Configs { get; }

    bool AutoSave { get; set; }

    AliasText Alias { get; }

    event EventHandler Reloaded;

    event EventHandler Saved;

    void Merge(IConfigSource source);

    void Save();

    void Reload();

    IConfig AddConfig(string name);

    string? GetExpanded(IConfig config, string key);

    void ExpandKeyValues();

    void ReplaceKeyValues();
}
