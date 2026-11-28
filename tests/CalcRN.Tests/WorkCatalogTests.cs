using System.Text;
using System.Text.Json;
using System.Text.Json.Nodes;
using CalcRN.Core;

namespace CalcRN.Tests;

[TestClass]
public class WorkCatalogTests
{
    private static JsonObject Fixture()
    {
        JsonObject Item(string id, string code, string status) => new()
        {
            ["id"] = id, ["sourceCode"] = code, ["sourcePages"] = new JsonArray(54),
            ["sectionPath"] = "Раздел", ["sourceName"] = "Учёт", ["displayName"] = "Учёт",
            ["variant"] = id, ["unit"] = "группа", ["basisText"] = "4 пробы",
            ["sourceValueText"] = "0,5", ["sourceTimeUnit"] = "до, час.",
            ["normMinMinutes"] = 30, ["normMaxMinutes"] = 30, ["role"] = "work",
            ["groupId"] = null, ["status"] = status,
            ["note"] = status == "calculable" ? null : "Требует уточнения"
        };
        return new()
        {
            ["schemaVersion"] = 1, ["catalogVersion"] = "test",
            ["source"] = new JsonObject
            {
                ["orderNumber"] = "368", ["date"] = "2008-10-10",
                ["appendix"] = 12, ["sourceSha256"] = new string('a', 64)
            },
            ["items"] = new JsonArray(Item("first", "1.11", "pending"), Item("second", "1.1", "calculable"))
        };
    }

    private static WorkCatalog Load(JsonObject data)
    {
        using var stream = new MemoryStream(Encoding.UTF8.GetBytes(data.ToJsonString()));
        return WorkCatalog.Load(stream);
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
