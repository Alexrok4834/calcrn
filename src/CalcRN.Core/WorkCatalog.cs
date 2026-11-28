using System.Collections.Frozen;
using System.Collections.Immutable;
using System.Text.Json;
using System.Text.Json.Serialization;

namespace CalcRN.Core;

public enum CatalogStatus { Calculable, Pending, Reference, Excluded }
public enum CatalogRole { Work, Preparation, Standalone }

public sealed record CatalogSource(string OrderNumber, string Date, int Appendix, string SourceSha256);

public sealed record CatalogItem(
    string Id, string SourceCode, ImmutableArray<int> SourcePages, string SectionPath,
    string SourceName, string DisplayName, string? Variant, string? Unit, string? BasisText,
    string? SourceValueText, string SourceTimeUnit, decimal? NormMinMinutes,
    decimal? NormMaxMinutes, CatalogRole Role, string? GroupId, CatalogStatus Status, string? Note);

public sealed class WorkCatalog
{
    private sealed record Document(int SchemaVersion, string CatalogVersion, CatalogSource Source, CatalogItem[] Items);
    private static readonly JsonSerializerOptions Options = new()
    {
        PropertyNamingPolicy = JsonNamingPolicy.CamelCase,
        RespectRequiredConstructorParameters = true,
        RespectNullableAnnotations = true,
        Converters = { new JsonStringEnumConverter(JsonNamingPolicy.CamelCase, allowIntegerValues: false) }
    };

    private readonly FrozenDictionary<string, CatalogItem> byId;
    public string ContentSha256 { get; }
    public string Version { get; }
    public CatalogSource Source { get; }
    public IReadOnlyList<CatalogItem> Items { get; }
    public IReadOnlyDictionary<string, MinuteRange> SelectableRates { get; }

    private WorkCatalog(Document document, string contentSha256)
    {
        ContentSha256 = contentSha256;
        Version = document.CatalogVersion;
        Source = document.Source;
        Items = Array.AsReadOnly(document.Items);
        byId = Items.ToFrozenDictionary(item => item.Id, StringComparer.Ordinal);
        SelectableRates = Items.Where(item => item.Status == CatalogStatus.Calculable)
            .ToFrozenDictionary(item => item.Id,
                item => new MinuteRange(item.NormMinMinutes!.Value, item.NormMaxMinutes!.Value),
                StringComparer.Ordinal);
    }

    public static WorkCatalog Load(Stream json)
    {
        using var content = new MemoryStream();
        json.CopyTo(content);
        var bytes = content.GetBuffer().AsSpan(0, checked((int)content.Length));
        var document = JsonSerializer.Deserialize<Document>(bytes, Options);
        if (document is not { SchemaVersion: 1, Items.Length: > 0 } ||
            string.IsNullOrWhiteSpace(document.CatalogVersion) ||
            document.Source is not { Appendix: 12, SourceSha256.Length: 64 } source ||
            !source.SourceSha256.All(char.IsAsciiHexDigit) ||
            string.IsNullOrWhiteSpace(source.OrderNumber) || string.IsNullOrWhiteSpace(source.Date))
            throw new InvalidDataException("Invalid catalog header.");

        var ids = new HashSet<string>(StringComparer.Ordinal);
        foreach (var item in document.Items)
        {
            if (item is null || string.IsNullOrWhiteSpace(item.Id) ||
                !item.Id.All(c => char.IsAsciiLetterOrDigit(c) || c is '-' or '.' or '_') ||
                !ids.Add(item.Id) || string.IsNullOrWhiteSpace(item.DisplayName) ||
                string.IsNullOrWhiteSpace(item.SourceName) || string.IsNullOrWhiteSpace(item.SectionPath) ||
                item.SourcePages.IsDefaultOrEmpty || item.SourcePages.Any(page => page < 54 || page > 104))
                throw new InvalidDataException("Invalid catalog item identity or source.");

            if (item.NormMinMinutes.HasValue != item.NormMaxMinutes.HasValue ||
                item.NormMinMinutes < 0 || item.NormMaxMinutes < item.NormMinMinutes)
                throw new InvalidDataException("Invalid catalog time range.");

            if (item.Status == CatalogStatus.Calculable &&
                (item.NormMinMinutes is null || string.IsNullOrWhiteSpace(item.Unit) ||
                 string.IsNullOrWhiteSpace(item.BasisText)))
                throw new InvalidDataException("Selectable work requires a rate and a quantity basis.");
            if (item.Status != CatalogStatus.Calculable && string.IsNullOrWhiteSpace(item.Note))
                throw new InvalidDataException("Unavailable work requires a reason.");
        }
        return new(document, Convert.ToHexString(System.Security.Cryptography.SHA256.HashData(bytes)));
    }

    public CatalogItem? Find(string id) => byId.GetValueOrDefault(id);

    public IReadOnlyList<CatalogItem> Search(string query, bool selectableOnly = false)
    {
        static string Normalize(string text) => text.ToLowerInvariant().Replace('ё', 'е');
        var normalized = Normalize(query.Trim());
        var words = normalized.Split((char[]?)null, StringSplitOptions.RemoveEmptyEntries);
        var matches = Items.Where(item => !selectableOnly || item.Status == CatalogStatus.Calculable)
            .Select(item => new
            {
                Item = item,
                Name = Normalize(item.DisplayName),
                Code = Normalize(item.SourceCode),
                Text = Normalize(string.Join(' ', item.SourceCode, item.DisplayName, item.SourceName,
                    item.SectionPath, item.Variant))
            })
            .Where(match => words.All(word => match.Text.Contains(word, StringComparison.Ordinal)))
            .OrderByDescending(match => match.Code == normalized || match.Name == normalized)
            .Select(match => match.Item);
        return matches.ToArray();
    }
}
