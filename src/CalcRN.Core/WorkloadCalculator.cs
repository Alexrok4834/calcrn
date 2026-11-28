using System.Globalization;

namespace CalcRN.Core;

public readonly record struct MinuteRange
{
    public MinuteRange(decimal minimum, decimal maximum)
    {
        ArgumentOutOfRangeException.ThrowIfNegative(minimum);
        ArgumentOutOfRangeException.ThrowIfLessThan(maximum, minimum);
        Minimum = minimum;
        Maximum = maximum;
    }

    public decimal Minimum { get; }
    public decimal Maximum { get; }

    public static decimal RoundedHours(decimal minutes) => decimal.Round(minutes / 60m, 4, MidpointRounding.AwayFromZero);

    public string FormatHours()
    {
        static string Hours(decimal minutes) =>
            RoundedHours(minutes)
                .ToString("0.####", CultureInfo.GetCultureInfo("ru-RU"));

        return Minimum == Maximum ? Hours(Minimum) : $"{Hours(Minimum)}–{Hours(Maximum)}";
    }
}

public sealed record WorkEntry(string? ItemId, string? QuantityText, bool HasUnconfirmedSelection = false);

public enum WorkloadError
{
    MissingItem,
    UnavailableItem,
    MissingQuantity,
    InvalidQuantity,
    Overflow
}

public sealed record EntryResult(MinuteRange? Minutes, WorkloadError? Error);

public sealed record WorkloadResult(
    IReadOnlyList<EntryResult> Entries, MinuteRange? TotalMinutes, WorkloadError? TotalError);

public static class WorkloadCalculator
{
    public static WorkloadResult Calculate(
        IEnumerable<WorkEntry> entries, IReadOnlyDictionary<string, MinuteRange> selectableRates)
    {
        var results = new List<EntryResult>();
        MinuteRange total = default;
        WorkloadError? error = null;
        foreach (var entry in entries)
        {
            var result = Evaluate(entry, selectableRates);
            results.Add(result);
            error ??= result.Error;
            if (error is null && result.Minutes is { } minutes)
            {
                try
                {
                    total = new(total.Minimum + minutes.Minimum, total.Maximum + minutes.Maximum);
                }
                catch (OverflowException)
                {
                    error = WorkloadError.Overflow;
                }
            }
        }
        return new(results.AsReadOnly(), error is null ? total : null, error);
    }

    private static EntryResult Evaluate(WorkEntry entry, IReadOnlyDictionary<string, MinuteRange> rates)
    {
        if (entry.HasUnconfirmedSelection) return new(null, WorkloadError.MissingItem);
        var quantityText = entry.QuantityText?.Trim();
        if (string.IsNullOrEmpty(entry.ItemId))
            return new(null, string.IsNullOrEmpty(quantityText) ? null : WorkloadError.MissingItem);
        if (!rates.TryGetValue(entry.ItemId, out var rate))
            return new(null, WorkloadError.UnavailableItem);
        if (string.IsNullOrEmpty(quantityText))
            return new(null, WorkloadError.MissingQuantity);
        if (!quantityText.All(char.IsAsciiDigit))
            return new(null, WorkloadError.InvalidQuantity);
        if (!decimal.TryParse(quantityText, NumberStyles.None, CultureInfo.InvariantCulture, out var quantity))
            return new(null, WorkloadError.Overflow);

        try
        {
            return new(new MinuteRange(rate.Minimum * quantity, rate.Maximum * quantity), null);
        }
        catch (OverflowException)
        {
            return new(null, WorkloadError.Overflow);
        }
    }
}
