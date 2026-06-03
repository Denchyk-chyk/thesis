using BDFleVi.Application.Contracts.Preprocessing;
using BDFleVi.Application.Preprocessing;
using BDFleVi.Domain.Datasets;
using BDFleVi.Domain.Preprocessing;

namespace BDFleVi.Tests.Preprocessing;

public sealed class PreprocessingPipelineTests
{
    [Fact]
    public async Task Pipeline_FiltersFillsMeanAndAggregatesIntoBins()
    {
        var pipeline = CreatePipeline();
        var options = new PreprocessingOptionsDto(
            NullHandlingMode.FillWithMean,
            NormalizationMode.None,
            BinSize: 2,
            XAxisColumn: "day",
            YAxisColumn: "value",
            Filters: [new FilterRuleDto("category", "eq", "A")]);

        var result = await pipeline.ProcessAsync(SampleRecords(), options, CancellationToken.None);

        Assert.Equal(2, result.Count);
        Assert.Equal(["1", "3"], result.Select(record => record.Values["day"]?.ToString()));
        Assert.Equal([15d, 40d], result.Select(record => record.Values["value"]));
    }

    [Fact]
    public async Task MinMaxNormalization_ProducesStableZeroToOneRange()
    {
        var strategy = new MinMaxNormalizationStrategy();

        var result = await strategy.ApplyAsync(NormalizationRecords(), ["value"], CancellationToken.None);

        Assert.Equal(0d, result.ElementAt(0).Values["value"]);
        Assert.Equal(0.5d, result.ElementAt(1).Values["value"]);
        Assert.Equal(1d, result.ElementAt(2).Values["value"]);
    }

    [Fact]
    public async Task ZScoreNormalization_ProducesExpectedCenteredValues()
    {
        var strategy = new ZScoreNormalizationStrategy();

        var result = await strategy.ApplyAsync(NormalizationRecords(), ["value"], CancellationToken.None);

        Assert.Equal(-1.224744871391589, (double)result.ElementAt(0).Values["value"]!, precision: 12);
        Assert.Equal(0d, (double)result.ElementAt(1).Values["value"]!, precision: 12);
        Assert.Equal(1.224744871391589, (double)result.ElementAt(2).Values["value"]!, precision: 12);
    }

    private static PreprocessingPipeline CreatePipeline()
    {
        return new PreprocessingPipeline(
            new FilteringService(),
            [
                new DropNullHandlingStrategy(),
                new FillWithMeanNullHandlingStrategy(),
                new InterpolateNullHandlingStrategy()
            ],
            [
                new NoNormalizationStrategy(),
                new MinMaxNormalizationStrategy(),
                new ZScoreNormalizationStrategy()
            ],
            new BinnedAggregationStrategy());
    }

    private static IReadOnlyCollection<DatasetRecord> SampleRecords()
    {
        return
        [
            Record(1, 10, "A"),
            Record(2, 20, "A"),
            Record(3, 30, "A"),
            Record(4, 50, "A"),
            Record(5, 70, "B")
        ];
    }

    private static IReadOnlyCollection<DatasetRecord> NormalizationRecords()
    {
        return
        [
            Record(1, 10, "A"),
            Record(2, 20, "A"),
            Record(3, 30, "A")
        ];
    }

    private static DatasetRecord Record(double day, double value, string category)
    {
        return new DatasetRecord(
            "dataset-1",
            new Dictionary<string, object?>
            {
                ["day"] = day,
                ["value"] = value,
                ["category"] = category
            });
    }
}
