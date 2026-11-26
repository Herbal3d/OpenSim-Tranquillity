/*
 * Copyright (c) 2025, Tranquillity - OpenSimulator NGC
 * Utopia Skye LLC
 *
 * This Source Code Form is subject to the terms of the
 * Mozilla Public License, v. 2.0. If a copy of the MPL was not distributed
 * with this file, You can obtain one at http://mozilla.org/MPL/2.0/.
 */

using System.Text.Json;
using OpenSim.Configuration.Legacy;

namespace OpenSim.Configuration.Providers;

/// <summary>
/// Converts a JSON document to the two-level section/key model. Each top-level property is a
/// section; nested objects and arrays below it are flattened into keys joined with <c>:</c>
/// (the same flattening Microsoft.Extensions.Configuration.Json uses).
/// </summary>
public static class JsonConfigFormat
{
    public static IniData Parse(string json, StringComparer? sectionComparer = null, StringComparer? keyComparer = null)
    {
        using JsonDocument doc = JsonDocument.Parse(json, new JsonDocumentOptions
        {
            CommentHandling = JsonCommentHandling.Skip,
            AllowTrailingCommas = true
        });

        if (doc.RootElement.ValueKind != JsonValueKind.Object)
            throw new FormatException("JSON configuration must have an object at the root");

        var data = new IniData(sectionComparer, keyComparer);
        foreach (JsonProperty top in doc.RootElement.EnumerateObject())
        {
            IniSectionData section = data.GetOrAddSection(top.Name);
            if (top.Value.ValueKind == JsonValueKind.Object)
            {
                foreach (JsonProperty p in top.Value.EnumerateObject())
                    Flatten(section, p.Name, p.Value);
            }
            else
            {
                // A scalar at the top level has no section; keep it in an unnamed-section-free way.
                throw new FormatException($"JSON configuration property '{top.Name}' must be an object (a section)");
            }
        }
        return data;
    }

    private static void Flatten(IniSectionData section, string prefix, JsonElement element)
    {
        switch (element.ValueKind)
        {
            case JsonValueKind.Object:
                foreach (JsonProperty p in element.EnumerateObject())
                    Flatten(section, prefix + ":" + p.Name, p.Value);
                break;
            case JsonValueKind.Array:
                int i = 0;
                foreach (JsonElement item in element.EnumerateArray())
                    Flatten(section, prefix + ":" + i++, item);
                break;
            case JsonValueKind.Null:
            case JsonValueKind.Undefined:
                section.Values[prefix] = string.Empty;
                break;
            default:
                section.Values[prefix] = element.ToString();
                break;
        }
    }
}
