using ClosedXML.Excel;
using ParserSites.Model;
using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;

namespace ParserSites.Classes;

public static class XlsxTableExporter
{
    private const int ExcelCellTextLimit = 32767;

    public static void Export(Stream stream, IReadOnlyCollection<Tag<object>> tags)
    {
        if (stream.CanSeek)
            stream.SetLength(0);

        using var workbook = new XLWorkbook();
        var worksheet = workbook.AddWorksheet("Таблица");

        worksheet.Cell(1, 1).SetValue("Тег");
        worksheet.Cell(1, 2).SetValue("Атрибуты");
        worksheet.Cell(1, 3).SetValue("Содержимое");

        var header = worksheet.Range(1, 1, 1, 3);
        header.Style.Font.Bold = true;
        header.Style.Font.FontColor = XLColor.White;
        header.Style.Fill.BackgroundColor = XLColor.FromHtml("#2563EB");
        header.Style.Alignment.Horizontal = XLAlignmentHorizontalValues.Center;

        var row = 2;
        foreach (var tag in tags)
        {
            var attributes = string.Join(Environment.NewLine, tag.Atribute.Select(attribute =>
                string.IsNullOrEmpty(attribute.Value)
                    ? attribute.Name
                    : $"{attribute.Name}=\"{attribute.Value}\""));

            worksheet.Cell(row, 1).SetValue(CellText(tag.Name));
            worksheet.Cell(row, 2).SetValue(CellText(attributes));
            worksheet.Cell(row, 3).SetValue(CellText(tag.Value));
            row++;
        }

        if (row > 2)
        {
            var data = worksheet.Range(2, 1, row - 1, 3);
            data.Style.Alignment.Vertical = XLAlignmentVerticalValues.Top;
            data.Style.Alignment.WrapText = true;
        }

        worksheet.Column(1).Width = 22;
        worksheet.Column(2).Width = 60;
        worksheet.Column(3).Width = 80;
        worksheet.SheetView.FreezeRows(1);
        worksheet.Range(1, 1, row - 1, 3).SetAutoFilter();

        workbook.SaveAs(stream);
    }

    private static string CellText(object? value)
    {
        var text = value?.ToString() ?? string.Empty;
        return text.Length <= ExcelCellTextLimit ? text : text[..ExcelCellTextLimit];
    }
}
