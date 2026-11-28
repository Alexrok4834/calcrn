using System.Text;
using System.Text.Json.Nodes;
using CalcRN.Core;

namespace CalcRN.Tests;

internal static class CatalogFixture
{
    internal static JsonObject Fixture()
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

    internal static WorkCatalog Load(JsonObject data)
    {
        using var stream = new MemoryStream(Encoding.UTF8.GetBytes(data.ToJsonString()));
        return WorkCatalog.Load(stream);
    }
}
