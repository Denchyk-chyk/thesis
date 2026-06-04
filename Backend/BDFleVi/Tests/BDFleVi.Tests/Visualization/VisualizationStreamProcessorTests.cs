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
            Record(2, null),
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
}
