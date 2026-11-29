using System.Text.Json;

namespace CalcRN.Core;

public sealed record DraftRow(string? ItemId, string Query, string Quantity);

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
        if (document.CatalogVersion != catalog.Version ||
            !string.Equals(document.CatalogSha256, catalog.ContentSha256, StringComparison.OrdinalIgnoreCase))
            throw new CatalogMismatchException();
        ValidateRows(document.Rows, catalog);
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
            if (row.ItemId is not null && !catalog.SelectableRates.ContainsKey(row.ItemId))
                throw new InvalidDataException("Unknown or unavailable work item.");
        }
    }
}

public sealed class CatalogMismatchException() : IOException("The calculation uses a different catalog.");
