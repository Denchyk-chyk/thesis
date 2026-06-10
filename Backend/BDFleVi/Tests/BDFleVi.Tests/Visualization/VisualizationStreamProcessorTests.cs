using System.Runtime.CompilerServices;
using BDFleVi.Application.Contracts.Preprocessing;
using BDFleVi.Application.Contracts.Visualization;
using BDFleVi.Application.Visualization;
using BDFleVi.Domain.Datasets;
using BDFleVi.Domain.Preprocessing;

namespace BDFleVi.Tests.Visualization;

public sealed class VisualizationStreamProcessorTests
{
    [Fact]
    public async Task StreamAsync_ReportsMonotonicProgressAcrossRequiredDataPasses()
    {
        var processor = new VisualizationStreamProcessor();
        var records = new[]
        {
            Record(1, 10),
            Record(2, (double?)null),
            Record(3, 30),
            Record(4, 40)
        };
        var options = new PreprocessingOptionsDto(
            NullHandlingMode.FillWithMean,
            NormalizationMode.MinMax,
            BinSize: 1,
            XAxisColumn: "day",
            YAxisColumn: "value",
            Filters: []);

        var events = await ReadAllAsync(processor.StreamAsync(
            "job-1",
            "dataset-1",
            records.Length,
            token => Stream(records, token),
            options,
            CancellationToken.None));

        var progressValues = events
            .Where(streamEvent => streamEvent.ProgressPercent.HasValue)
            .Select(streamEvent => streamEvent.ProgressPercent!.Value)
            .ToArray();
        Assert.Equal(progressValues.OrderBy(value => value), progressValues);
        Assert.Contains(events, streamEvent => streamEvent.Stage == VisualizationJobStages.ComputingMean);
        Assert.Contains(events, streamEvent => streamEvent.Stage == VisualizationJobStages.ComputingNormalizationStats);
        Assert.Contains(events, streamEvent => streamEvent.Stage == VisualizationJobStages.StreamingPoints);
        Assert.DoesNotContain(
            events.TakeWhile(streamEvent => streamEvent.Stage != VisualizationJobStages.StreamingPoints),
            streamEvent => streamEvent.ProgressPercent > 66);
        Assert.Equal(100, events.Last().ProgressPercent);
    }

    [Fact]
    public async Task StreamAsync_AdvancesStreamingProgressBeforeFirstPointForLargeBins()
    {
        var processor = new VisualizationStreamProcessor();
        var records = new[]
        {
            Record(1, 10),
            Record(2, 20),
            Record(3, 30),
            Record(4, 40),
            Record(5, 50)
        };
        var options = new PreprocessingOptionsDto(
            NullHandlingMode.Drop,
            NormalizationMode.None,
            BinSize: 10,
            XAxisColumn: "day",
            YAxisColumn: "value",
            Filters: []);

        var events = await ReadAllAsync(processor.StreamAsync(
            "job-1",
            "dataset-1",
            records.Length,
            token => Stream(records, token),
            options,
            CancellationToken.None));

        var progressBeforeFirstPoint = events
            .TakeWhile(streamEvent => streamEvent.Type != VisualizationStreamEventTypes.Point)
            .Where(streamEvent =>
                streamEvent.Stage == VisualizationJobStages.StreamingPoints &&
                streamEvent.ProgressPercent.HasValue)
            .Select(streamEvent => streamEvent.ProgressPercent!.Value)
            .ToArray();

        Assert.Contains(progressBeforeFirstPoint, progress => progress > 70);
        Assert.Contains(events, streamEvent => streamEvent.Type == VisualizationStreamEventTypes.Point);
        Assert.Equal(100, events.Last().ProgressPercent);
    }

    [Fact]
    public async Task StreamAsync_AggregatesMultipleSeriesWithSelectedMethod()
    {
        var processor = new VisualizationStreamProcessor();
        var records = new[]
        {
            Record(1, ("revenue", 10), ("cost", 4)),
            Record(2, ("revenue", 20), ("cost", 6)),
            Record(3, ("revenue", 30), ("cost", 8)),
            Record(4, ("revenue", 50), ("cost", 10))
        };
        var options = new PreprocessingOptionsDto(
            NullHandlingMode.Drop,
            NormalizationMode.None,
            BinSize: 2,
            XAxisColumn: "day",
            YAxisColumn: "revenue",
            Filters: [])
        {
            AggregationMethod = AggregationMethod.Sum,
            YAxisColumns = ["revenue", "cost"],
            ChartType = "bar"
        };

        var events = await ReadAllAsync(processor.StreamAsync(
            "job-1",
            "dataset-1",
            records.Length,
            token => Stream(records, token),
            options,
            CancellationToken.None));

        var points = events.Where(streamEvent => streamEvent.Type == VisualizationStreamEventTypes.Point).Select(streamEvent => streamEvent.Point!).ToArray();

        Assert.Equal(2, points.Length);
        Assert.Equal(30d, points[0].SeriesValues["revenue"]);
        Assert.Equal(10d, points[0].SeriesValues["cost"]);
        Assert.Equal(80d, points[1].SeriesValues["revenue"]);
        Assert.Equal(18d, points[1].SeriesValues["cost"]);
    }

