using BDFleVi.Application.Preprocessing;
using BDFleVi.Domain.Datasets;

namespace BDFleVi.Tests.Preprocessing;

public sealed class NullHandlingStrategyTests
{
    [Fact]
    public async Task Drop_RemovesRecordsThatContainNullValues()
    {
        var strategy = new DropNullHandlingStrategy();

        var result = await strategy.ApplyAsync(SampleRecords(), CancellationToken.None);

        Assert.Equal([1d, 3d], result.Select(record => record.Values["day"]));
    }

    [Fact]
    public async Task FillWithMean_ReplacesNumericNullsWithArithmeticMean()
    {
        var strategy = new FillWithMeanNullHandlingStrategy();

        var result = await strategy.ApplyAsync(SampleRecords(), CancellationToken.None);

        Assert.Equal(20d, result.ElementAt(1).Values["value"]);
    }

    [Fact]
    public async Task FillWithMean_LeavesColumnsWithoutNumericValuesUnchanged()
    {
        var strategy = new FillWithMeanNullHandlingStrategy();

        var result = await strategy.ApplyAsync(
            [
                Record(1, "open"),
                Record(2, null),
                Record(3, "closed")
            ],
            CancellationToken.None);

        Assert.Null(result.ElementAt(1).Values["value"]);
    }

    [Fact]
    public async Task Interpolate_UsesLinearInterpolationBetweenNumericNeighbors()
    {
        var strategy = new InterpolateNullHandlingStrategy();

        var result = await strategy.ApplyAsync(SampleRecords(), CancellationToken.None);

        Assert.Equal(20d, result.ElementAt(1).Values["value"]);
    }

    [Fact]
    public async Task Interpolate_FillsOnlyBoundedNumericGaps()
    {
        var strategy = new InterpolateNullHandlingStrategy();

        var result = await strategy.ApplyAsync(
            [
                Record(1, null),
                Record(2, 20),
                Record(3, null),
                Record(4, 40),
                Record(5, null)
            ],
            CancellationToken.None);

        Assert.Null(result.ElementAt(0).Values["value"]);
        Assert.Equal(30d, result.ElementAt(2).Values["value"]);
        Assert.Null(result.ElementAt(4).Values["value"]);
    }

    [Fact]
    public async Task Interpolate_DoesNotOverwriteNonNumericValues()
    {
        var strategy = new InterpolateNullHandlingStrategy();

        var result = await strategy.ApplyAsync(
            [
                Record(1, 10),
                Record(2, "not-a-number"),
                Record(3, 30)
            ],
            CancellationToken.None);

        Assert.Equal("not-a-number", result.ElementAt(1).Values["value"]);
    }

    private static IReadOnlyCollection<DatasetRecord> SampleRecords()
    {
        return
        [
            Record(1, 10),
            Record(2, null),
            Record(3, 30)
        ];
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
