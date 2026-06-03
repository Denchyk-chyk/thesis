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
    public async Task Interpolate_CarriesForwardLastKnownValue()
    {
        var strategy = new InterpolateNullHandlingStrategy();

        var result = await strategy.ApplyAsync(SampleRecords(), CancellationToken.None);

        Assert.Equal(10d, result.ElementAt(1).Values["value"]);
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

    private static DatasetRecord Record(double day, double? value)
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
