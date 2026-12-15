using System.Collections.Frozen;
using System.Collections.Immutable;
using System.Text.Json;
using System.Text.Json.Serialization;

namespace CalcRN.Core;

public enum CatalogStatus { Calculable, Pending, Reference, Excluded, Manual }
public enum CatalogRole { Work, Preparation, Standalone }

public sealed record SourceFootnote(string Marker, string Text, int Page);

public sealed record CatalogSource(string OrderNumber, string Date, int Appendix, string SourceSha256)
{
    public ImmutableArray<SourceFootnote> Footnotes { get; init; } = [];
}

public enum TotalOrigin { Explicit, Derived }

public sealed record PreparationComponent(string Name, int Page, string SourceValueText, decimal Minutes);

public sealed record TimeBreakdown(TotalOrigin Origin, decimal TotalMinutes,
    ImmutableArray<PreparationComponent> Components, decimal PreparationFactor = 1m);

public sealed record CatalogItem(
    string Id, string SourceCode, ImmutableArray<int> SourcePages, string SectionPath,
    string SourceName, string DisplayName, string? Variant, string? Unit, string? BasisText,
    string? SourceValueText, string SourceTimeUnit, decimal? NormMinMinutes,
    decimal? NormMaxMinutes, CatalogRole Role, string? GroupId, CatalogStatus Status, string? Note)
{
    public int Appendix { get; init; } = 12;
    [JsonIgnore]
    public bool CanSelect => Status is CatalogStatus.Calculable or CatalogStatus.Manual;
    [JsonIgnore]
    public bool HasRange => NormMinMinutes != NormMaxMinutes;
    public TimeBreakdown? Breakdown { get; init; }
    [JsonIgnore]
    public ImmutableArray<SourceFootnote> Footnotes { get; internal init; } = [];
}

public sealed class WorkCatalog
{
    private sealed record Document(int SchemaVersion, string CatalogVersion, CatalogSource Source, CatalogItem[] Items);
    private static readonly JsonSerializerOptions Options = new()
    {
        PropertyNamingPolicy = JsonNamingPolicy.CamelCase,
        AllowDuplicateProperties = false,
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

        var markers = new HashSet<string>(StringComparer.Ordinal);
        foreach (var footnote in source.Footnotes)
        {
            if (footnote is null || string.IsNullOrWhiteSpace(footnote.Marker) ||
                string.IsNullOrWhiteSpace(footnote.Text) || footnote.Page is < 54 or > 104 ||
                !markers.Add(footnote.Marker))
                throw new InvalidDataException("Invalid or duplicate source footnote.");
        }

        var ids = new HashSet<string>(StringComparer.Ordinal);
        for (var index = 0; index < document.Items.Length; index++)
        {
            var item = document.Items[index];
            if (item is null || string.IsNullOrWhiteSpace(item.Id) ||
                !item.Id.All(c => char.IsAsciiLetterOrDigit(c) || c is '-' or '.' or '_') ||
                !ids.Add(item.Id) || string.IsNullOrWhiteSpace(item.DisplayName) ||
                string.IsNullOrWhiteSpace(item.SourceName) || string.IsNullOrWhiteSpace(item.SectionPath) ||
                item.SourcePages.IsDefaultOrEmpty || item.SourcePages.Any(page => item.Appendix switch
                {
                    10 => page is not (51 or 52),
                    11 => page != 53,
                    12 => page is < 54 or > 104,
                    _ => true
                }))
                throw new InvalidDataException("Invalid catalog item identity or source.");

            if (item.NormMinMinutes.HasValue != item.NormMaxMinutes.HasValue ||
                item.NormMinMinutes < 0 || item.NormMaxMinutes < item.NormMinMinutes)
                throw new InvalidDataException("Invalid catalog time range.");

            if (item.Status == CatalogStatus.Manual &&
                (item.Appendix != 12 || item.SourceCode != "2.1.7" || item.NormMinMinutes.HasValue ||
                 string.IsNullOrWhiteSpace(item.Unit) || string.IsNullOrWhiteSpace(item.BasisText)))
                throw new InvalidDataException("Invalid manual rate.");
            if (item.Status == CatalogStatus.Calculable &&
                (item.NormMinMinutes is null || string.IsNullOrWhiteSpace(item.Unit) ||
                 string.IsNullOrWhiteSpace(item.BasisText)))
                throw new InvalidDataException("Selectable work requires a rate and a quantity basis.");
            if (item.Status != CatalogStatus.Calculable && string.IsNullOrWhiteSpace(item.Note))
                throw new InvalidDataException("Unavailable work requires a reason.");
            if (!source.Footnotes.IsEmpty)
                document.Items[index] = item with { Footnotes = source.Footnotes.Where(f =>
                    item.SectionPath.Contains(f.Marker, StringComparison.Ordinal) ||
                    item.SourceName.Contains(f.Marker, StringComparison.Ordinal)).ToImmutableArray() };
        }
        foreach (var group in document.Items.Where(item => item.GroupId is not null).GroupBy(item => item.GroupId))
        {
            if (group.Any(item => item.Breakdown is not null))
                ValidateBreakdown(group);
        }
        if (document.Items.Any(item => item.Breakdown is not null && string.IsNullOrWhiteSpace(item.GroupId)))
            throw new InvalidDataException("A time breakdown requires a group.");
        return new(document, Convert.ToHexString(System.Security.Cryptography.SHA256.HashData(bytes)));
    }

