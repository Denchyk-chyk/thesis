using BDFleVi.Application.Preprocessing;
using BDFleVi.Domain.Datasets;

namespace BDFleVi.Tests.Preprocessing;

public sealed class NormalizationStrategyTests
{
    [Fact]
    public async Task MinMaxNormalization_MapsValuesToZeroOneRange()
    {
        var strategy = new MinMaxNormalizationStrategy();

        var result = await strategy.ApplyAsync(Records(10, 20, 30), ["value"], CancellationToken.None);

        Assert.Equal(0d, result.ElementAt(0).Values["value"]);
        Assert.Equal(0.5d, result.ElementAt(1).Values["value"]);
        Assert.Equal(1d, result.ElementAt(2).Values["value"]);
    }

    [Fact]
    public async Task MinMaxNormalization_MapsConstantNumericColumnToZero()
    {
        var strategy = new MinMaxNormalizationStrategy();

        var result = await strategy.ApplyAsync(Records(7, 7, 7), ["value"], CancellationToken.None);

        Assert.All(result, record => Assert.Equal(0d, record.Values["value"]));
    }

    [Fact]
    public async Task MinMaxNormalization_LeavesNonNumericValuesUnchanged()
    {
        var strategy = new MinMaxNormalizationStrategy();

        var result = await strategy.ApplyAsync(
            [
                Record(1, 10),
                Record(2, "not-a-number"),
                Record(3, 30)
            ],
            ["value"],
            CancellationToken.None);

        Assert.Equal("not-a-number", result.ElementAt(1).Values["value"]);
    }

    [Fact]
    public async Task ZScoreNormalization_UsesPopulationStandardDeviation()
    {
        var strategy = new ZScoreNormalizationStrategy();

        var result = await strategy.ApplyAsync(Records(10, 20, 30), ["value"], CancellationToken.None);

        Assert.Equal(-1.224744871391589, (double)result.ElementAt(0).Values["value"]!, precision: 12);
        Assert.Equal(0d, (double)result.ElementAt(1).Values["value"]!, precision: 12);
        Assert.Equal(1.224744871391589, (double)result.ElementAt(2).Values["value"]!, precision: 12);
    }

    [Fact]
    public async Task ZScoreNormalization_MapsZeroVarianceColumnToZero()
    {
        var strategy = new ZScoreNormalizationStrategy();

        var result = await strategy.ApplyAsync(Records(5, 5, 5), ["value"], CancellationToken.None);

        Assert.All(result, record => Assert.Equal(0d, record.Values["value"]));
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
