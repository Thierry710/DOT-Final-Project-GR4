using System.Globalization;
using TraceLinq.Data;

namespace TraceLinq.Tests;

public class BatchRulesTests
{
    private static readonly DateOnly Today = new(2026, 11, 23);
    private static decimal D(string v) => decimal.Parse(v, CultureInfo.InvariantCulture);

    [Theory]
    [InlineData("0")]
    [InlineData("-5")]
    public void Quantity_must_be_greater_than_zero(string value)
    {
        Assert.Equal("Quantity must be greater than 0.", BatchRules.CheckQuantity(D(value)));
    }

    [Fact]
    public void Quantity_is_required()
    {
        Assert.NotNull(BatchRules.CheckQuantity(null));
    }

    [Fact]
    public void Quantity_rejects_more_than_two_decimals()
    {
        Assert.NotNull(BatchRules.CheckQuantity(1.005m));
    }

    [Theory]
    [InlineData("0.01")]
    [InlineData("100")]
    [InlineData("2500.50")]
    public void Valid_quantities_pass(string value)
    {
        Assert.Null(BatchRules.CheckQuantity(D(value)));
    }

    [Fact]
    public void Harvest_date_cannot_be_in_the_future()
    {
        Assert.Equal("Harvest date cannot be in the future.",
            BatchRules.CheckHarvestDate(Today.AddDays(1), Today));
    }

    [Fact]
    public void Harvest_date_today_or_earlier_is_fine()
    {
        Assert.Null(BatchRules.CheckHarvestDate(Today, Today));
        Assert.Null(BatchRules.CheckHarvestDate(Today.AddDays(-30), Today));
    }

    [Fact]
    public void Harvest_date_is_required()
    {
        Assert.NotNull(BatchRules.CheckHarvestDate(null, Today));
    }

    [Fact]
    public void Unit_must_be_from_the_list()
    {
        Assert.True(BatchRules.IsValidUnit("kg"));
        Assert.False(BatchRules.IsValidUnit("boxes"));
        Assert.False(BatchRules.IsValidUnit(null));
    }

    // ---------- processing ----------

    [Fact]
    public void Processing_dates_must_be_in_a_sensible_order()
    {
        var harvest = Today.AddDays(-10);

        Assert.Null(BatchRules.CheckProcessingStart(harvest, harvest, Today));
        Assert.NotNull(BatchRules.CheckProcessingStart(null, harvest, Today));
        Assert.NotNull(BatchRules.CheckProcessingStart(harvest.AddDays(-1), harvest, Today));
        Assert.NotNull(BatchRules.CheckProcessingStart(Today.AddDays(1), harvest, Today));

        Assert.Null(BatchRules.CheckProcessingEnd(null, harvest, Today));
        Assert.Null(BatchRules.CheckProcessingEnd(harvest.AddDays(5), harvest.AddDays(1), Today));
        Assert.NotNull(BatchRules.CheckProcessingEnd(harvest.AddDays(1), harvest.AddDays(2), Today));
        Assert.NotNull(BatchRules.CheckProcessingEnd(Today.AddDays(1), harvest, Today));
    }

    [Theory]
    [InlineData(null, false)]
    [InlineData("0", false)]
    [InlineData("-1", false)]
    [InlineData("1.005", false)]
    [InlineData("1000000001", false)]
    [InlineData("0.01", true)]
    [InlineData("480.25", true)]
    public void Output_weight_rules(string? value, bool valid)
    {
        decimal? weight = value is null ? null : D(value);
        Assert.Equal(valid, BatchRules.CheckOutputWeight(weight) is null);
    }

    [Theory]
    [InlineData(null, false)]
    [InlineData("-0.5", false)]
    [InlineData("100.01", false)]
    [InlineData("11.555", false)]
    [InlineData("0", true)]
    [InlineData("11.5", true)]
    [InlineData("100", true)]
    public void Moisture_reading_must_be_a_real_percentage(string? value, bool valid)
    {
        decimal? moisture = value is null ? null : D(value);
        Assert.Equal(valid, BatchRules.CheckMoistureReading(moisture) is null);
    }

    [Theory]
    [InlineData("8.99", false)]
    [InlineData("9.00", true)]
    [InlineData("11.5", true)]
    [InlineData("12.50", true)]
    [InlineData("12.51", false)]
    public void Moisture_in_range_is_inclusive_at_both_ends(string value, bool expected)
    {
        Assert.Equal(expected, BatchRules.IsMoistureInRange(D(value)));
    }
}
