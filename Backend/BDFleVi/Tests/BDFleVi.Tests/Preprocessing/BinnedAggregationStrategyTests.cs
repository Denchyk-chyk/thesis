using BDFleVi.Application.Preprocessing;
using BDFleVi.Domain.Datasets;

namespace BDFleVi.Tests.Preprocessing;

public sealed class BinnedAggregationStrategyTests
{
    [Fact]
    public async Task AggregateAsync_AveragesNumericYValuesInsideFixedSizeBins()
    {
        var strategy = new BinnedAggregationStrategy();

        var result = await strategy.AggregateAsync(Records(10, 20, 30, 50), "day", "value", 2, CancellationToken.None);

        Assert.Equal(["1", "3"], result.Select(record => record.Values["day"]?.ToString()));
        Assert.Equal([15d, 40d], result.Select(record => record.Values["value"]));
    }

    [Fact]
    public async Task AggregateAsync_ClampsBinSizeToOne()
    {
        var strategy = new BinnedAggregationStrategy();

        var result = await strategy.AggregateAsync(Records(10, 20), "day", "value", 0, CancellationToken.None);

        Assert.Equal([10d, 20d], result.Select(record => record.Values["value"]));
    }

    [Fact]
    public async Task AggregateAsync_ReturnsNullWhenBinHasNoNumericYValues()
    {
        var strategy = new BinnedAggregationStrategy();

        var result = await strategy.AggregateAsync(
            [
                Record(1, "bad"),
                Record(2, null)
            ],
            "day",
            "value",
            2,
            CancellationToken.None);

        Assert.Null(result.Single().Values["value"]);
    }

    [Fact]
    public async Task AggregateAsync_UsesFallbackXAxisWhenFirstRecordHasNoXAxisValue()
    {
        var strategy = new BinnedAggregationStrategy();

        var result = await strategy.AggregateAsync(
            [
                new DatasetRecord(
                    "dataset-1",
                    new Dictionary<string, object?> { ["value"] = 10d })
            ],
            "day",
            "value",
            10,
            CancellationToken.None);

        Assert.Equal("Bin 1", result.Single().Values["day"]);
    }

    private static IReadOnlyCollection<DatasetRecord> Records(params double[] values)
    {
        return values.Select((value, index) => Record(index + 1, value)).ToArray();
    }

    private static DatasetRecord Record(double day, object? value)
    {
        return new DatasetRecord(
            "dataset-1",
            new Dictionary<string, object?>
            {
                ["day"] = day,
                ["value"] = value
            });
    }
}
