using System.Text.Json;
using System.Text.Json.Nodes;
using CalcRN.Core;
using static CalcRN.Tests.CatalogFixture;

namespace CalcRN.Tests;

[TestClass]
public class CalculationFileTests
{
    private readonly string directory = Path.Combine(Path.GetTempPath(), Guid.NewGuid().ToString("N"));
    private string Target => Path.Combine(directory, "draft.calcrn.json");
    private readonly WorkCatalog catalog = Load(Fixture());
    private static readonly DraftRow[] Entries = [new("second", "Учёт", "002"), new(null, "Поиск", "1,5"), new(null, "", "")];

    [TestInitialize]
    public void CreateDirectory() => Directory.CreateDirectory(directory);

    [TestCleanup]
    public void RemoveFiles()
    {
        foreach (var file in Directory.GetFiles(directory)) File.Delete(file);
        Directory.Delete(directory);
    }

    [TestMethod]
    public void MixedAppendicesAndRatesSurviveSaving()
    {
        var data = Fixture();
        var items = data["items"]!.AsArray();
        var manual = items[0]!;
        manual["status"] = "manual";
        manual["sourceCode"] = "2.1.7";
        manual["normMinMinutes"] = manual["normMaxMinutes"] = null;
        var range = items[1]!;
        range["appendix"] = 10;
        range["sourcePages"] = new JsonArray(52);
        range["normMaxMinutes"] = 60;
        var inspection = range.DeepClone();
        inspection["id"] = "inspection";
        inspection["appendix"] = 11;
        inspection["sourcePages"] = new JsonArray(53);
        items.Add(inspection);
        var mixed = Load(data);
        DraftRow[] rows = [
            new("first", "", "2") { CustomHours = "0,25" },
            new("second", "", "1") { Choice = RateChoice.Minimum },
            new("second", "", "1") { Choice = RateChoice.Maximum },
            new("inspection", "", "2") { Choice = RateChoice.Custom, CustomHours = "0,75" }
        ];
        CalculationFile.Write(Target, mixed, rows, false);
        var loaded = CalculationFile.Read(Target, mixed);
        CollectionAssert.AreEqual(rows, loaded.ToArray());
        var report = CalculationReport.Create(mixed, loaded, out var error);
        Assert.IsNull(error);
        Assert.AreEqual(new MinuteRange(210, 210), report!.Total);
        Assert.AreEqual(new MinuteRange(45, 45), report.Rows[3].Rate);
        StringAssert.Contains(CalcRN.App.ReportLayout.SourceLine(report), "10, 11, 12");
        foreach (var invalid in new[] { "", "0", "0,49", "1.01", "-1", "x" })
        {
            Assert.IsNull(CalculationReport.Create(mixed, [rows[3] with { CustomHours = invalid }], out error));
            Assert.AreEqual(WorkloadError.InvalidRate, error);
        }
        Assert.IsNull(CalculationReport.Create(mixed, [rows[0] with { CustomHours = "" }], out error));
        Assert.AreEqual(WorkloadError.InvalidRate, error);
    }

    [TestMethod]
    public void SavesDraftInOrderAndReplacesPreviousVersion()
    {
        CalculationFile.Write(Target, catalog, Entries, false);
        CollectionAssert.AreEqual(Entries, CalculationFile.Read(Target, catalog).ToArray());
        CalculationFile.Write(Target, catalog, Entries.Reverse(), true);
        CollectionAssert.AreEqual(Entries.Reverse().ToArray(), CalculationFile.Read(Target, catalog).ToArray());
        Assert.HasCount(1, Directory.GetFiles(directory));
    }

    [TestMethod]
    public void DuplicateQuantityInDraftIsRejected()
    {
        CalculationFile.Write(Target, catalog, Entries, false);
        var json = JsonNode.Parse(File.ReadAllText(Target))!.ToJsonString();
        var ambiguous = json.Replace("\"quantity\":\"002\"", "\"quantity\":\"002\",\"quantity\":\"5\"");
        Assert.AreNotEqual(json, ambiguous);
        File.WriteAllText(Target, ambiguous);
        Assert.Throws<JsonException>(() => CalculationFile.Read(Target, catalog));
    }

    [TestMethod]
    public void FailedReplacementPreservesOldFileAndRemovesTemporaryFile()
    {
        CalculationFile.Write(Target, catalog, Entries, false);
        Assert.Throws<IOException>(() => CalculationFile.Write(Target, catalog, [], false));
        using (File.Open(Target, FileMode.Open, FileAccess.Read, FileShare.Read))
        {
            try
            {
                CalculationFile.Write(Target, catalog, [], true);
                Assert.Fail("A reader denying deletion must prevent replacement.");
            }
            catch (Exception ex) when (ex is IOException or UnauthorizedAccessException) { }
        }
        CollectionAssert.AreEqual(Entries, CalculationFile.Read(Target, catalog).ToArray());
        Assert.HasCount(1, Directory.GetFiles(directory));
    }

    [TestMethod]
    public void CatalogHashProtectsAgainstChangesWithinSameVersion()
    {
        CalculationFile.Write(Target, catalog, Entries, false);
        var data = Fixture();
        data["items"]![1]!["unit"] = "месяц";
        Assert.ThrowsExactly<CatalogMismatchException>(() => CalculationFile.Read(Target, Load(data)));
    }

    [TestMethod]
    [DataRow("catalogVersion")]
    [DataRow("schemaVersion")]
    [DataRow("unknownId")]
    [DataRow("unavailableId")]
    [DataRow("nullRow")]
    [DataRow("invalidJson")]
    public void RejectsIncompatibleOrDamagedFiles(string change)
    {
        CalculationFile.Write(Target, catalog, Entries, false);
        var doc = JsonNode.Parse(File.ReadAllText(Target))!;
        switch (change)
        {
            case "catalogVersion": doc[change] = "older"; break;
            case "schemaVersion": doc[change] = 2; break;
            case "unknownId": doc["rows"]![1]!["itemId"] = "unknown"; break;
            case "unavailableId": doc["rows"]![1]!["itemId"] = "first"; break;
            case "nullRow": doc["rows"]![1] = null; break;
        }
        File.WriteAllText(Target, change == "invalidJson" ? "{" : doc.ToJsonString());
        if (change == "invalidJson")
            Assert.ThrowsExactly<JsonException>(() => CalculationFile.Read(Target, catalog));
        else if (change == "catalogVersion")
            Assert.ThrowsExactly<CatalogMismatchException>(() => CalculationFile.Read(Target, catalog));
        else
            Assert.ThrowsExactly<InvalidDataException>(() => CalculationFile.Read(Target, catalog));
    }
}
