using BDFleVi.Application.Contracts.Preprocessing;
using BDFleVi.Application.Visualization;
using BDFleVi.Domain.Datasets;
using BDFleVi.Domain.Preprocessing;

namespace BDFleVi.Tests.Visualization;

public sealed class EChartsPayloadMapperTests
{
    [Fact]
    public void Map_ReturnsEChartsReadyAxisSeriesAndMetadata()
    {
        var mapper = new EChartsPayloadMapper();
        var source = new[] { Record(1, 10), Record(2, 20), Record(3, 30) };
        var processed = new[] { Record(1, 15), Record(3, 30) };
        var options = new PreprocessingOptionsDto(
            NullHandlingMode.Drop,
            NormalizationMode.None,
            BinSize: 2,
            XAxisColumn: "day",
            YAxisColumn: "value",
            Filters: []);

        var payload = mapper.Map("dataset-1", source, processed, options);

        Assert.Equal("dataset-1", payload.DatasetId);
        Assert.Equal(["1", "3"], payload.XAxis);
        Assert.Single(payload.Series);
        Assert.Equal("value", payload.Series.First().Name);
        Assert.Equal("line", payload.Series.First().Type);
        Assert.Equal([15d, 30d], payload.Series.First().Data);
        Assert.Equal(3, payload.Metadata.SourceRecordCount);
        Assert.Equal(2, payload.Metadata.RenderedPointCount);
    }

    private static DatasetRecord Record(double day, double value)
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
