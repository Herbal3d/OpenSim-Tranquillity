/*
 * Copyright (c) 2025, Tranquillity - OpenSimulator NGC
 * Utopia Skye LLC
 *
 * This Source Code Form is subject to the terms of the
 * Mozilla Public License, v. 2.0. If a copy of the MPL was not distributed
 * with this file, You can obtain one at http://mozilla.org/MPL/2.0/.
 */

namespace OpenSim.Configuration.Legacy;

public sealed class IniParseException : FormatException
{
    public IniParseException(string message, int line, string? source = null)
        : base($"{message} - Line: {line}" + (source is null ? string.Empty : $" ({source})"))
    {
        Line = line;
    }

    public int Line { get; }
}

/// <summary>
/// Parser for the legacy OpenSimulator INI dialect, reproducing the behaviour of the Nini
/// <c>IniReader</c> that the existing configuration files were written against. This is a custom
/// parser (rather than <c>Microsoft.Extensions.Configuration.Ini</c>) because the stock MEC
/// parser rejects duplicate keys, treats <c>#</c> and <c>/</c> differently, and cannot preserve
/// ordering. Behaviours pinned by golden tests (see <c>Golden/parser-cases.golden.json</c>):
/// <list type="bullet">
///   <item>Only <c>;</c> starts a comment (a whole line, or after a value / section header).</item>
///   <item>A value is either <c>"quoted"</c> (anything after the closing quote is ignored) or
///   unquoted, ending at <c>;</c> or <c>"</c>; surrounding whitespace is trimmed. Single quotes
///   and backslashes are literal.</item>
///   <item>The first occurrence of a duplicate key wins; a repeated <c>[Section]</c> discards the
///   earlier section of that name entirely and is re-added at the end.</item>
///   <item>Keys before the first section header are ignored; a line without <c>=</c> is an error.</item>
///   <item>Section names and keys are case-sensitive; trailing whitespace of a section name is trimmed.</item>
/// </list>
/// </summary>
public static class LegacyIniParser
{
    public static IniData ParseFile(string path, StringComparer? sectionComparer = null, StringComparer? keyComparer = null)
    {
        using StreamReader reader = File.OpenText(path);
        return Parse(reader, path, sectionComparer, keyComparer);
    }

    public static IniData Parse(string text, string? sourceName = null, StringComparer? sectionComparer = null, StringComparer? keyComparer = null)
    {
        using var reader = new StringReader(text);
        return Parse(reader, sourceName, sectionComparer, keyComparer);
    }

    public static IniData Parse(TextReader reader, string? sourceName = null, StringComparer? sectionComparer = null, StringComparer? keyComparer = null)
    {
        var data = new IniData(sectionComparer, keyComparer);
        IniSectionData? current = null;
        int lineNumber = 0;

        string? raw;
        while ((raw = reader.ReadLine()) is not null)
        {
            lineNumber++;
            string line = raw.Trim();
            if (line.Length == 0 || line[0] == ';')
                continue;

            if (line[0] == '[')
            {
                int close = line.IndexOf(']');
                if (close < 0)
                    throw new IniParseException("Expected section end (])", lineNumber, sourceName);
                string name = line.Substring(1, close - 1).TrimEnd();
                current = data.GetOrAddSection(name);
                continue;
            }

            int eq = line.IndexOf('=');
            if (eq < 0)
                throw new IniParseException("Expected assignment operator (=)", lineNumber, sourceName);

            string key = line.Substring(0, eq).TrimEnd();
            string value = ReadValue(line.AsSpan(eq + 1), lineNumber, sourceName);

            if (current is not null && !current.Values.ContainsKey(key))
                current.Values.Add(key, value);
        }
        return data;
    }

    private static string ReadValue(ReadOnlySpan<char> text, int lineNumber, string? sourceName)
    {
        text = text.TrimStart();
        if (text.Length > 0 && text[0] == '"')
        {
            int end = text.Slice(1).IndexOf('"');
            if (end < 0)
                throw new IniParseException("Expected closing quote (\")", lineNumber, sourceName);
            return text.Slice(1, end).ToString();
        }

        int stop = text.IndexOfAny(';', '"');
        if (stop >= 0)
            text = text.Slice(0, stop);
        return text.TrimEnd().ToString();
    }
}
