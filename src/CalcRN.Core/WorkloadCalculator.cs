using System.Globalization;
using System.Numerics;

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

public enum RateChoice { Range, Minimum, Maximum, Custom }

public sealed record WorkEntry(string? ItemId, string? QuantityText, bool HasUnconfirmedSelection = false,
    RateChoice Choice = RateChoice.Range, string CustomHours = "");

public enum WorkloadError
{
    MissingItem,
    UnavailableItem,
    MissingQuantity,
    InvalidQuantity,
    InvalidRate,
    Overflow
}

public sealed record EntryResult(MinuteRange? Minutes, WorkloadError? Error, MinuteRange? Rate = null);

public sealed record WorkloadResult(
    IReadOnlyList<EntryResult> Entries, MinuteRange? TotalMinutes, WorkloadError? TotalError);

public static class WorkloadCalculator
{
    public static WorkloadResult Calculate(IEnumerable<DraftRow> drafts, WorkCatalog catalog)
    {
        var entries = drafts.Select(row => new WorkEntry(row.ItemId, row.Quantity,
            row.ItemId is null && !string.IsNullOrWhiteSpace(row.Query), row.Choice, row.CustomHours));
        return Calculate(entries, catalog.SelectableRates, catalog);
    }

    public static WorkloadResult Calculate(
        IEnumerable<WorkEntry> entries, IReadOnlyDictionary<string, MinuteRange> selectableRates, WorkCatalog? catalog = null)
    {
        var results = new List<EntryResult>();
        MinuteRange total = default;
        WorkloadError? error = null;
        foreach (var entry in entries)
        {
            var result = Evaluate(entry, selectableRates, catalog);
            results.Add(result);
            error ??= result.Error;
            if (error is null && result.Minutes is { } minutes)
            {
                try
                {
                    total = new(AddMinutes(total.Minimum, minutes.Minimum), AddMinutes(total.Maximum, minutes.Maximum));
                }
                catch (OverflowException)
                {
                    error = WorkloadError.Overflow;
                }
            }
        }
        return new(results.AsReadOnly(), error is null ? total : null, error);
    }

    private static EntryResult Evaluate(WorkEntry entry, IReadOnlyDictionary<string, MinuteRange> rates, WorkCatalog? catalog)
    {
        if (entry.HasUnconfirmedSelection) return new(null, WorkloadError.MissingItem);
        var quantityText = entry.QuantityText?.Trim();
        if (string.IsNullOrEmpty(entry.ItemId))
            return new(null, string.IsNullOrEmpty(quantityText) ? null : WorkloadError.MissingItem);
        var manual = catalog?.Find(entry.ItemId)?.Status == CatalogStatus.Manual;
        if (!rates.TryGetValue(entry.ItemId, out var rate) && !manual)
            return new(null, WorkloadError.UnavailableItem);
        if (manual || entry.Choice == RateChoice.Custom)
        {
            var text = entry.CustomHours.Trim().Replace(',', '.');
            if (!decimal.TryParse(text, NumberStyles.AllowDecimalPoint, CultureInfo.InvariantCulture, out var hours)
                || hours <= 0 || hours > decimal.MaxValue / 60m || hours.Scale > 12)
                return new(null, WorkloadError.InvalidRate);
            var minutes = hours * 60m;
            if (!manual && (rate.Minimum == rate.Maximum || minutes < rate.Minimum || minutes > rate.Maximum))
                return new(null, WorkloadError.InvalidRate);
            rate = new(minutes, minutes);
        }
        else if (entry.Choice == RateChoice.Minimum) rate = new(rate.Minimum, rate.Minimum);
        else if (entry.Choice == RateChoice.Maximum) rate = new(rate.Maximum, rate.Maximum);
        if (string.IsNullOrEmpty(quantityText))
            return new(null, WorkloadError.MissingQuantity);
        if (!quantityText.All(char.IsAsciiDigit))
            return new(null, WorkloadError.InvalidQuantity);
        if (!decimal.TryParse(quantityText, NumberStyles.None, CultureInfo.InvariantCulture, out var quantity))
            return new(null, WorkloadError.Overflow);

        try
        {
            return new(new MinuteRange(MultiplyMinutes(rate.Minimum, quantity), MultiplyMinutes(rate.Maximum, quantity)), null, rate);
        }
        catch (OverflowException)
        {
            return new(null, WorkloadError.Overflow);
        }
    }

    private static decimal MultiplyMinutes(decimal rate, decimal quantity)
    {
        var result = rate * quantity;
        if (result.Scale < rate.Scale && ScaledInteger(result, rate.Scale) != ScaledInteger(rate, rate.Scale) * (BigInteger)quantity)
            throw new OverflowException();
        return result;
    }

    private static decimal AddMinutes(decimal left, decimal right)
    {
        var result = left + right;
        var scale = Math.Max(left.Scale, right.Scale);
        if (result.Scale < scale && ScaledInteger(result, scale) != ScaledInteger(left, scale) + ScaledInteger(right, scale))
            throw new OverflowException();
        return result;
    }

    // A reduced decimal scale can discard either trailing zeros or significant digits.
    // Compare the nonnegative minute values as integers at their original precision.
    private static BigInteger ScaledInteger(decimal value, byte scale)
    {
        Span<int> words = stackalloc int[4];
        decimal.GetBits(value, words);
        var coefficient = ((BigInteger)(uint)words[2] << 64) + ((BigInteger)(uint)words[1] << 32) + (uint)words[0];
        return coefficient * BigInteger.Pow(10, scale - value.Scale);
    }
}
