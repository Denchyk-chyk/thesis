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

    [Fact]
    public void Map_ReturnsMultipleSeriesUsingConfiguredChartType()
    {
        var mapper = new EChartsPayloadMapper();
        var source = new[] { Record(1, ("revenue", 10), ("cost", 4)), Record(2, ("revenue", 20), ("cost", 6)) };
        var processed = new[] { Record(1, ("revenue", 15), ("cost", 5)), Record(2, ("revenue", 25), ("cost", 7)) };
        var options = new PreprocessingOptionsDto(
            NullHandlingMode.Drop,
            NormalizationMode.None,
            BinSize: 1,
            XAxisColumn: "day",
            YAxisColumn: "revenue",
            Filters: [])
        {
            YAxisColumns = ["revenue", "cost"],
            ChartType = "bar"
        };

        var payload = mapper.Map("dataset-1", source, processed, options);

        Assert.Equal(["1", "2"], payload.XAxis);
        Assert.Equal(["revenue", "cost"], payload.Series.Select(series => series.Name));
        Assert.All(payload.Series, series => Assert.Equal("bar", series.Type));
        Assert.Equal([15d, 25d], payload.Series.Single(series => series.Name == "revenue").Data);
        Assert.Equal([5d, 7d], payload.Series.Single(series => series.Name == "cost").Data);
    }

    [Fact]
    public void Map_UsesLegacyYAxisColumnWhenMultipleSeriesAreNotConfigured()
    {
        var mapper = new EChartsPayloadMapper();
        var source = new[] { Record(1, 10) };
        var processed = new[] { Record(1, 15) };
        var options = new PreprocessingOptionsDto(
            NullHandlingMode.Drop,
            NormalizationMode.None,
            BinSize: 1,
            XAxisColumn: "day",
            YAxisColumn: "value",
            Filters: []);

        var payload = mapper.Map("dataset-1", source, processed, options);

        var series = Assert.Single(payload.Series);
        Assert.Equal("value", series.Name);
        Assert.Equal([15d], series.Data);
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

    private static DatasetRecord Record(double day, params (string Column, double Value)[] values)
    {
        var recordValues = new Dictionary<string, object?>
        {
            ["day"] = day
        };

        foreach (var value in values)
        {
            recordValues[value.Column] = value.Value;
        }

        return new DatasetRecord("dataset-1", recordValues);
    }
}
