using System.Text.Json;

namespace CalcRN.Core;

public sealed record DraftRow(string? ItemId, string Query, string Quantity)
{
    public RateChoice Choice { get; init; }
    public string CustomHours { get; init; } = "";
}

public static class CalculationFile
{
    private sealed record Document(int SchemaVersion, string CatalogVersion, string CatalogSha256, DraftRow[] Rows);
    private static readonly JsonSerializerOptions Options = new()
    {
        PropertyNamingPolicy = JsonNamingPolicy.CamelCase,
        AllowDuplicateProperties = false,
        RespectRequiredConstructorParameters = true,
        RespectNullableAnnotations = true,
        WriteIndented = true
    };

    public static IReadOnlyList<DraftRow> Read(string path, WorkCatalog catalog)
    {
        using var stream = File.OpenRead(path);
        var document = JsonSerializer.Deserialize<Document>(stream, Options);
        if (document is not { SchemaVersion: 1 })
            throw new InvalidDataException("Unsupported calculation format.");
        var currentRevision = catalog.Version == "appendices-10-12-2026-12-15-r2";
        var pointBasedPilot = currentRevision && document.CatalogVersion == "appendices-10-12-2026-12-15" &&
            string.Equals(document.CatalogSha256, "2D3C1EE533C74CF7129C4475619463E0852F8C9235563E426A24B57446A1F560", StringComparison.OrdinalIgnoreCase);
        var previousPilot = document.CatalogVersion == "appendix-12-2026-11-29-r3" &&
            string.Equals(document.CatalogSha256, "0cc32467c94a90c43ef9b574c95239f18b5da23f0c0e22e250b4f66e6a5e3c8e", StringComparison.OrdinalIgnoreCase) &&
            (currentRevision || catalog.Version == "appendices-10-12-2026-12-15") &&
            document.Rows.All(row => row is not null && row.Choice == RateChoice.Range &&
                (row.ItemId is null || catalog.Find(row.ItemId) is { Appendix: 12, Status: CatalogStatus.Calculable }));
        if (!pointBasedPilot && !previousPilot && (document.CatalogVersion != catalog.Version ||
            !string.Equals(document.CatalogSha256, catalog.ContentSha256, StringComparison.OrdinalIgnoreCase)))
            throw new CatalogMismatchException();
        ValidateRows(document.Rows, catalog);
        if (pointBasedPilot)
        {
            for (int i = 0; i < document.Rows.Length; i++)
                if (document.Rows[i].ItemId == "2.1.7-work")
                    document.Rows[i] = document.Rows[i] with { ItemId = WorkCatalog.LegacyAirId };
        }
        return Array.AsReadOnly(document.Rows);
    }

    public static void Write(string path, WorkCatalog catalog, IEnumerable<DraftRow> entries, bool overwrite)
    {
        var rows = entries.ToArray();
        ValidateRows(rows, catalog);
        var document = new Document(1, catalog.Version, catalog.ContentSha256, rows);
        var target = Path.GetFullPath(path);
        var temporary = Path.Combine(Path.GetDirectoryName(target)!, Path.GetRandomFileName());
        var stream = new FileStream(temporary, FileMode.CreateNew, FileAccess.Write, FileShare.None);
        try
        {
            using (stream)
            {
                JsonSerializer.Serialize(stream, document, Options);
                stream.Flush(flushToDisk: true);
            }
            File.Move(temporary, target, overwrite);
        }
        catch
        {
            File.Delete(temporary);
            throw;
        }
    }

    private static void ValidateRows(DraftRow[] rows, WorkCatalog catalog)
    {
        foreach (var row in rows)
        {
            if (row is null || row.Query is null || row.Quantity is null)
                throw new InvalidDataException("Invalid calculation row.");
            var item = row.ItemId is null ? null : catalog.Find(row.ItemId);
            if (row.CustomHours is null || !Enum.IsDefined(row.Choice) ||
                (row.Choice != RateChoice.Range && item?.HasRange != true))
                throw new InvalidDataException("Invalid rate selection.");
            if (row.ItemId is not null && item?.CanSelect != true)
                throw new InvalidDataException("Unknown or unavailable work item.");
        }
    }
}

public sealed class CatalogMismatchException() : IOException("The calculation uses a different catalog.");
