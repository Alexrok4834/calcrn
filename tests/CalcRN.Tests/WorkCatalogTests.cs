using static CalcRN.Tests.CatalogFixture;
using CalcRN.App;
using ClosedXML.Excel;
using System.Text.Json;
using System.Text.Json.Nodes;
using CalcRN.Core;

namespace CalcRN.Tests;

[TestClass]
public class WorkCatalogTests
{
    [TestMethod]
    public void DuplicateRateInCatalogIsRejected()
    {
        var json = Fixture().ToJsonString();
        var ambiguous = json.Replace("\"normMinMinutes\":30", "\"normMinMinutes\":5,\"normMinMinutes\":30");
        Assert.AreNotEqual(json, ambiguous);
        using var stream = new MemoryStream(System.Text.Encoding.UTF8.GetBytes(ambiguous));
        Assert.Throws<JsonException>(() => WorkCatalog.Load(stream));
    }

    private static JsonObject SplitFixture()
    {
        var data = Fixture();
        var items = data["items"]!.AsArray();
        var work = items[1]!.AsObject();
        work["groupId"] = "sample";
        work["sourceValueText"] = null;
        work["breakdown"] = JsonNode.Parse("""
            {"origin":"derived","totalMinutes":40,"components":[
              {"name":"Подготовка пробы","page":54,"sourceValueText":"10","minutes":10}]}
            """);
        var preparation = work.DeepClone();
        preparation["id"] = "prep";
        preparation["role"] = "preparation";
        preparation["normMinMinutes"] = 10;
        preparation["normMaxMinutes"] = 10;
        items.Add(preparation);
        return data;
    }

    [TestMethod]
    public void DerivedSplitPreservesItsSourceWithoutOfferingTheTotal()
    {
        var catalog = Load(SplitFixture());
        var item = catalog.Find("second")!;
        Assert.IsNull(item.SourceValueText);
        Assert.AreEqual(TotalOrigin.Derived, item.Breakdown!.Origin);
        Assert.AreEqual(40m, item.Breakdown.TotalMinutes);
        Assert.AreEqual(new PreparationComponent("Подготовка пробы", 54, "10", 10m),
            item.Breakdown.Components.Single());
        Assert.HasCount(2, catalog.SelectableRates);
        Assert.AreEqual(new MinuteRange(30, 30), catalog.SelectableRates["second"]);
        Assert.AreEqual(new MinuteRange(10, 10), catalog.SelectableRates["prep"]);
    }

    [TestMethod]
    public void WastewaterAlternativeKeepsBasePreparationAndSourceInTheReport()
    {
        var data = SplitFixture();
        var items = data["items"]!.AsArray();
        foreach (var index in new[]{1, 2}) items[index]!["sourceCode"] = "2.4.1.4";
        var alternative = items[2]!.DeepClone();
        alternative["id"] = "wastewater";
        alternative["breakdown"]!["preparationFactor"] = 1.30m;
        alternative["normMinMinutes"] = 13;
        alternative["normMaxMinutes"] = 13;
        items.Add(alternative);
        var catalog = Load(data);
        var report = CalculationReport.Create(catalog,
            [new("second", "", "1"), new("wastewater", "", "2")], out var error);
        Assert.IsNull(error);
        Assert.AreEqual(new MinuteRange(56, 56), report!.Total);
        var path = Path.Combine(Path.GetTempPath(), Guid.NewGuid() + ".xlsx");
        try
        {
            ExcelReport.Save(path, report);
            using var book = new XLWorkbook(path);
            var note = book.Worksheet("Расчет").Cell("A7").GetString();
            Assert.Contains("Общий норматив по сумме стадий: 40 мин", note);
            Assert.Contains("Подготовка пробы (10 мин, стр. 54)", note);
            Assert.Contains("коэффициент 1,3", note);
        }
        finally { File.Delete(path); }
    }

    [TestMethod]
    public void IncompleteInconsistentOrNonConservingSplitIsRejected()
    {
        foreach (var invalidate in new Action<JsonArray>[]
        {
            items => items.RemoveAt(2),
            items => items[2]!["groupId"] = null,
            items => items[2]!["normMaxMinutes"] = 11,
            items => items[2]!["breakdown"]!["totalMinutes"] = 41,
            items => items[2]!["breakdown"]!["components"]![0]!["minutes"] = 11,
            items => items[1]!["sourceValueText"] = "40",
        })
        {
            var data = SplitFixture();
            invalidate(data["items"]!.AsArray());
            Assert.ThrowsExactly<InvalidDataException>(() => Load(data));
        }
    }

    [TestMethod]
    public void SearchPreservesIdentityAndUnavailableEntriesAreNotSelectable()
    {
        var catalog = Load(Fixture());
        Assert.AreEqual("second", catalog.Search("1.1")[0].Id);
        Assert.HasCount(2, catalog.Search("РАЗДЕЛ учет"));
        Assert.AreEqual("second", catalog.Search("учет", selectableOnly: true).Single().Id);
        Assert.AreEqual("Учёт", catalog.Find("first")!.SourceName);
        Assert.IsNull(catalog.Find("unknown"));
        var blocked = WorkloadCalculator.Calculate([new("first", "2")], catalog.SelectableRates);
        Assert.AreEqual(WorkloadError.UnavailableItem, blocked.TotalError);
        var selected = WorkloadCalculator.Calculate([new("second", "2")], catalog.SelectableRates);
        Assert.AreEqual("1", selected.TotalMinutes?.FormatHours());
    }

    [TestMethod]
    [DataRow("id", "first")]
    [DataRow("unit", "")]
    [DataRow("basisText", " ")]
    public void InvalidSelectableItemIsRejected(string property, string value)
    {
        var data = Fixture();
        data["items"]![1]![property] = value;
        Assert.ThrowsExactly<InvalidDataException>(() => Load(data));
    }

    [TestMethod]
    public void UnsupportedVersionAndReversedRangeAreRejected()
    {
        var data = Fixture();
        data["schemaVersion"] = 2;
        Assert.ThrowsExactly<InvalidDataException>(() => Load(data));
        data["schemaVersion"] = 1;
        data["items"]![0]!["normMaxMinutes"] = 25;
        Assert.ThrowsExactly<InvalidDataException>(() => Load(data));
    }

    [TestMethod]
    public void MissingStatusOrUnknownRoleIsRejected()
    {
        var data = Fixture();
        var item = data["items"]![0]!.AsObject();
        item.Remove("status");
        Assert.ThrowsExactly<JsonException>(() => Load(data));
        item["status"] = "reference";
        item["role"] = "other";
        Assert.ThrowsExactly<JsonException>(() => Load(data));
    }
}