    private static void ValidateBreakdown(IEnumerable<CatalogItem> group)
    {
        var main = group.Where(item => item.Role == CatalogRole.Work).ToArray();
        if (main.Length != 1 || main[0].Breakdown is not { } source || source.TotalMinutes < 0 ||
            source.Components.IsDefaultOrEmpty || source.Components.Any(component => component is null ||
                string.IsNullOrWhiteSpace(component.Name) || string.IsNullOrWhiteSpace(component.SourceValueText) ||
                component.Minutes < 0))
            throw new InvalidDataException("Invalid source for a time breakdown.");

        decimal preparation = 0;
        foreach (var component in source.Components)
        {
            if (component.Minutes > source.TotalMinutes - preparation)
                throw new InvalidDataException("Preparation exceeds the total.");
            preparation += component.Minutes;
        }
        var factors = new HashSet<decimal>();
        foreach (var item in group)
        {
            if (item.Breakdown is not { } part || part.TotalMinutes != source.TotalMinutes ||
                part.Origin != source.Origin || part.Components.IsDefaultOrEmpty ||
                !part.Components.SequenceEqual(source.Components) || item.SourceCode != main[0].SourceCode ||
                item.SourceValueText != main[0].SourceValueText ||
                (part.Origin == TotalOrigin.Derived) != string.IsNullOrWhiteSpace(item.SourceValueText) ||
                part.Components.Any(component => !item.SourcePages.Contains(component.Page)))
                throw new InvalidDataException("Inconsistent breakdown source.");

            decimal expected;
            if (item.Role == CatalogRole.Work && part.PreparationFactor == 1m)
                expected = source.TotalMinutes - preparation;
            else if (item.Role == CatalogRole.Preparation && part.PreparationFactor is 1m or 1.30m &&
                     factors.Add(part.PreparationFactor))
            {
                if (part.PreparationFactor != 1m && !item.SourceCode.StartsWith("2.4.1.", StringComparison.Ordinal))
                    throw new InvalidDataException("Wastewater adjustment outside water testing.");
                try { expected = checked(preparation * part.PreparationFactor); }
                catch (OverflowException error) { throw new InvalidDataException("Preparation rate overflow.", error); }
            }
            else
                throw new InvalidDataException("Invalid or duplicate breakdown role.");
            if (item.NormMinMinutes != expected || item.NormMaxMinutes != expected)
                throw new InvalidDataException("Breakdown rate does not match its source.");
        }
        if (!factors.Contains(1m))
            throw new InvalidDataException("Missing base preparation rate.");
    }

    internal const string LegacyAirId = "2.1.7-work-point-v110";

    public CatalogItem? Find(string id)
    {
        // Only saved rows from the point-based pilot use this ID. New selections use workplaces.
        if (id == LegacyAirId && byId.GetValueOrDefault("2.1.7-work") is { Status: CatalogStatus.Manual } air)
            return air with
            {
                Id = LegacyAirId, Unit = "1 точка", BasisText = "1 точка",
                DisplayName = air.DisplayName + " (по точкам, версия 1.1.0)",
                Note = "В этом расчёте время по МУ введено на одну точку."
            };
        return byId.GetValueOrDefault(id);
    }

    public IReadOnlyList<CatalogItem> Search(string query, bool selectableOnly = false)
    {
        static string Normalize(string text) => text.ToLowerInvariant().Replace('ё', 'е');
        var normalized = Normalize(query.Trim());
        var words = normalized.Split((char[]?)null, StringSplitOptions.RemoveEmptyEntries);
        int? appendix = null;
        if (words.Length >= 2 && words[0] == "приложение" && words[1] is "10" or "11" or "12")
        {
            appendix = int.Parse(words[1], System.Globalization.CultureInfo.InvariantCulture);
            words = words[2..];
        }
        var matches = Items.Where(item => appendix is null || item.Appendix == appendix)
            .Where(item => !selectableOnly || item.CanSelect)
            .Select(item => new
            {
                Item = item,
                Name = Normalize(item.DisplayName),
                Code = Normalize(item.SourceCode),
                Text = Normalize(string.Join(' ', item.SourceCode, item.DisplayName, item.SourceName,
                    item.SectionPath, item.Variant, $"Приложение {item.Appendix}"))
            })
            .Where(match => words.All(word => match.Text.Contains(word, StringComparison.Ordinal)))
            .OrderByDescending(match => match.Code == normalized || match.Name == normalized)
            .Select(match => match.Item);
        return matches.ToArray();
    }
}
