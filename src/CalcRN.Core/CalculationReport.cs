using System.Collections.Immutable;
using System.Globalization;

namespace CalcRN.Core;

public sealed record ReportRow(CatalogItem Item, decimal Quantity, MinuteRange Rate, MinuteRange Workload);

public sealed record CalculationReport(CatalogSource Source, string CatalogVersion,
    ImmutableArray<ReportRow> Rows, MinuteRange Total)
{
    public static CalculationReport? Create(WorkCatalog catalog, IReadOnlyList<DraftRow> drafts, out WorkloadError? error)
    {
        var entries = drafts.Select(row => new WorkEntry(row.ItemId, row.Quantity,
            row.ItemId is null && !string.IsNullOrWhiteSpace(row.Query)));
        var result = WorkloadCalculator.Calculate(entries, catalog.SelectableRates);
        error = result.TotalError;
        if (result.TotalMinutes is not { } total) return null;

        var rows = ImmutableArray.CreateBuilder<ReportRow>();
        for (int i = 0; i < drafts.Count; i++)
        {
            if (result.Entries[i].Minutes is not { } minutes) continue;
            var draft = drafts[i];
            var item = catalog.Find(draft.ItemId!)!;
            rows.Add(new(item, decimal.Parse(draft.Quantity.Trim(), CultureInfo.InvariantCulture),
                catalog.SelectableRates[item.Id], minutes));
        }
        return new(catalog.Source, catalog.Version, rows.ToImmutable(), total);
    }
}
