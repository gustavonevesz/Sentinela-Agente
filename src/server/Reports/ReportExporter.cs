using System.Globalization;
using DocumentFormat.OpenXml;
using DocumentFormat.OpenXml.Packaging;
using DocumentFormat.OpenXml.Spreadsheet;
using PdfSharp;
using PdfSharp.Drawing;
using PdfSharp.Fonts;
using PdfSharp.Pdf;

namespace Sentinela.Server.Reports;

internal sealed class ReportExporter(IConfiguration config)
{
    private static readonly object FontLock = new();
    private static readonly XSolidBrush Navy = new(XColor.FromArgb(11, 18, 32));
    private static readonly XSolidBrush Blue = new(XColor.FromArgb(29, 78, 216));
    private static readonly XSolidBrush Green = new(XColor.FromArgb(34, 214, 160));
    private static readonly XSolidBrush Paper = new(XColor.FromArgb(237, 243, 248));

    public byte[] Render(ReportDocument content, string format) => format switch
    {
        "pdf" => Pdf(content), "xlsx" => Spreadsheet(content),
        _ => throw new ArgumentOutOfRangeException(nameof(format))
    };

    private byte[] Pdf(ReportDocument content)
    {
        lock (FontLock) GlobalFontSettings.FontResolver ??= new ReportFonts(config);
        using var document = new PdfDocument();
        document.Info.Title = $"Sentinela — {content.Title}";
        document.Info.Author = "Sentinela";
        var normal = new XFont("Sentinela Report", 9, XFontStyleEx.Regular);
        var bold = new XFont("Sentinela Report", 9, XFontStyleEx.Bold);
        var heading = new XFont("Sentinela Report", 15, XFontStyleEx.Bold);
        var title = new XFont("Sentinela Report", 20, XFontStyleEx.Bold);
        var graphic = XGraphics.FromPdfPage(NewPage(document));
        var width = document.Pages[0].Width.Point;
        var tableWidth = width - 72;
        const double bottom = 545;
        double y = 0;

        void Header()
        {
            graphic.DrawRectangle(Navy, 0, 0, width, 87);
            graphic.DrawString("SENTINELA  /  MASTER HEALTH", bold, Green, 36, 21);
            graphic.DrawString(content.Title, title, XBrushes.White, 36, 48);
            graphic.DrawString($"{DateLabel(content.From)} a {DateLabel(content.Through)} · {content.Timezone}",
                normal, XBrushes.White, 36, 70);
            graphic.DrawString($"Página {document.PageCount}", normal, Navy, width - 96, 570);
            y = 104;
        }
        void Next()
        {
            graphic.Dispose();
            graphic = XGraphics.FromPdfPage(NewPage(document));
            Header();
        }
        void Write(string text, XFont font, double x, double baseline, double max, XBrush brush)
        {
            text = text.Replace('\r', ' ').Replace('\n', ' ').Replace('\t', ' ');
            if (graphic.MeasureString(text, font).Width > max)
            {
                var end = text.Length;
                while (end > 0 && graphic.MeasureString(text[..end] + "…", font).Width > max) end--;
                if (end > 0 && char.IsHighSurrogate(text[end - 1])) end--;
                text = text[..end] + "…";
            }
            graphic.DrawString(text, font, brush, x, baseline);
        }
        void Row(string[] values, double[] columns, bool header, bool shade)
        {
            if (header || shade) graphic.DrawRectangle(header ? Blue : Paper, 36, y, tableWidth, 19);
            double x = 36;
            for (var col = 0; col < values.Length; col++)
            {
                Write(values[col], header ? bold : normal, x + 7, y + 13, columns[col] - 14, header ? XBrushes.White : Navy);
                x += columns[col];
            }
            y += 19;
        }

        try
        {
            Header();
            foreach (var note in content.Notes)
            {
                Write(note, normal, 36, y, tableWidth, Navy);
                y += 13;
            }
            y += 7;
            foreach (var block in content.Blocks)
            {
                if (y > bottom - (block.Key == "summary" ? 145 : 65)) Next();
                Write(block.Title, heading, 36, y + 15, tableWidth, Navy);
                y += 21;
                if (block.Key == "summary" && block.Rows.Length >= 3)
                {
                    var scale = Math.Max(1m, decimal.Parse(block.Rows[0][1], CultureInfo.InvariantCulture));
                    foreach (var row in block.Rows.Take(3))
                    {
                        Write(row[0], bold, 36, y + 12, 190, Navy);
                        graphic.DrawRectangle(Paper, 238, y, 280, 14);
                        if (decimal.TryParse(row[1], NumberStyles.Number, CultureInfo.InvariantCulture, out var amount) && amount > 0)
                            graphic.DrawRectangle(Blue, 238, y, Math.Min(1d, (double)(amount / scale)) * 280, 14);
                        Write(row[1], bold, 529, y + 12, 80, Navy);
                        y += 20;
                    }
                    y += 5;
                }
                var columns = block.Columns.Length switch
                {
                    3 => new[] { tableWidth * .38, tableWidth * .17, tableWidth * .45 },
                    4 => new[] { tableWidth * .19, tableWidth * .23, tableWidth * .22, tableWidth * .36 },
                    _ => Enumerable.Repeat(tableWidth / block.Columns.Length, block.Columns.Length).ToArray()
                };
                Row(block.Columns, columns, true, false);
                if (block.Rows.Length == 0) Row(["Sem registros para o recorte."], [tableWidth], false, false);
                for (var index = 0; index < block.Rows.Length; index++)
                {
                    if (y + 19 > bottom)
                    {
                        Next();
                        Write(block.Title, heading, 36, y + 15, tableWidth, Navy);
                        y += 21;
                        Row(block.Columns, columns, true, false);
                    }
                    Row(block.Rows[index], columns, false, index % 2 == 0);
                }
                if (block.Truncated)
                {
                    if (y + 19 > bottom) Next();
                    Row(["Exibição limitada aos primeiros registros deste modelo."], [tableWidth], false, false);
                }
                y += 17;
            }
        }
        finally { graphic.Dispose(); }
        using var output = new MemoryStream();
        document.Save(output, false);
        return output.ToArray();
    }

