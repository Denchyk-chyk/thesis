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