    [Fact]
    public async Task StreamAsync_GroupsSeriesByCategoryColumn()
    {
        var processor = new VisualizationStreamProcessor();
        var records = new[]
        {
            Record(1, 10, "A"),
            Record(2, 20, "B"),
            Record(3, 30, "A"),
            Record(4, 50, "B")
        };
        var options = new PreprocessingOptionsDto(
            NullHandlingMode.Drop,
            NormalizationMode.None,
            BinSize: 4,
            XAxisColumn: "day",
            YAxisColumn: "value",
            Filters: [])
        {
            CategoryColumn = "category"
        };

        var events = await ReadAllAsync(processor.StreamAsync(
            "job-1",
            "dataset-1",
            records.Length,
            token => Stream(records, token),
            options,
            CancellationToken.None));

        var point = events.Single(streamEvent => streamEvent.Type == VisualizationStreamEventTypes.Point).Point!;

        Assert.Equal(20d, point.SeriesValues["A · value"]);
        Assert.Equal(35d, point.SeriesValues["B · value"]);
    }

    [Theory]
    [InlineData(AggregationMethod.Min, 10)]
    [InlineData(AggregationMethod.Max, 50)]
    [InlineData(AggregationMethod.Count, 4)]
    [InlineData(AggregationMethod.Median, 25)]
    public async Task StreamAsync_AppliesAggregationMethod(AggregationMethod method, double expected)
    {
        var processor = new VisualizationStreamProcessor();
        var records = new[]
        {
            Record(1, 10),
            Record(2, 20),
            Record(3, 30),
            Record(4, 50)
        };
        var options = new PreprocessingOptionsDto(
            NullHandlingMode.Drop,
            NormalizationMode.None,
            BinSize: 4,
            XAxisColumn: "day",
            YAxisColumn: "value",
            Filters: [])
        {
            AggregationMethod = method
        };

        var events = await ReadAllAsync(processor.StreamAsync(
            "job-1",
            "dataset-1",
            records.Length,
            token => Stream(records, token),
            options,
            CancellationToken.None));

        var point = events.Single(streamEvent => streamEvent.Type == VisualizationStreamEventTypes.Point).Point!;

        Assert.Equal(expected, point.SeriesValues["value"]);
    }

    [Fact]
    public async Task StreamAsync_PreservesRawXAxisValueWhenMetricIsNormalized()
    {
        var processor = new VisualizationStreamProcessor();
        var records = new[]
        {
            Record(1, 10),
            Record(2, 20)
        };
        var options = new PreprocessingOptionsDto(
            NullHandlingMode.Drop,
            NormalizationMode.MinMax,
            BinSize: 1,
            XAxisColumn: "value",
            YAxisColumn: "value",
            Filters: []);

        var events = await ReadAllAsync(processor.StreamAsync(
            "job-1",
            "dataset-1",
            records.Length,
            token => Stream(records, token),
            options,
            CancellationToken.None));

        var points = events
            .Where(streamEvent => streamEvent.Type == VisualizationStreamEventTypes.Point)
            .Select(streamEvent => streamEvent.Point!)
            .ToArray();

        Assert.Equal(["10", "20"], points.Select(point => point.X).ToArray());
        Assert.Equal(0d, points[0].SeriesValues["value"]);
        Assert.Equal(1d, points[1].SeriesValues["value"]);
    }

    [Fact]
    public async Task StreamAsync_DefaultStrategyStreamsEveryPointOnce()
    {
        var processor = new VisualizationStreamProcessor();
        var records = Enumerable.Range(1, 11)
            .Select(value => Record(value, value))
            .ToArray();
        var options = new PreprocessingOptionsDto(
            NullHandlingMode.Drop,
            NormalizationMode.None,
            BinSize: 1,
            XAxisColumn: "day",
            YAxisColumn: "value",
            Filters: []);

        var events = await ReadAllAsync(processor.StreamAsync(
            "job-1",
            "dataset-1",
            records.Length,
            token => Stream(records, token),
            options,
            CancellationToken.None));

        var xValues = events
            .Where(streamEvent => streamEvent.Type == VisualizationStreamEventTypes.Point)
            .Select(streamEvent => streamEvent.Point!.X)
            .ToArray();

        Assert.Equal(11, xValues.Length);
        Assert.Equal(Enumerable.Range(1, 11).Select(value => value.ToString()).ToArray(), xValues.OrderBy(value => int.Parse(value)).ToArray());
        Assert.Equal(xValues.Length, xValues.Distinct().Count());
    }

    [Fact]
    public async Task StreamAsync_CanStreamPointsChronologically()
    {
        var processor = new VisualizationStreamProcessor();
        var records = Enumerable.Range(1, 5)
            .Select(value => Record(value, value))
            .ToArray();
        var options = new PreprocessingOptionsDto(
            NullHandlingMode.Drop,
            NormalizationMode.None,
            BinSize: 1,
            XAxisColumn: "day",
            YAxisColumn: "value",
            Filters: [])
        {
            StreamingStrategy = StreamingStrategies.Chronological
        };

        var events = await ReadAllAsync(processor.StreamAsync(
            "job-1",
            "dataset-1",
            records.Length,
            token => Stream(records, token),
            options,
            CancellationToken.None));

        var xValues = events
            .Where(streamEvent => streamEvent.Type == VisualizationStreamEventTypes.Point)
            .Select(streamEvent => streamEvent.Point!.X)
            .ToArray();

        Assert.Equal(["1", "2", "3", "4", "5"], xValues);
    }

    private static async Task<IReadOnlyCollection<VisualizationStreamEventDto>> ReadAllAsync(
        IAsyncEnumerable<VisualizationStreamEventDto> events)
    {
        var result = new List<VisualizationStreamEventDto>();
        await foreach (var streamEvent in events)
        {
            result.Add(streamEvent);
        }

        return result;
    }

    private static async IAsyncEnumerable<DatasetRecord> Stream(
        IReadOnlyCollection<DatasetRecord> records,
        [EnumeratorCancellation] CancellationToken cancellationToken)
    {
        foreach (var record in records)
        {
            cancellationToken.ThrowIfCancellationRequested();
            yield return record;
            await Task.Yield();
        }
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
