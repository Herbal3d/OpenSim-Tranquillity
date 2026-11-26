/*
 * Copyright (c) 2025, Tranquillity - OpenSimulator NGC
 * Utopia Skye LLC
 *
 * This Source Code Form is subject to the terms of the
 * Mozilla Public License, v. 2.0. If a copy of the MPL was not distributed
 * with this file, You can obtain one at http://mozilla.org/MPL/2.0/.
 */

using System.Text;
using System.Xml;

namespace OpenSim.Configuration.Legacy;

/// <summary>
/// Reads and writes the Nini XML configuration format:
/// <c>&lt;Nini&gt;&lt;Section Name="A"&gt;&lt;Key Name="k" Value="v"/&gt;&lt;/Section&gt;&lt;/Nini&gt;</c>.
/// Used for legacy region/asset-set files and for the XML flavour of remote configuration.
/// </summary>
public static class NiniXmlFormat
{
    public static IniData ParseFile(string path, StringComparer? sectionComparer = null, StringComparer? keyComparer = null)
    {
        using XmlReader reader = XmlReader.Create(path);
        return Parse(reader, sectionComparer, keyComparer);
    }

    public static IniData Parse(string xml, StringComparer? sectionComparer = null, StringComparer? keyComparer = null)
    {
        using XmlReader reader = XmlReader.Create(new StringReader(xml));
        return Parse(reader, sectionComparer, keyComparer);
    }

    public static IniData Parse(XmlReader reader, StringComparer? sectionComparer = null, StringComparer? keyComparer = null)
    {
        var doc = new XmlDocument { XmlResolver = null };
        doc.Load(reader);

        XmlNode? root = doc.SelectSingleNode("/Nini");
        if (root is null)
            throw new ArgumentException("Did not find Nini XML root node");

        var data = new IniData(sectionComparer, keyComparer);
        foreach (XmlNode sectionNode in root.SelectNodes("Section")!)
        {
            string? name = sectionNode.Attributes?["Name"]?.Value;
            if (name is null)
                continue;

            IniSectionData section = data.GetOrAddSection(name);
            foreach (XmlNode keyNode in sectionNode.SelectNodes("Key")!)
            {
                string? key = keyNode.Attributes?["Name"]?.Value;
                string? value = keyNode.Attributes?["Value"]?.Value;
                if (key is not null && value is not null)
                    section.Values[key] = value;
            }
        }
        return data;
    }

    public static void Write(IniData data, TextWriter writer)
    {
        using var xml = XmlWriter.Create(writer, new XmlWriterSettings { Indent = true });
        xml.WriteStartDocument();
        xml.WriteStartElement("Nini");
        foreach (IniSectionData section in data.Sections)
        {
            xml.WriteStartElement("Section");
            xml.WriteAttributeString("Name", section.Name);
            foreach (var kv in section.Values)
            {
                xml.WriteStartElement("Key");
                xml.WriteAttributeString("Name", kv.Key);
                xml.WriteAttributeString("Value", kv.Value);
                xml.WriteEndElement();
            }
            xml.WriteEndElement();
        }
        xml.WriteEndElement();
        xml.WriteEndDocument();
    }

    public static string ToXml(IniData data)
    {
        var sb = new StringBuilder();
        using (var writer = new StringWriter(sb))
            Write(data, writer);
        return sb.ToString();
    }
}
