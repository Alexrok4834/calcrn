using System.Globalization;
using CalcRN.Core;

namespace CalcRN.App;

internal static class ReportLayout
{
    public static readonly string[] Headers = ["Наименование выполненных работ", "Единица измерения результата",
        "Количество", "Норматив количества часов", "Количество часов, затраченное на работу"];
    public const string TotalLabel = "Общее количество часов нагрузки";

    public static string SourceLine(CalculationReport report)
    {
        var numbers = report.Rows.Select(row => row.Item.Appendix).Distinct().Order().ToArray();
        var label = numbers.Length switch
        {
            0 => $"приложение {report.Source.Appendix}",
            1 => $"приложение {numbers[0]}",
            _ => $"приложения {string.Join(", ", numbers)}"
        };
        return $"Приказ № {report.Source.OrderNumber} от {report.Source.Date}, {label}. Версия справочника: {report.CatalogVersion}";
    }

    internal static string? BreakdownDetails(CatalogItem item)
    {
        if (item.Breakdown is not { } breakdown) return null;
        var culture = CultureInfo.GetCultureInfo("ru-RU");
        var origin = breakdown.Origin == TotalOrigin.Derived ? "Общий норматив по сумме стадий" : "Общий норматив по приказу";
        var components = breakdown.Components.Select(c => $"{c.Name} ({c.Minutes.ToString(culture)} мин, стр. {c.Page})");
        var adjustment = breakdown.PreparationFactor == 1m ? "" : " Для сточных вод применяется коэффициент 1,3.";
        return $"{origin}: {breakdown.TotalMinutes.ToString(culture)} мин. Пробоподготовка: {string.Join(", ", components)}.{adjustment}";
    }

    internal static string FootnoteText(SourceFootnote note) =>
        $"{note.Marker} {note.Text} (стр. {note.Page})";

    public static IEnumerable<string> Notes(CalculationReport report)
    {
        foreach (var item in report.Rows.Select(r => r.Item).DistinctBy(item => item.Id))
            yield return string.Join(" · ", new[] { item.SourceCode, item.DisplayName, item.SectionPath, item.Variant,
                item.BasisText, $"{item.SourceValueText} {item.SourceTimeUnit}", BreakdownDetails(item), item.Note,
                $"стр. {string.Join(", ", item.SourcePages)}" }.Where(s => !string.IsNullOrWhiteSpace(s)));
        foreach (var note in report.Rows.SelectMany(r => r.Item.Footnotes).Distinct())
            yield return FootnoteText(note);
    }
}
