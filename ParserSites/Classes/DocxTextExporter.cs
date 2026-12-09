using DocumentFormat.OpenXml;
using DocumentFormat.OpenXml.Packaging;
using DocumentFormat.OpenXml.Wordprocessing;
using System.IO;

namespace ParserSites.Classes;

public static class DocxTextExporter
{
    public static void Export(Stream stream, string text)
    {
        if (stream.CanSeek)
            stream.SetLength(0);

        using var document = WordprocessingDocument.Create(stream, WordprocessingDocumentType.Document);
        var mainPart = document.AddMainDocumentPart();
        mainPart.Document = new Document(new Body());

        var body = mainPart.Document.Body!;
        var lines = text.Replace("\r\n", "\n").Replace('\r', '\n').Split('\n');

        foreach (var line in lines)
            body.Append(CreateParagraph(line));

        body.Append(new SectionProperties(
            new PageSize { Width = 11906U, Height = 16838U },
            new PageMargin
            {
                Top = 720,
                Right = 720U,
                Bottom = 720,
                Left = 720U,
                Header = 708U,
                Footer = 708U,
                Gutter = 0U
            }));

        mainPart.Document.Save();
    }

    private static Paragraph CreateParagraph(string line)
    {
        var paragraph = new Paragraph();
        if (line.Length == 0)
            return paragraph;

        var run = new Run(new RunProperties(
            new RunFonts { Ascii = "Consolas", HighAnsi = "Consolas" },
            new FontSize { Val = "20" }));

        var segments = line.Split('\t');
        for (var index = 0; index < segments.Length; index++)
        {
            if (index > 0)
                run.Append(new TabChar());

            if (segments[index].Length > 0)
            {
                run.Append(new Text(segments[index])
                {
                    Space = SpaceProcessingModeValues.Preserve
                });
            }
        }

        paragraph.Append(run);
        return paragraph;
    }
}
