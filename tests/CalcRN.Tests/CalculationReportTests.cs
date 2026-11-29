using System.Text.Json.Nodes;
using CalcRN.App;
using CalcRN.Core;
using ClosedXML.Excel;
using static CalcRN.Tests.CatalogFixture;

namespace CalcRN.Tests;

[TestClass]
public class CalculationReportTests
{
    [TestMethod]
    public void IncompleteDraftCannotProduceReport()
    {
        var report = CalculationReport.Create(Load(Fixture()), [new(null, "уч", "")], out var error);
        Assert.IsNull(report);
        Assert.AreEqual(WorkloadError.MissingItem, error);
    }

    [TestMethod]
    public void EmptyCalculationProducesZero()
    {
        var report = CalculationReport.Create(Load(Fixture()), [new(null, "", "")], out var error);
        Assert.IsNull(error);
        Assert.IsTrue(report!.Rows.IsEmpty);
        Assert.AreEqual(default(MinuteRange), report.Total);
    }

    [TestMethod]
    public void ExcelRoundTripPreservesTypesRangesAndConditions()
    {
        var data = Fixture();
        data["source"]!["footnotes"] = JsonNode.Parse("""
            [{"marker":"<*>","text":"Общее условие","page":104},
             {"marker":"<**>","text":"Отдельное условие","page":104}]
            """);
        var scalar = data["items"]![1]!;
        scalar["sectionPath"] = "Раздел <*>";
        scalar["displayName"] = "=1+1";
        scalar["note"] = "Предупреждение";
        var interval = scalar.DeepClone();
        interval["id"] = "range";
        interval["normMinMinutes"] = 90;
        interval["normMaxMinutes"] = 125;
        data["items"]!.AsArray().Add(interval);
        var catalog = Load(data);
        Assert.IsTrue(catalog.Find("first")!.Footnotes.IsEmpty);
        Assert.AreEqual("<*>", catalog.Find("second")!.Footnotes.Single().Marker);
        var report = CalculationReport.Create(catalog,
            [new("second", "", "3"), new(null, "", ""), new("range", "", "2")], out var error);
        Assert.IsNull(error);
        var path = Path.Combine(Path.GetTempPath(), Guid.NewGuid() + ".xlsx");
        try
        {
            ExcelReport.Save(path, report!);
            using var book = new XLWorkbook(path);
            Assert.HasCount(1, book.Worksheets);
            var sheet = book.Worksheet("Расчет");
            Assert.AreEqual("Наименование выполненных работ", sheet.Cell("A1").GetString());
            Assert.AreEqual("Количество часов, затраченное на работу", sheet.Cell("E1").GetString());
            Assert.AreEqual("=1+1", sheet.Cell("A2").GetString());
            Assert.IsFalse(sheet.Cell("A2").HasFormula);
            Assert.AreEqual("группа", sheet.Cell("B2").GetString());
            Assert.AreEqual(XLDataType.Number, sheet.Cell("C2").DataType);
            Assert.AreEqual(3d, sheet.Cell("C2").GetDouble());
            Assert.AreEqual(0.5d, sheet.Cell("D2").GetDouble());
            Assert.AreEqual(1.5d, sheet.Cell("E2").GetDouble());
            Assert.AreEqual("1,5–2,0833", sheet.Cell("D3").GetString());
            Assert.AreEqual("3–4,1667", sheet.Cell("E3").GetString());
            Assert.AreEqual("4,5–5,6667", sheet.Cell("E4").GetString());
            Assert.Contains("368", sheet.Cell("A5").GetString());
            Assert.Contains("Предупреждение", sheet.Cell("A6").GetString());
            var notes = sheet.Column(1).CellsUsed().Select(cell => cell.GetString()).ToList();
            Assert.AreEqual(1, notes.Count(text => text == "<*> Общее условие (стр. 104)"));
            Assert.IsFalse(notes.Any(text => text.Contains("Отдельное условие")));
            Assert.IsFalse(sheet.CellsUsed().Any(c => c.HasFormula));
        }
        finally { File.Delete(path); }
    }
}
