// Copyright (c) 2026 TriasDev GmbH & Co. KG
// Licensed under the MIT License. See LICENSE file in the project root for full license information.

using System.Globalization;
using System.IO.Compression;
using System.Xml;

namespace TriasDev.Templify.Builder;

/// <summary>
/// Reads an uploaded package once within the limits of <see cref="TemplateCheckOptions"/> before anything parses it
/// (#302): entries, unpacked bytes (counted while reading, since declared sizes can lie), XML bytes and the text of one
/// paragraph. An entry is XML by its content, not its name (a package may name its main part <c>document.bin</c>). A
/// package that is not a ZIP is left to the format check; an entry that cannot be read (encrypted, an unknown
/// compression) is skipped, since the engine cannot read it either.
/// </summary>
internal static class PackageLimits
{
    private const string WordNamespace = "http://schemas.openxmlformats.org/wordprocessingml/2006/main";
    private const string TextNamespace = "urn:oasis:names:tc:opendocument:xmlns:text:1.0";

    /// <summary>The first limit the package exceeds, as a TB9300 problem; null when it is within all of them.</summary>
    public static TemplateCheckProblem? Check(byte[] package, TemplateCheckOptions options)
    {
        try
        {
            using ZipArchive archive = new ZipArchive(new MemoryStream(package, writable: false), ZipArchiveMode.Read);
            if (archive.Entries.Count > options.MaximumEntries)
            {
                return Problem(
                    archive.Entries[options.MaximumEntries].FullName,
                    $"The package has {archive.Entries.Count} entries; at most {options.MaximumEntries} are read (TemplateCheckOptions.MaximumEntries).");
            }

            Counter counter = new Counter(options);
            foreach (ZipArchiveEntry entry in archive.Entries)
            {
                try
                {
                    if (Read(entry, counter, options) is { } problem)
                    {
                        return problem;
                    }
                }
                catch (Exception exception) when (exception is InvalidDataException or NotSupportedException or IOException)
                {
                    // Unreadable here, so unreadable for the engine: what it yielded so far is counted.
                }
            }
        }
        catch (Exception exception) when (exception is InvalidDataException or NotSupportedException or IOException)
        {
            // Not a ZIP, or a damaged directory: the format check reports it.
        }

        return null;
    }

    private static TemplateCheckProblem? Read(ZipArchiveEntry entry, Counter counter, TemplateCheckOptions options)
    {
        bool markup = LooksLikeXml(entry);
        using CountingStream stream = new CountingStream(entry.Open(), counter, markup);
        try
        {
            if (markup)
            {
                if (Paragraphs(stream, options.MaximumParagraphLength) is { } paragraph)
                {
                    return Problem(
                        $"{entry.FullName}, paragraph {paragraph.ToString(CultureInfo.InvariantCulture)}",
                        $"A paragraph has more than {options.MaximumParagraphLength} characters of text (TemplateCheckOptions.MaximumParagraphLength).");
                }
            }

            stream.CopyTo(Stream.Null);
        }
        catch (LimitException exception)
        {
            return Problem(entry.FullName, exception.Message);
        }

        return null;
    }

    /// <summary>
    /// Whether an entry starts like XML: <c>&lt;</c> after an optional byte order mark and white space (a UTF-16 mark
    /// counts too). Media, fonts and other binary data do not.
    /// </summary>
    private static bool LooksLikeXml(ZipArchiveEntry entry)
    {
        Span<byte> start = stackalloc byte[64];
        int length = 0;
        using (Stream stream = entry.Open())
        {
            int read;
            while (length < start.Length && (read = stream.Read(start[length..])) > 0)
            {
                length += read;
            }
        }

        ReadOnlySpan<byte> bytes = start[..length];
        if (bytes.StartsWith((ReadOnlySpan<byte>)[0xFF, 0xFE]) || bytes.StartsWith((ReadOnlySpan<byte>)[0xFE, 0xFF]))
        {
            return true;
        }

        if (bytes.StartsWith((ReadOnlySpan<byte>)[0xEF, 0xBB, 0xBF]))
        {
            bytes = bytes[3..];
        }

        bytes = bytes.TrimStart((ReadOnlySpan<byte>)[(byte)' ', (byte)'\t', (byte)'\r', (byte)'\n']);
        return bytes.Length > 0 && bytes[0] == (byte)'<';
    }

