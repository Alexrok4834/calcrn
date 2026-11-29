using CalcRN.Core;

namespace CalcRN.Tests;

[TestClass]
public class WorkloadCalculatorTests
{
    private static readonly Dictionary<string, MinuteRange> Rates = new()
    {
        ["analysis"] = new(140, 140), ["preparation"] = new(60, 60),
        ["range"] = new(90, 125), ["minute"] = new(1, 1)
    };

    [TestMethod]
    public void IndependentQuantitiesProduceNineHours()
    {
        var result = WorkloadCalculator.Calculate([new("analysis", "3"), new("preparation", "2")], Rates);
        Assert.AreEqual(new MinuteRange(540, 540), result.TotalMinutes);
        Assert.AreEqual("9", result.TotalMinutes?.FormatHours());
    }

    [TestMethod]
    public void RangeKeepsBothBoundsAndFormatsRussianHours()
    {
        var result = WorkloadCalculator.Calculate([new("range", "2")], Rates);
        Assert.AreEqual(new MinuteRange(180, 250), result.TotalMinutes);
        Assert.AreEqual("3–4,1667", result.TotalMinutes?.FormatHours());
        Assert.AreEqual("0,0001", new MinuteRange(0.003m, 0.003m).FormatHours());
    }

    [TestMethod]
    public void RoundsOnlyAfterSummingMinutes()
    {
        var rows = Enumerable.Repeat(new WorkEntry("minute", "1"), 60);
        Assert.AreEqual("1", WorkloadCalculator.Calculate(rows, Rates).TotalMinutes!.Value.FormatHours());
    }

    [TestMethod]
    public void BlankAndZeroAreValidAndRemainDistinct()
    {
        var result = WorkloadCalculator.Calculate([new(null, ""), new("range", "0")], Rates);
        Assert.IsNull(result.Entries[0].Minutes);
        Assert.AreEqual(default(MinuteRange), result.Entries[1].Minutes);
        Assert.AreEqual(default(MinuteRange), result.TotalMinutes);
    }

    [TestMethod]
    [DataRow(null, "1", WorkloadError.MissingItem)]
    [DataRow("missing", "1", WorkloadError.UnavailableItem)]
    [DataRow("range", "", WorkloadError.MissingQuantity)]
    [DataRow("range", "-1", WorkloadError.InvalidQuantity)]
    [DataRow("range", "1,5", WorkloadError.InvalidQuantity)]
    [DataRow("range", "1.0", WorkloadError.InvalidQuantity)]
    [DataRow("range", "abc", WorkloadError.InvalidQuantity)]
    [DataRow("range", "79228162514264337593543950336", WorkloadError.Overflow)]
    [DataRow("range", "79228162514264337593543950335", WorkloadError.Overflow)]
    public void InvalidRowSuppressesTotalButPreservesOtherRows(string? id, string text, WorkloadError expected)
    {
        var result = WorkloadCalculator.Calculate([new(id, text), new("minute", "1")], Rates);
        Assert.IsNull(result.TotalMinutes);
        Assert.AreEqual(expected, result.Entries[0].Error);
        Assert.AreEqual(new MinuteRange(1, 1), result.Entries[1].Minutes);
    }

    [TestMethod]
    public void UnconfirmedSearchPreventsAnEmptyTotal()
    {
        var result = WorkloadCalculator.Calculate([new(null, "", HasUnconfirmedSelection: true)], Rates);
        Assert.IsNull(result.TotalMinutes);
        Assert.AreEqual(WorkloadError.MissingItem, result.Entries[0].Error);
    }

    [TestMethod]
    public void TotalOverflowDoesNotInvalidateIndividualRows()
    {
        var result = WorkloadCalculator.Calculate(
            [new("minute", "79228162514264337593543950335"), new("minute", "1")], Rates);
        Assert.IsNull(result.TotalMinutes);
        Assert.AreEqual(WorkloadError.Overflow, result.TotalError);
        Assert.IsTrue(result.Entries.All(row => row.Error is null));
    }

    [TestMethod]
    public void UnrepresentableFractionalMinutesSuppressTheRowOrTotal()
    {
        var rates = new Dictionary<string, MinuteRange> { ["half"] = new(0.5m, 0.5m), ["minute"] = new(1, 1) };
        var exact = WorkloadCalculator.Calculate([new("half", "79228162514264337593543950334")], rates);
        Assert.AreEqual(new MinuteRange(39614081257132168796771975167m, 39614081257132168796771975167m), exact.TotalMinutes);
        rates["mixed"] = new(0.5m, 1.5m);
        var product = WorkloadCalculator.Calculate([new("mixed", "10000000000000000000000000001")], rates);
        Assert.AreEqual(WorkloadError.Overflow, product.Entries.Single().Error);
        Assert.IsNull(product.TotalMinutes);

        var sum = WorkloadCalculator.Calculate([new("minute", "10000000000000000000000000000"), new("half", "1")], rates);
        Assert.IsTrue(sum.Entries.All(row => row.Error is null));
        Assert.AreEqual(WorkloadError.Overflow, sum.TotalError);
        Assert.IsNull(sum.TotalMinutes);
    }

    [TestMethod]
    public void InvalidBoundsAreRejected()
    {
        Assert.ThrowsExactly<ArgumentOutOfRangeException>(() => new MinuteRange(-1, 0));
        Assert.ThrowsExactly<ArgumentOutOfRangeException>(() => new MinuteRange(2, 1));
    }
}
