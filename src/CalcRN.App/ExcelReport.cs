using System.Globalization;
using System.IO;
using CalcRN.Core;
using ClosedXML.Excel;

namespace CalcRN.App;

internal static class ExcelReport
{
    public static void Save(string path, CalculationReport report)
    {
        using var book = new XLWorkbook();
        var sheet = book.AddWorksheet("Расчет");
        for (int col = 0; col < ReportLayout.Headers.Length; col++)
            sheet.Cell(1, col + 1).Value = ReportLayout.Headers[col];
        sheet.Range("A1:E1").Style.Font.Bold = true;
        sheet.SheetView.FreezeRows(1);
        int index = 2;
        foreach (var row in report.Rows)
        {
            sheet.Cell(index, 1).Value = row.Item.DisplayName;
            sheet.Cell(index, 2).Value = row.Item.Unit!;
            var quantity = sheet.Cell(index, 3);
            if (row.Quantity > 999999999999999m)
                quantity.Value = row.Quantity.ToString(CultureInfo.InvariantCulture);
            else
                quantity.Value = (double)row.Quantity;
            SetHours(sheet.Cell(index, 4), row.Rate);
            SetHours(sheet.Cell(index, 5), row.Workload);
            index++;
        }
        sheet.Cell(index, 1).Value = ReportLayout.TotalLabel;
        SetHours(sheet.Cell(index, 5), report.Total);
        sheet.Range(index, 1, index, 5).Style.Font.Bold = true;
        sheet.Cell(++index, 1).Value = ReportLayout.SourceLine(report);
        foreach (string note in ReportLayout.Notes(report))
            sheet.Cell(++index, 1).Value = note;

        sheet.Column(1).Width = 72;
        sheet.Column(2).Width = 25;
        sheet.Column(3).Width = 18;
        sheet.Columns(4, 5).Width = 27;
        sheet.RangeUsed()!.Style.Alignment.WrapText = true;
        // Leave row heights automatic so Excel can fit wrapped text using its installed fonts.
        sheet.PageSetup.SetRowsToRepeatAtTop(1, 1);

        var temporary = Path.Combine(Path.GetDirectoryName(Path.GetFullPath(path))!, Path.GetRandomFileName());
        var stream = new FileStream(temporary, FileMode.CreateNew, FileAccess.ReadWrite, FileShare.None);
        try
        {
            using (stream)
            {
                book.SaveAs(stream);
                stream.Flush(true);
            }
            File.Move(temporary, path, true);
        }
        catch
        {
            File.Delete(temporary);
            throw;
        }
    }

    private static void SetHours(IXLCell cell, MinuteRange range)
    {
        if (range.Minimum != range.Maximum)
        {
            cell.Value = range.FormatHours();
            return;
        }
        var hours = MinuteRange.RoundedHours(range.Minimum);
        var numeric = (double)hours;
        if ((decimal)numeric != hours)
            throw new InvalidDataException("The workload exceeds spreadsheet precision.");
        cell.Value = numeric;
        cell.Style.NumberFormat.Format = "0.####";
    }
}