    /// <summary>The 1-based number of the first paragraph (in document order) with too much text; null when none.</summary>
    private static int? Paragraphs(Stream stream, int maximum)
    {
        XmlReaderSettings settings = new XmlReaderSettings { DtdProcessing = DtdProcessing.Prohibit, XmlResolver = null, CloseInput = false };
        Stack<(int Number, long Length)> open = new Stack<(int, long)>();
        int paragraphs = 0;
        try
        {
            using XmlReader reader = XmlReader.Create(stream, settings);
            while (reader.Read())
            {
                switch (reader.NodeType)
                {
                    case XmlNodeType.Element when IsParagraph(reader):
                        paragraphs++;
                        if (!reader.IsEmptyElement)
                        {
                            open.Push((paragraphs, 0));
                        }

                        break;
                    case XmlNodeType.EndElement when open.Count > 0 && IsParagraph(reader):
                        open.Pop();
                        break;
                    case XmlNodeType.Text or XmlNodeType.CDATA or XmlNodeType.SignificantWhitespace or XmlNodeType.Whitespace when open.Count > 0:
                        (int number, long length) = open.Pop();
                        length += reader.Value.Length;
                        if (length > maximum)
                        {
                            return number;
                        }

                        open.Push((number, length));
                        break;
                }
            }
        }
        catch (XmlException)
        {
            // Malformed XML: the engine reports it; the rest of the entry is still counted.
        }

        return null;
    }

    private static bool IsParagraph(XmlReader reader) =>
        (reader.LocalName == "p" && reader.NamespaceURI is WordNamespace or TextNamespace)
        || (reader.LocalName == "h" && reader.NamespaceURI == TextNamespace);

    private static TemplateCheckProblem Problem(string location, string message) =>
        new TemplateCheckProblem(CheckCodes.Syntax, TemplateCheckSeverity.Error, message) { Location = location };

    private sealed class LimitException(string message) : Exception(message);

    /// <summary>The bytes read so far, all entries and XML entries.</summary>
    private sealed class Counter(TemplateCheckOptions options)
    {
        private long _total;
        private long _markup;

        public void Add(int count, bool markup)
        {
            _total += count;
            if (_total > options.MaximumUnpackedSize)
            {
                throw new LimitException($"The package unpacks to more than {options.MaximumUnpackedSize} bytes (TemplateCheckOptions.MaximumUnpackedSize).");
            }

            if (markup)
            {
                _markup += count;
                if (_markup > options.MaximumMarkupSize)
                {
                    throw new LimitException($"The package's XML unpacks to more than {options.MaximumMarkupSize} bytes (TemplateCheckOptions.MaximumMarkupSize).");
                }
            }
        }
    }

    /// <summary>A read-only stream that counts what it yields.</summary>
    private sealed class CountingStream(Stream inner, Counter counter, bool markup) : Stream
    {
        public override bool CanRead => true;

        public override bool CanSeek => false;

        public override bool CanWrite => false;

        public override long Length => throw new NotSupportedException();

        public override long Position
        {
            get => throw new NotSupportedException();
            set => throw new NotSupportedException();
        }

        public override int Read(byte[] buffer, int offset, int count)
        {
            int read = inner.Read(buffer, offset, count);
            counter.Add(read, markup);
            return read;
        }

        public override void Flush()
        {
        }

        public override long Seek(long offset, SeekOrigin origin) => throw new NotSupportedException();

        public override void SetLength(long value) => throw new NotSupportedException();

        public override void Write(byte[] buffer, int offset, int count) => throw new NotSupportedException();

        protected override void Dispose(bool disposing)
        {
            if (disposing)
            {
                inner.Dispose();
            }

            base.Dispose(disposing);
        }
    }
}
