using System.ComponentModel;
using System.Globalization;
using CalcRN.Core;

namespace CalcRN.App;

public sealed record CatalogDisplay(CatalogItem Item)
{
    public string Context => string.Join(" · ", new[] { Item.SourceCode, Item.SectionPath, Item.Variant }
        .Where(value => !string.IsNullOrWhiteSpace(value)));
    public string Unit => Item.Unit ?? "Не указана";
    public MinuteRange? Minutes => Item.NormMinMinutes is decimal min && Item.NormMaxMinutes is decimal max
        ? new MinuteRange(min, max) : null;
    public string Hours => Minutes?.FormatHours() ?? (Item.Status == CatalogStatus.Manual ? "По МУ" : "—");
    internal static string ExactMinutes(MinuteRange range)
    {
        var culture = CultureInfo.GetCultureInfo("ru-RU");
        var min = range.Minimum.ToString(culture);
        return range.Minimum == range.Maximum ? $"{min} мин" : $"{min}–{range.Maximum.ToString(culture)} мин";
    }

    public string Details => string.Join(Environment.NewLine, new[]
    {
        Context, Item.Status switch
        {
            CatalogStatus.Reference => "Справочная позиция",
            CatalogStatus.Excluded => "Исключено из расчёта",
            CatalogStatus.Pending when Minutes.HasValue && string.IsNullOrWhiteSpace(Item.BasisText) =>
                "Для расчёта нужно определить, что вводить как одну единицу количества.",
            CatalogStatus.Pending when Minutes is null && Item.SourceCode.StartsWith("2.6.3.", StringComparison.Ordinal) =>
                "Время указано по этапам. Общая норма за весь опыт не рассчитана.",
            CatalogStatus.Pending when Minutes is null && string.IsNullOrWhiteSpace(Item.SourceValueText) =>
                "В приказе не указано время на работу целиком.",
            CatalogStatus.Pending => "Условия расчёта требуют уточнения.",
            _ => null
        }, $"Приложение {Item.Appendix}, стр. {string.Join(", ", Item.SourcePages)}",
        $"База количества: {Item.BasisText ?? "не указана"}",
        $"Исходное время: {Item.SourceValueText ?? "не указано"} {Item.SourceTimeUnit}",
        Minutes is { } rate ? ExactMinutes(rate) : null, ReportLayout.BreakdownDetails(Item), Item.Note
    }.Where(value => !string.IsNullOrWhiteSpace(value)).Concat(Item.Footnotes.Select(ReportLayout.FootnoteText)));
}

public sealed class CalculationRow(Action recalculate, CatalogDisplay? selection = null, string initialQuery = "", string initialQuantity = "",
    RateChoice initialChoice = RateChoice.Range, string initialHours = "") : INotifyPropertyChanged
{
    public event PropertyChangedEventHandler? PropertyChanged;
    public CatalogDisplay? Selected { get; private set; } = selection;
    public string Query { get; private set; } = initialQuery;
    public bool HasRange => Selected?.Item.HasRange == true;
    public bool IsManual => Selected?.Item.Status == CatalogStatus.Manual;
    public bool ShowInput => IsManual || Choice == RateChoice.Custom;
    private RateChoice choice = initialChoice;
    public int ChoiceIndex { get => (int)Choice; set => Choice = (RateChoice)value; }
    public RateChoice Choice
    {
        get => choice;
        set
        {
            if (choice == value || !HasRange || !Enum.IsDefined(value)) return;
            choice = value;
            PropertyChanged?.Invoke(this, new(nameof(ShowInput)));
            recalculate();
        }
    }

    private string customHours = initialHours;
    public string CustomHours
    {
        get => customHours;
        set
        {
            if (customHours == value) return;
            customHours = value;
            recalculate();
        }
    }

    private string quantity = initialQuantity;
    public string Quantity
    {
        get => quantity;
        set
        {
            if (value == quantity) return;
            quantity = value;
            recalculate();
        }
    }

    public void Edit(string query, CatalogDisplay? selected, RateChoice mode = RateChoice.Range, string hours = "")
    {
        if (selected?.Item.Id != Selected?.Item.Id)
        {
            choice = mode;
            customHours = hours;
        }
        Query = query;
        Selected = selected;
        PropertyChanged?.Invoke(this, new(null));
        recalculate();
    }

    public string Hours { get; private set; } = "";
    public string? ResultDetails { get; private set; }
    public void SetResult(EntryResult result)
    {
        Hours = result.Minutes?.FormatHours() ?? ErrorText(result.Error);
        ResultDetails = result.Minutes is { } range
            ? CatalogDisplay.ExactMinutes(range) : null;
        PropertyChanged?.Invoke(this, new(nameof(Hours)));
        PropertyChanged?.Invoke(this, new(nameof(ResultDetails)));
    }

    public static string ErrorText(WorkloadError? error) => error switch
    {
        WorkloadError.MissingItem or WorkloadError.UnavailableItem => "Выберите работу из списка",
        WorkloadError.MissingQuantity => "Введите количество",
        WorkloadError.InvalidQuantity => "Требуется целое неотрицательное число",
        WorkloadError.InvalidRate => "Введите часы в пределах норматива",
        WorkloadError.Overflow => "Значение слишком велико",
        _ => ""
    };
}
