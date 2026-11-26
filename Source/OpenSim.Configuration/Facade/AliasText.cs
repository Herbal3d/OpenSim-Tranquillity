/*
 * Copyright (c) 2025, Tranquillity - OpenSimulator NGC
 * Utopia Skye LLC
 *
 * This Source Code Form is subject to the terms of the
 * Mozilla Public License, v. 2.0. If a copy of the MPL was not distributed
 * with this file, You can obtain one at http://mozilla.org/MPL/2.0/.
 */

namespace Nini.Config;

/// <summary>Maps text such as "on"/"yes" to booleans, and text to integers, for <see cref="IConfig.GetBoolean(string)"/> and friends.</summary>
public class AliasText
{
    private readonly Dictionary<string, bool> _booleans = new(StringComparer.Ordinal);
    private readonly Dictionary<string, Dictionary<string, int>> _ints = new(StringComparer.Ordinal);

    public AliasText()
    {
        AddAlias("true", true);
        AddAlias("false", false);
    }

    public void AddAlias(string key, string alias, int value)
    {
        if (!_ints.TryGetValue(key, out var aliases))
            _ints[key] = aliases = new Dictionary<string, int>(StringComparer.Ordinal);
        aliases[alias.ToLowerInvariant()] = value;
    }

    public void AddAlias(string alias, bool value) => _booleans[alias.ToLowerInvariant()] = value;

    public void AddAlias(string key, Enum enumAlias)
    {
        int value = Convert.ToInt32(enumAlias);
        AddAlias(key, enumAlias.ToString(), value);
    }

    public bool ContainsBoolean(string key) => _booleans.ContainsKey(key.ToLowerInvariant());

    public bool ContainsInt(string key, string alias)
        => _ints.TryGetValue(key, out var aliases) && aliases.ContainsKey(alias.ToLowerInvariant());

    public bool GetBoolean(string key)
    {
        if (!_booleans.TryGetValue(key.ToLowerInvariant(), out bool value))
            throw new ArgumentException($"Alias value not found: {key.ToLowerInvariant()}. Add it to the Alias property.");
        return value;
    }

    public int GetInt(string key, string alias)
    {
        if (!_ints.TryGetValue(key, out var aliases))
            throw new ArgumentException("Alias does not exist for key");
        if (!aliases.TryGetValue(alias.ToLowerInvariant(), out int value))
            throw new ArgumentException("Alias does not exist for text");
        return value;
    }
}
