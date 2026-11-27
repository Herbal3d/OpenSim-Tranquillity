/*
 * Copyright (c) 2025, Tranquillity - OpenSimulator NGC
 * Utopia Skye LLC
 *
 * This Source Code Form is subject to the terms of the
 * Mozilla Public License, v. 2.0. If a copy of the MPL was not distributed
 * with this file, You can obtain one at http://mozilla.org/MPL/2.0/.
 */

namespace OpenSim.Configuration.Legacy;

/// <summary>
/// One <c>[Section]</c> of an <see cref="IniData"/> document: an insertion-ordered key/value map.
/// </summary>
public sealed class IniSectionData
{
    public IniSectionData(string name, StringComparer keyComparer)
    {
        Name = name;
        Values = new OrderedDictionary<string, string>(keyComparer);
    }

    public string Name { get; }

    public OrderedDictionary<string, string> Values { get; }
}

/// <summary>
/// Neutral, insertion-ordered two-level (section/key) configuration model.
/// All sources (legacy INI, XML, JSON, URL, environment, command line) are converted to this
/// model, merged in precedence order, and then exposed both as
/// <see cref="Microsoft.Extensions.Configuration.IConfiguration"/> and as the Nini facade.
/// </summary>
/// <remarks>
/// Nini compatibility: legacy INI keys and section names are case-sensitive and ordered, so the
/// default comparers are ordinal. Pass <see cref="StringComparer.OrdinalIgnoreCase"/> for the
/// case-insensitive behaviour of Microsoft.Extensions.Configuration.
/// </remarks>
public sealed class IniData
{
    private readonly OrderedDictionary<string, IniSectionData> _sections;

    public IniData(StringComparer? sectionComparer = null, StringComparer? keyComparer = null)
    {
        SectionComparer = sectionComparer ?? StringComparer.OrdinalIgnoreCase;
        KeyComparer = keyComparer ?? StringComparer.OrdinalIgnoreCase;
        _sections = new OrderedDictionary<string, IniSectionData>(SectionComparer);
    }

    public StringComparer SectionComparer { get; }

    public StringComparer KeyComparer { get; }

    public IEnumerable<IniSectionData> Sections => _sections.Values;

    public int Count => _sections.Count;

    public IniSectionData? GetSection(string name) => _sections.TryGetValue(name, out var s) ? s : null;

    public IniSectionData GetOrAddSection(string name)
    {
        if (!_sections.TryGetValue(name, out var section))
        {
            section = new IniSectionData(name, KeyComparer);
            _sections.Add(name, section);
        }
        return section;
    }

    /// <summary>Adds a section; an existing section of the same name is discarded (Nini parser behaviour).</summary>
    public IniSectionData ReplaceSection(string name)
    {
        _sections.Remove(name);
        var section = new IniSectionData(name, KeyComparer);
        _sections.Add(name, section);
        return section;
    }

    public bool RemoveSection(string name) => _sections.Remove(name);

    public string? Get(string section, string key)
        => GetSection(section)?.Values.TryGetValue(key, out var v) == true ? v : null;

    public void Set(string section, string key, string value) => GetOrAddSection(section).Values[key] = value;

    /// <summary>
    /// Merges <paramref name="other"/> on top of this document: new sections are appended, existing
    /// sections are merged key by key and values from <paramref name="other"/> win (Nini <c>Merge</c>).
    /// </summary>
    public void Merge(IniData other)
    {
        ArgumentNullException.ThrowIfNull(other);
        if (ReferenceEquals(other, this))
            return;
        foreach (IniSectionData section in other.Sections)
        {
            IniSectionData target = GetOrAddSection(section.Name);
            foreach (var kv in section.Values)
                target.Values[kv.Key] = kv.Value;
        }
    }

    public IniData Clone(StringComparer? sectionComparer = null, StringComparer? keyComparer = null)
    {
        var copy = new IniData(sectionComparer ?? SectionComparer, keyComparer ?? KeyComparer);
        copy.Merge(this);
        return copy;
    }

    /// <summary>Flattens to Microsoft.Extensions.Configuration keys (<c>Section:Key</c>).</summary>
    public Dictionary<string, string?> ToFlatDictionary(StringComparer? comparer = null)
    {
        var result = new Dictionary<string, string?>(comparer ?? StringComparer.OrdinalIgnoreCase);
        foreach (IniSectionData section in Sections)
            foreach (var kv in section.Values)
                result[section.Name + ":" + kv.Key] = kv.Value;
        return result;
    }
}
