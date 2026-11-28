using CalcRN.Core;

namespace CalcRN.App;

internal static class ReportLayout
{
    public static readonly string[] Headers = ["Наименование выполненных работ", "Единица измерения результата",
        "Количество", "Норматив количества часов", "Количество часов, затраченное на работу"];
    public const string TotalLabel = "Общее количество часов нагрузки";

    public static string SourceLine(CalculationReport report) =>
        $"Приказ № {report.Source.OrderNumber} от {report.Source.Date}, приложение {report.Source.Appendix}. Версия справочника: {report.CatalogVersion}";

    public static IEnumerable<string> Notes(CalculationReport report) =>
        report.Rows.Select(r => r.Item).DistinctBy(item => item.Id).Select(item =>
            string.Join(" · ", new[] { item.SourceCode, item.DisplayName, item.SectionPath, item.Variant,
                item.BasisText, $"{item.SourceValueText} {item.SourceTimeUnit}", item.Note,
                $"стр. {string.Join(", ", item.SourcePages)}" }.Where(s => !string.IsNullOrWhiteSpace(s))));
}
