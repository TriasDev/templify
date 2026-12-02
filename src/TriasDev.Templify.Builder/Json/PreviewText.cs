// Copyright (c) 2026 TriasDev GmbH & Co. KG
// Licensed under the MIT License. See LICENSE file in the project root for full license information.

using System.IO.Compression;
using System.Text;
using System.Xml.Linq;
using TriasDev.Templify.Core;

namespace TriasDev.Templify.Builder.Json;

/// <summary>
/// The text of a filled document as a person reads it: one line per paragraph, the body first, then the headers and
/// footers; tabs as tabs, line breaks as new lines, ODF's space runs as spaces.
/// </summary>
internal static class PreviewText
{
    private static readonly XNamespace _w = "http://schemas.openxmlformats.org/wordprocessingml/2006/main";
    private static readonly XNamespace _text = "urn:oasis:names:tc:opendocument:xmlns:text:1.0";
    private static readonly XNamespace _office = "urn:oasis:names:tc:opendocument:xmlns:office:1.0";
    private static readonly XNamespace _style = "urn:oasis:names:tc:opendocument:xmlns:style:1.0";

    public static string Of(byte[] package, TemplateFormat format)
    {
        using ZipArchive zip = new ZipArchive(new MemoryStream(package));
        XDocument Load(string name)
        {
            using Stream stream = zip.GetEntry(name)!.Open();
            return XDocument.Load(stream, LoadOptions.PreserveWhitespace);
        }

        List<string> lines = new List<string>();
        if (format == TemplateFormat.Docx)
        {
            IEnumerable<string> parts = new[] { "word/document.xml" }
                .Concat(zip.Entries.Select(e => e.FullName).Where(n => n.StartsWith("word/header", StringComparison.Ordinal)).Order(StringComparer.Ordinal))
                .Concat(zip.Entries.Select(e => e.FullName).Where(n => n.StartsWith("word/footer", StringComparison.Ordinal)).Order(StringComparer.Ordinal));
            foreach (string part in parts)
            {
                lines.AddRange(Load(part).Descendants(_w + "p").Select(Docx));
            }
        }
        else
        {
            XName[] paragraphs = [_text + "p", _text + "h"];
            lines.AddRange(Load("content.xml").Descendants(_office + "text").Descendants().Where(e => paragraphs.Contains(e.Name)).Select(Odt));
            lines.AddRange(Load("styles.xml").Descendants(_style + "master-page").Descendants().Where(e => paragraphs.Contains(e.Name)).Select(Odt));
        }

        return string.Join("\n", lines);
    }

    private static string Docx(XElement paragraph)
    {
        StringBuilder text = new StringBuilder();
        foreach (XElement element in paragraph.Descendants().Where(e => e.Ancestors(_w + "p").First() == paragraph))
        {
            if (element.Name == _w + "t")
            {
                text.Append(element.Value);
            }
            else if (element.Name == _w + "tab" && element.Parent?.Name == _w + "r")
            {
                text.Append('\t');
            }
            else if (element.Name == _w + "br" || element.Name == _w + "cr")
            {
                text.Append('\n');
            }
        }

        return text.ToString();
    }

    private static string Odt(XElement paragraph)
    {
        StringBuilder text = new StringBuilder();
        Append(paragraph, text);
        return text.ToString();
    }

    private static void Append(XElement element, StringBuilder text)
    {
        foreach (XNode node in element.Nodes())
        {
            switch (node)
            {
                case XText value:
                    text.Append(value.Value);
                    break;
                case XElement child when child.Name == _text + "s":
                    text.Append(' ', int.TryParse((string?)child.Attribute(_text + "c"), out int count) ? count : 1);
                    break;
                case XElement child when child.Name == _text + "tab":
                    text.Append('\t');
                    break;
                case XElement child when child.Name == _text + "line-break":
                    text.Append('\n');
                    break;
                case XElement child when child.Name == _text + "p" || child.Name == _text + "h" || child.Name == _text + "note":
                    break; // listed as their own lines (a note's paragraphs), not inside this one
                case XElement child:
                    Append(child, text);
                    break;
            }
        }
    }
}
