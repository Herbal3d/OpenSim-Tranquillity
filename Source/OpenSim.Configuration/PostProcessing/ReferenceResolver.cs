/*
 * Copyright (c) 2025, Tranquillity - OpenSimulator NGC
 * Utopia Skye LLC
 *
 * This Source Code Form is subject to the terms of the
 * Mozilla Public License, v. 2.0. If a copy of the MPL was not distributed
 * with this file, You can obtain one at http://mozilla.org/MPL/2.0/.
 */

using OpenSim.Configuration.Legacy;

namespace OpenSim.Configuration.PostProcessing;

public enum UnresolvedReferencePolicy
{
    /// <summary>Leave the <c>${...}</c> text in place and report it through the warning callback (default).</summary>
    Warn,

    /// <summary>Throw <see cref="ConfigurationReferenceException"/>. This is what Nini did.</summary>
    Throw
}

public sealed class ConfigurationReferenceException : InvalidOperationException
{
    public ConfigurationReferenceException(string message) : base(message) { }
}

/// <summary>
/// Replaces <c>${Section|key}</c> (and <c>${key}</c>, meaning the same section) in every value with
/// the referenced value, recursively. Equivalent to Nini's <c>ExpandKeyValues</c>/<c>ReplaceKeyValues</c>
/// except that unresolved references are reported according to <see cref="UnresolvedReferencePolicy"/>
/// and reference cycles are detected instead of recursing forever.
/// </summary>
public sealed class ReferenceResolver
{
    private readonly UnresolvedReferencePolicy _policy;
    private readonly Action<string>? _warn;

    public ReferenceResolver(UnresolvedReferencePolicy policy = UnresolvedReferencePolicy.Warn, Action<string>? warn = null)
    {
        _policy = policy;
        _warn = warn;
    }

    /// <summary>Expands all references in <paramref name="data"/> in place.</summary>
    public void Resolve(IniData data)
    {
        ArgumentNullException.ThrowIfNull(data);

        var resolved = new Dictionary<(string, string), string>();
        var stack = new HashSet<(string, string)>();

        foreach (IniSectionData section in data.Sections.ToList())
        {
            foreach (string key in section.Values.Keys.ToList())
            {
                string value = section.Values[key];
                if (value.Contains("${", StringComparison.Ordinal))
                    section.Values[key] = ExpandEntry(data, section.Name, key, resolved, stack);
            }
        }
    }

    /// <summary>Returns the value of <paramref name="section"/>/<paramref name="key"/> with references expanded, without modifying <paramref name="data"/>.</summary>
    public string ResolveValue(IniData data, string section, string key)
    {
        string? raw = data.Get(section, key);
        if (raw is null)
            throw new KeyNotFoundException($"Key not found: {section}|{key}");
        return ExpandEntry(data, section, key, new Dictionary<(string, string), string>(), new HashSet<(string, string)>());
    }

    private string ExpandEntry(IniData data, string section, string key,
        Dictionary<(string, string), string> resolved, HashSet<(string, string)> stack)
    {
        var id = (section, key);
        if (resolved.TryGetValue(id, out string? done))
            return done;

        if (!stack.Add(id))
            throw new ConfigurationReferenceException($"Circular reference detected at ${{{section}|{key}}}");

        try
        {
            string value = data.Get(section, key) ?? string.Empty;
            string result = ExpandText(data, section, value, resolved, stack);
            resolved[id] = result;
            return result;
        }
        finally
        {
            stack.Remove(id);
        }
    }

    private string ExpandText(IniData data, string section, string text,
        Dictionary<(string, string), string> resolved, HashSet<(string, string)> stack)
    {
        int start = text.IndexOf("${", StringComparison.Ordinal);
        if (start < 0)
            return text;

        var sb = new System.Text.StringBuilder();
        int pos = 0;
        while (start >= 0)
        {
            int end = text.IndexOf('}', start + 2);
            if (end < 0)
                break;

            sb.Append(text, pos, start - pos);
            string token = text.Substring(start + 2, end - start - 2);
            sb.Append(Lookup(data, section, token, text.Substring(start, end - start + 1), resolved, stack));
            pos = end + 1;
            start = text.IndexOf("${", pos, StringComparison.Ordinal);
        }
        sb.Append(text, pos, text.Length - pos);
        return sb.ToString();
    }

    private string Lookup(IniData data, string currentSection, string token, string original,
        Dictionary<(string, string), string> resolved, HashSet<(string, string)> stack)
    {
        string section = currentSection;
        string key = token;
        int bar = token.IndexOf('|');
        if (bar >= 0)
        {
            section = token.Substring(0, bar);
            key = token.Substring(bar + 1);
        }

        IniSectionData? target = data.GetSection(section);
        if (target is null || !target.Values.ContainsKey(key))
        {
            string message = target is null
                ? $"Expand config not found: {section} (in {original})"
                : $"Key not found: {key} (in {original})";
            if (_policy == UnresolvedReferencePolicy.Throw)
                throw new ConfigurationReferenceException(message);
            _warn?.Invoke(message);
            return original;
        }

        return ExpandEntry(data, section, key, resolved, stack);
    }
}
