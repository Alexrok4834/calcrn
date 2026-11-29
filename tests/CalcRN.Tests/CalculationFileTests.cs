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
