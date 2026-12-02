// Copyright (c) 2026 TriasDev GmbH & Co. KG
// Licensed under the MIT License. See LICENSE file in the project root for full license information.

using System.Diagnostics;
using System.Globalization;
using System.Text.RegularExpressions;
using TriasDev.Templify.Core;
using TriasDev.Templify.Tests.Odt;

namespace TriasDev.Templify.Builder.Tests;

/// <summary>
/// Measures what LibreOffice lays out: the first page of a built and filled template as a PDF, its words with their
/// boxes (poppler's pdftotext) and its ink as pixels (pdftoppm). Positions are in points from the page's top left.
/// </summary>
internal static partial class PdfLayout
{
    /// <summary>A word on the first page: its text and box.</summary>
    public sealed record Word(string Text, double XMin, double YMin, double XMax, double YMax);

    /// <summary>The first page rendered in grey: <see cref="IsInk"/> tells dark pixels, <see cref="Points"/> converts.</summary>
    public sealed class Ink(int width, int height, byte[] pixels, int dpi)
    {
        public int Width { get; } = width;

        public int Height { get; } = height;

        public double Points(int pixel) => pixel * 72.0 / dpi;

        public int Pixel(double points) => (int)Math.Round(points * dpi / 72.0, MidpointRounding.AwayFromZero);

        public bool IsInk(int x, int y) => pixels[(y * Width) + x] < 160;

        /// <summary>The runs of ink in a row: (first, last) pixel, inclusive.</summary>
        public List<(int First, int Last)> Runs(int y)
        {
            List<(int, int)> runs = new List<(int, int)>();
            int start = -1;
            for (int x = 0; x <= Width; x++)
            {
                bool ink = x < Width && IsInk(x, y);
                if (ink && start < 0)
                {
                    start = x;
                }
                else if (!ink && start >= 0)
                {
                    runs.Add((start, x - 1));
                    start = -1;
                }
            }

            return runs;
        }

        /// <summary>The runs of ink in a column: (first, last) pixel, inclusive.</summary>
        public List<(int First, int Last)> ColumnRuns(int x)
        {
            List<(int, int)> runs = new List<(int, int)>();
            int start = -1;
            for (int y = 0; y <= Height; y++)
            {
                bool ink = y < Height && IsInk(x, y);
                if (ink && start < 0)
                {
                    start = y;
                }
                else if (!ink && start >= 0)
                {
                    runs.Add((start, y - 1));
                    start = -1;
                }
            }

            return runs;
        }
    }

    /// <summary>Builds, fills (checking the invariants) and converts to PDF with LibreOffice.</summary>
    public static byte[] Pdf(ITemplateDefinition definition, TemplateFormat format, string json = "{}")
    {
        LibreOfficeRunner.RequireExecutable();
        (GeneratedTemplate template, byte[] filled) = BuilderHarness.BuildAndFill(definition, format, json);
        return LibreOfficeRunner.Convert(filled, template.FileExtension.TrimStart('.'), "pdf", "pdf");
    }

    /// <summary>The words of a page (the first by default) in reading order.</summary>
    public static List<Word> Words(byte[] pdf, int page = 1)
    {
        string number = page.ToString(CultureInfo.InvariantCulture);
        string html = Run(Tool("pdftotext"), pdf, "pdf", (file, _) => ["-bbox", "-f", number, "-l", number, file, "-"], output: null);
        return WordBox().Matches(html).Select(m => new Word(
            System.Net.WebUtility.HtmlDecode(m.Groups[5].Value),
            Number(m.Groups[1].Value),
            Number(m.Groups[2].Value),
            Number(m.Groups[3].Value),
            Number(m.Groups[4].Value))).ToList();
    }

    /// <summary>The first word with this text.</summary>
    public static Word Find(this List<Word> words, string text) =>
        words.FirstOrDefault(w => w.Text == text) ?? throw new InvalidOperationException($"No word '{text}' in [{string.Join(" ", words.Select(w => w.Text))}].");

    /// <summary>The first page as grey pixels at <paramref name="dpi"/>.</summary>
    public static Ink Pixels(byte[] pdf, int dpi = 288)
    {
        byte[] pgm = File.ReadAllBytes(Run(Tool("pdftoppm"), pdf, "pdf", (file, output) => ["-gray", "-r", dpi.ToString(CultureInfo.InvariantCulture), "-f", "1", "-l", "1", "-singlefile", file, output!], output: ".pgm"));
        int position = 0;
        string Token()
        {
            while (char.IsWhiteSpace((char)pgm[position]))
            {
                position++;
            }

            int start = position;
            while (!char.IsWhiteSpace((char)pgm[position]))
            {
                position++;
            }

            return System.Text.Encoding.ASCII.GetString(pgm, start, position - start);
        }

        Assert.Equal("P5", Token());
        int width = int.Parse(Token(), CultureInfo.InvariantCulture);
        int height = int.Parse(Token(), CultureInfo.InvariantCulture);
        _ = Token();
        position++;
        return new Ink(width, height, pgm[position..(position + (width * height))], dpi);
    }

    private static string Tool(string name)
    {
        string? executable = new[] { "/opt/homebrew/bin/", "/usr/local/bin/", "/usr/bin/" }.Select(d => d + name).FirstOrDefault(File.Exists);
        Assert.SkipWhen(executable == null, name + " (poppler) is not installed.");
        return executable!;
    }

    /// <summary>Runs a tool on the PDF; returns its standard output, or the path of the output file when one is named.</summary>
    private static string Run(string executable, byte[] pdf, string extension, Func<string, string?, string[]> arguments, string? output)
    {
        string directory = Path.Combine(Path.GetTempPath(), "templify-pdf-" + Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(directory);
        string file = Path.Combine(directory, "in." + extension);
        File.WriteAllBytes(file, pdf);
        string? outputRoot = output is null ? null : Path.Combine(directory, "out");
        ProcessStartInfo start = new ProcessStartInfo(executable) { RedirectStandardOutput = true, UseShellExecute = false };
        foreach (string argument in arguments(file, outputRoot))
        {
            start.ArgumentList.Add(argument);
        }

        using Process process = Process.Start(start)!;
        string text = process.StandardOutput.ReadToEnd();
        process.WaitForExit();
        if (output is null)
        {
            Directory.Delete(directory, recursive: true);
            return text;
        }

        // The caller reads the file; the temporary directory is left for the OS (one small file per test).
        return outputRoot + output;
    }

    private static double Number(string text) => double.Parse(text, CultureInfo.InvariantCulture);

    [GeneratedRegex("<word xMin=\"([0-9.]+)\" yMin=\"([0-9.]+)\" xMax=\"([0-9.]+)\" yMax=\"([0-9.]+)\">([^<]+)</word>")]
    private static partial Regex WordBox();
}