    private static PdfPage NewPage(PdfDocument document)
    {
        var page = document.AddPage();
        page.Size = PageSize.A4;
        page.Orientation = PageOrientation.Landscape;
        return page;
    }

    private static byte[] Spreadsheet(ReportDocument content)
    {
        using var output = new MemoryStream();
        using (var document = SpreadsheetDocument.Create(output, SpreadsheetDocumentType.Workbook))
        {
            var workbook = document.AddWorkbookPart();
            workbook.Workbook = new Workbook();
            var styles = workbook.AddNewPart<WorkbookStylesPart>();
            styles.Stylesheet = new Stylesheet(
                new Fonts(new Font(), new Font(new Bold(), new Color { Rgb = "FFFFFFFF" })),
                new Fills(new Fill(new PatternFill { PatternType = PatternValues.None }),
                    new Fill(new PatternFill { PatternType = PatternValues.Gray125 }),
                    new Fill(new PatternFill(new ForegroundColor { Rgb = "FF1D4ED8" }, new BackgroundColor { Indexed = 64U })
                        { PatternType = PatternValues.Solid })),
                new Borders(new Border()), new CellStyleFormats(new CellFormat()),
                new CellFormats(new CellFormat(), new CellFormat { FontId = 1U, FillId = 2U, ApplyFont = true, ApplyFill = true }));
            styles.Stylesheet.Save();
            var sheets = workbook.Workbook.AppendChild(new Sheets());
            Sheet(workbook, sheets, "Leia-me", ["Campo", "Descrição"],
            [
                ["Relatório", content.Title], ["De", DateLabel(content.From)], ["Até", DateLabel(content.Through)],
                ["Fuso", content.Timezone], ["Geração", ReportRules.Timestamp(content.GeneratedAt)],
                ..content.Notes.Select(note => new[] { "Cobertura", note })
            ]);
            foreach (var block in content.Blocks)
            {
                var rows = block.Rows.ToList();
                if (block.Truncated) rows.Add(["Exibição limitada aos primeiros registros deste modelo."]);
                Sheet(workbook, sheets, block.Title, block.Columns, rows, block.NumericColumns);
            }
            workbook.Workbook.Save();
        }
        return output.ToArray();
    }

    private static void Sheet(WorkbookPart workbook, Sheets sheets, string name, string[] headings,
        IEnumerable<string[]> rows, int[]? numeric = null)
    {
        var part = workbook.AddNewPart<WorksheetPart>();
        var data = new SheetData();
        var widths = new Columns(headings.Select((heading, index) => new Column
        {
            Min = (uint)(index + 1), Max = (uint)(index + 1), Width = Math.Max(24, heading.Length + 6), CustomWidth = true
        }));
        part.Worksheet = new Worksheet(widths, data);
        sheets.AppendChild(new Sheet { Id = workbook.GetIdOfPart(part), SheetId = (uint)sheets.ChildElements.Count + 1,
            Name = name[..Math.Min(31, name.Length)] });
        data.AppendChild(new Row(headings.Select(value => TextCell(value, true))));
        foreach (var values in rows)
            data.AppendChild(new Row(values.Select((value, index) =>
                numeric?.Contains(index) == true && decimal.TryParse(value, NumberStyles.Number, CultureInfo.InvariantCulture, out _)
                    ? new Cell { DataType = CellValues.Number, CellValue = new CellValue(value) } : TextCell(value, false))));
        part.Worksheet.Save();
    }

    private static Cell TextCell(string value, bool header) =>
        new(new InlineString(new Text(string.Concat(value.Where(System.Xml.XmlConvert.IsXmlChar))) { Space = SpaceProcessingModeValues.Preserve }))
        { DataType = CellValues.InlineString, StyleIndex = header ? 1U : 0U };

    private static string DateLabel(string stamp) =>
        DateOnly.ParseExact(stamp, "yyyy-MM-dd", CultureInfo.InvariantCulture).ToString("dd/MM/yyyy", CultureInfo.InvariantCulture);

    private sealed class ReportFonts : IFontResolver
    {
        private readonly byte[] regular;
        private readonly byte[] bold;

        public ReportFonts(IConfiguration config)
        {
            var directory = Environment.GetFolderPath(Environment.SpecialFolder.Fonts);
            var defaults = OperatingSystem.IsWindows()
                ? (Path.Combine(directory, "arial.ttf"), Path.Combine(directory, "arialbd.ttf"))
                : ("/usr/share/fonts/truetype/dejavu/DejaVuSans.ttf", "/usr/share/fonts/truetype/dejavu/DejaVuSans-Bold.ttf");
            regular = File.ReadAllBytes(config["Reports:RegularFont"] ?? defaults.Item1);
            bold = File.ReadAllBytes(config["Reports:BoldFont"] ?? defaults.Item2);
        }

        public FontResolverInfo ResolveTypeface(string familyName, bool boldStyle, bool italicStyle) =>
            new(boldStyle ? "Sentinela.Bold" : "Sentinela.Regular");
        public byte[] GetFont(string faceName) => faceName == "Sentinela.Bold" ? bold : regular;
    }
}
