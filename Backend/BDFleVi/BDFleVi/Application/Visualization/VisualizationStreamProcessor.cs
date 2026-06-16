using System.Runtime.CompilerServices;
using BDFleVi.Application.Abstractions.Visualization;
using BDFleVi.Application.Contracts.Preprocessing;
using BDFleVi.Application.Contracts.Visualization;
using BDFleVi.Application.Preprocessing;
using BDFleVi.Domain.Datasets;
using BDFleVi.Domain.Preprocessing;

namespace BDFleVi.Application.Visualization;

public sealed class VisualizationStreamProcessor : IVisualizationStreamProcessor
{
    public async Task<VisualizationPayloadDto> BuildPayloadAsync(
        string datasetId,
        int sourceRecordCount,
        Func<CancellationToken, IAsyncEnumerable<DatasetRecord>> sourceFactory,
        PreprocessingOptionsDto options,
        CancellationToken cancellationToken)
    {
        var seriesData = new Dictionary<string, List<double?>>(StringComparer.OrdinalIgnoreCase);
        var xAxis = new List<string>();
        VisualizationMetadataDto? metadata = null;
        var payloadOptions = options with { StreamingStrategy = StreamingStrategies.Chronological };

        await foreach (var streamEvent in StreamAsync(
            "sync",
            datasetId,
            sourceRecordCount,
            sourceFactory,
            payloadOptions,
            cancellationToken))
        {
            if (streamEvent.Point is not null)
            {
                xAxis.Add(streamEvent.Point.X);
                foreach (var seriesValue in streamEvent.Point.SeriesValues)
                {
                    if (!seriesData.TryGetValue(seriesValue.Key, out var values))
                    {
                        values = Enumerable.Repeat<double?>(null, Math.Max(0, xAxis.Count - 1)).ToList();
                        seriesData[seriesValue.Key] = values;
                    }

                    values.Add(seriesValue.Value);
                }

                foreach (var values in seriesData.Values.Where(values => values.Count < xAxis.Count))
                {
                    values.Add(null);
                }
            }

            if (streamEvent.Metadata is not null)
            {
                metadata = streamEvent.Metadata;
            }
        }

        return new VisualizationPayloadDto(
            datasetId,
            xAxis,
            seriesData.Count == 0
                ? []
                : seriesData.Select(series => new ChartSeriesDto(series.Key, options.ChartType, series.Value)).ToArray(),
            metadata ?? new VisualizationMetadataDto(sourceRecordCount, xAxis.Count, Math.Max(1, options.BinSize), DateTimeOffset.UtcNow));
    }

    public async IAsyncEnumerable<VisualizationStreamEventDto> StreamAsync(
        string jobId,
        string datasetId,
        int sourceRecordCount,
        Func<CancellationToken, IAsyncEnumerable<DatasetRecord>> sourceFactory,
        PreprocessingOptionsDto options,
        [EnumeratorCancellation] CancellationToken cancellationToken)
    {
        var progressPlan = ProgressPlan.Create(options);
        yield return Progress(jobId, VisualizationJobStages.Preparing, 0, 0, sourceRecordCount);

        // Some preprocessing modes need statistics before the first point can be
        // emitted. Each required pass gets a proportional progress range so the
        // frontend does not jump from early progress directly to 99%.
        var meanValues = new Dictionary<string, double>(StringComparer.OrdinalIgnoreCase);
        if (options.NullHandlingMode == NullHandlingMode.FillWithMean)
        {
            var pass = progressPlan.NextPass(VisualizationJobStages.ComputingMean);
            await foreach (var update in RunMeanPassAsync(jobId, sourceRecordCount, sourceFactory, options, pass, cancellationToken))
            {
                if (update.Event is not null)
                {
                    yield return update.Event;
                }

                if (update.MeanValues is not null)
                {
                    meanValues = update.MeanValues;
                }
            }
        }

        IReadOnlyDictionary<string, NormalizationStats> normalizationStats =
            new Dictionary<string, NormalizationStats>(StringComparer.OrdinalIgnoreCase);
        if (options.NormalizationMode != NormalizationMode.None)
        {
            var pass = progressPlan.NextPass(VisualizationJobStages.ComputingNormalizationStats);
            await foreach (var update in RunNormalizationPassAsync(
                jobId,
                sourceRecordCount,
                sourceFactory,
                options,
                meanValues,
                pass,
                cancellationToken))
            {
                if (update.Event is not null)
                {
                    yield return update.Event;
                }

                if (update.IsResult)
                {
                    normalizationStats = update.Stats ?? normalizationStats;
                }
            }
        }

        var renderedPointCount = 0;
        var streamingPass = progressPlan.NextPass(VisualizationJobStages.StreamingPoints);
        await foreach (var streamEvent in RunStreamingPassAsync(
            jobId,
            sourceRecordCount,
            sourceFactory,
            options,
            meanValues,
            normalizationStats,
            streamingPass,
            cancellationToken))
        {
            if (streamEvent.Type == VisualizationStreamEventTypes.Point)
            {
                renderedPointCount++;
            }

            yield return streamEvent;
        }

        var metadata = new VisualizationMetadataDto(
            sourceRecordCount,
            renderedPointCount,
            Math.Max(1, options.BinSize),
            DateTimeOffset.UtcNow);

        yield return new VisualizationStreamEventDto(
            VisualizationStreamEventTypes.Completed,
            jobId,
            VisualizationJobStatuses.Completed,
            VisualizationJobStages.Completed,
            100,
            sourceRecordCount,
            sourceRecordCount,
            null,
            metadata,
                null);
    }

    private static async IAsyncEnumerable<MeanPassUpdate> RunMeanPassAsync(
        string jobId,
        int sourceRecordCount,
        Func<CancellationToken, IAsyncEnumerable<DatasetRecord>> sourceFactory,
        PreprocessingOptionsDto options,
        ProgressPass pass,
        [EnumeratorCancellation] CancellationToken cancellationToken)
    {
        yield return MeanPassUpdate.FromEvent(pass.Start(jobId, sourceRecordCount));

        var scannedRecords = 0;
        var stats = new Dictionary<string, NumericAccumulator>(StringComparer.OrdinalIgnoreCase);

        await foreach (var record in sourceFactory(cancellationToken).WithCancellation(cancellationToken))
        {
            scannedRecords++;

            if (MatchesAllFilters(record, options.Filters))
            {
                foreach (var value in record.Values)
                {
                    if (!DatasetValue.TryGetNumber(value.Value, out var number))
                    {
                        continue;
                    }

                    if (!stats.TryGetValue(value.Key, out var accumulator))
                    {
                        accumulator = new NumericAccumulator();
                        stats[value.Key] = accumulator;
                    }

                    accumulator.Add(number);
                }
            }

            var progress = pass.TryProgress(jobId, scannedRecords, sourceRecordCount);
            if (progress is not null)
            {
                yield return MeanPassUpdate.FromEvent(progress);
            }
        }

        var completedProgress = pass.Complete(jobId, scannedRecords, sourceRecordCount);
        if (completedProgress is not null)
        {
            yield return MeanPassUpdate.FromEvent(completedProgress);
        }

        yield return MeanPassUpdate.FromResult(stats
            .Where(stat => stat.Value.Count > 0)
            .ToDictionary(stat => stat.Key, stat => stat.Value.Mean, StringComparer.OrdinalIgnoreCase));
    }

    private static async IAsyncEnumerable<NormalizationPassUpdate> RunNormalizationPassAsync(
        string jobId,
        int sourceRecordCount,
        Func<CancellationToken, IAsyncEnumerable<DatasetRecord>> sourceFactory,
        PreprocessingOptionsDto options,
        IReadOnlyDictionary<string, double> meanValues,
        ProgressPass pass,
        [EnumeratorCancellation] CancellationToken cancellationToken)
    {
        yield return NormalizationPassUpdate.FromEvent(pass.Start(jobId, sourceRecordCount));

        var scannedRecords = 0;
        var accumulator = new NumericAccumulatorSet();
        var interpolationState = new Dictionary<string, object?>(StringComparer.OrdinalIgnoreCase);

        await foreach (var sourceRecord in sourceFactory(cancellationToken).WithCancellation(cancellationToken))
        {
            scannedRecords++;

            if (MatchesAllFilters(sourceRecord, options.Filters) &&
                TryApplyNullHandling(sourceRecord, options, meanValues, interpolationState, out var record))
            {
                foreach (var yAxisColumn in GetYAxisColumns(options))
                {
                    if (DatasetValue.TryGetNumber(record.Values.GetValueOrDefault(yAxisColumn), out var number))
                    {
                        accumulator.GetOrAdd(yAxisColumn).Add(number);
                    }
                }
            }

            var progress = pass.TryProgress(jobId, scannedRecords, sourceRecordCount);
            if (progress is not null)
            {
                yield return NormalizationPassUpdate.FromEvent(progress);
            }
        }

        var completedProgress = pass.Complete(jobId, scannedRecords, sourceRecordCount);
        if (completedProgress is not null)
        {
            yield return NormalizationPassUpdate.FromEvent(completedProgress);
        }

        yield return NormalizationPassUpdate.FromResult(accumulator
            .Where(item => item.Value.Count > 0)
            .ToDictionary(
                item => item.Key,
                item => new NormalizationStats(item.Value.Min, item.Value.Max, item.Value.Mean, item.Value.StandardDeviation),
                StringComparer.OrdinalIgnoreCase));
    }

    private static async IAsyncEnumerable<VisualizationStreamEventDto> RunStreamingPassAsync(
        string jobId,
        int sourceRecordCount,
        Func<CancellationToken, IAsyncEnumerable<DatasetRecord>> sourceFactory,
        PreprocessingOptionsDto options,
        IReadOnlyDictionary<string, double> meanValues,
        IReadOnlyDictionary<string, NormalizationStats> normalizationStats,
        ProgressPass pass,
        [EnumeratorCancellation] CancellationToken cancellationToken)
    {
        yield return pass.Start(jobId, sourceRecordCount);

        var scannedRecords = 0;
        var emitOverviewFirst = string.Equals(
            options.StreamingStrategy,
            StreamingStrategies.OverviewFirst,
            StringComparison.OrdinalIgnoreCase);
        List<VisualizationPointDto>? bufferedPoints = emitOverviewFirst ? [] : null;
        HashSet<string>? emittedOverviewPointKeys = emitOverviewFirst ? new HashSet<string>(StringComparer.Ordinal) : null;
        var aggregator = new BinnedPointAggregator(options);
        var interpolationState = new Dictionary<string, object?>(StringComparer.OrdinalIgnoreCase);

        await foreach (var sourceRecord in sourceFactory(cancellationToken).WithCancellation(cancellationToken))
        {
            scannedRecords++;
            VisualizationPointDto? point = null;

            if (MatchesAllFilters(sourceRecord, options.Filters) &&
                TryApplyNullHandling(sourceRecord, options, meanValues, interpolationState, out var nullHandledRecord))
            {
                var record = ApplyNormalization(nullHandledRecord, options, normalizationStats);
                var xAxisValue = nullHandledRecord.Values.GetValueOrDefault(options.XAxisColumn);
                point = aggregator.Add(record, xAxisValue);
            }

            var progressPercent = pass.EstimatePercent(scannedRecords, sourceRecordCount);
            var progress = pass.TryProgress(jobId, scannedRecords, sourceRecordCount);
            if (progress is not null)
            {
                yield return progress;
            }

            if (point is not null)
            {
                if (emitOverviewFirst)
                {
                    // Overview-first is a transport strategy. Points are buffered
                    // briefly so the client can receive an outline before the
                    // missing intermediate positions are filled in.
                    bufferedPoints!.Add(point);

                    if (progress is not null || bufferedPoints.Count <= 2)
                    {
                        foreach (var overviewPoint in TakeNewOverviewPoints(bufferedPoints, emittedOverviewPointKeys!))
                        {
                            yield return Point(jobId, progressPercent, scannedRecords, sourceRecordCount, overviewPoint);
                        }
                    }
                }
                else
                {
                    yield return Point(jobId, progressPercent, scannedRecords, sourceRecordCount, point);
                }
            }
        }

        var finalPoint = aggregator.Flush();
        if (finalPoint is not null)
        {
            var progressPercent = pass.EstimatePercent(scannedRecords, sourceRecordCount);
            var progress = pass.TryProgress(jobId, scannedRecords, sourceRecordCount);
            if (progress is not null)
            {
                yield return progress;
            }

            if (emitOverviewFirst)
            {
                bufferedPoints!.Add(finalPoint);

                foreach (var overviewPoint in TakeNewOverviewPoints(bufferedPoints, emittedOverviewPointKeys!))
                {
                    yield return Point(jobId, progressPercent, scannedRecords, sourceRecordCount, overviewPoint);
                }
            }
            else
            {
                yield return Point(jobId, progressPercent, scannedRecords, sourceRecordCount, finalPoint);
            }
        }

        if (emitOverviewFirst)
        {
            foreach (var point in TakeNewOverviewPoints(bufferedPoints!, emittedOverviewPointKeys!))
            {
                cancellationToken.ThrowIfCancellationRequested();
                yield return Point(jobId, pass.EndPercent, scannedRecords, sourceRecordCount, point);
            }
        }

        var completedProgress = pass.Complete(jobId, scannedRecords, sourceRecordCount);
        if (completedProgress is not null)
        {
            yield return completedProgress;
        }
    }

    private static IEnumerable<VisualizationPointDto> TakeNewOverviewPoints(
        IReadOnlyList<VisualizationPointDto> points,
        HashSet<string> emittedPointKeys)
    {
        foreach (var point in OrderOverviewFirst(points))
        {
            if (emittedPointKeys.Add(GetPointKey(point)))
            {
                yield return point;
            }
        }
    }

    private static string GetPointKey(VisualizationPointDto point)
    {
        var seriesValues = string.Join(
            "|",
            point.SeriesValues
                .OrderBy(series => series.Key, StringComparer.Ordinal)
                .Select(series => $"{series.Key}:{series.Value}"));

        return $"{point.X}\u001f{point.Y}\u001f{seriesValues}";
    }

    private static IEnumerable<VisualizationPointDto> OrderOverviewFirst(IReadOnlyList<VisualizationPointDto> points)
    {
        if (points.Count <= 2)
        {
            return points;
        }

        return EnumerateOverviewFirstIndexes(points.Count).Select(index => points[index]);
    }

    private static IEnumerable<int> EnumerateOverviewFirstIndexes(int pointCount)
    {
        var emitted = new bool[pointCount];
        var segments = new Queue<(int Start, int End)>();

        yield return 0;
        emitted[0] = true;

        yield return pointCount - 1;
        emitted[pointCount - 1] = true;

        segments.Enqueue((0, pointCount - 1));
        while (segments.Count > 0)
        {
            var (start, end) = segments.Dequeue();
            if (end - start <= 1)
            {
                continue;
            }

            var middle = start + ((end - start) / 2);
            if (!emitted[middle])
            {
                emitted[middle] = true;
                yield return middle;
            }

            segments.Enqueue((start, middle));
            segments.Enqueue((middle, end));
        }
    }

    private static bool TryApplyNullHandling(
        DatasetRecord record,
        PreprocessingOptionsDto options,
        IReadOnlyDictionary<string, double> meanValues,
        Dictionary<string, object?> interpolationState,
        out DatasetRecord result)
    {
        if (options.NullHandlingMode == NullHandlingMode.Interpolate)
        {
            var values = new Dictionary<string, object?>(record.Values, StringComparer.OrdinalIgnoreCase);

            foreach (var value in values.Where(value => value.Value is not null).ToArray())
            {
                interpolationState[value.Key] = value.Value;
            }

            foreach (var value in interpolationState)
            {
                if (!values.TryGetValue(value.Key, out var currentValue) || currentValue is null)
                {
                    values[value.Key] = value.Value;
                }
            }

            result = new DatasetRecord(record.DatasetId, values);
            return true;
        }

        if (options.NullHandlingMode == NullHandlingMode.Drop && record.Values.Values.Any(value => value is null))
        {
            result = record;
            return false;
        }

        if (options.NullHandlingMode != NullHandlingMode.FillWithMean)
        {
            result = record;
            return true;
        }

        var filledValues = new Dictionary<string, object?>(record.Values, StringComparer.OrdinalIgnoreCase);
        foreach (var mean in meanValues)
        {
            if (!filledValues.TryGetValue(mean.Key, out var currentValue) || currentValue is null)
            {
                filledValues[mean.Key] = mean.Value;
            }
        }

        result = new DatasetRecord(record.DatasetId, filledValues);
        return true;
    }

    private static DatasetRecord ApplyNormalization(
        DatasetRecord record,
        PreprocessingOptionsDto options,
        IReadOnlyDictionary<string, NormalizationStats> stats)
    {
        if (options.NormalizationMode == NormalizationMode.None || stats.Count == 0)
        {
            return record;
        }

        var values = new Dictionary<string, object?>(record.Values, StringComparer.OrdinalIgnoreCase);
        foreach (var yAxisColumn in GetYAxisColumns(options))
        {
            if (!stats.TryGetValue(yAxisColumn, out var columnStats) ||
                !DatasetValue.TryGetNumber(values.GetValueOrDefault(yAxisColumn), out var number))
            {
                continue;
            }

            values[yAxisColumn] = options.NormalizationMode switch
            {
                NormalizationMode.MinMax => columnStats.Max.Equals(columnStats.Min) ? 0 : (number - columnStats.Min) / (columnStats.Max - columnStats.Min),
                NormalizationMode.ZScore => columnStats.StandardDeviation.Equals(0) ? 0 : (number - columnStats.Mean) / columnStats.StandardDeviation,
                _ => number
            };
        }

        return new DatasetRecord(record.DatasetId, values);
    }

    private static IReadOnlyCollection<string> GetYAxisColumns(PreprocessingOptionsDto options)
    {
        var configuredColumns = options.YAxisColumns
            .Where(column => !string.IsNullOrWhiteSpace(column))
            .Select(column => column.Trim())
            .Distinct(StringComparer.OrdinalIgnoreCase)
            .ToArray();

        return configuredColumns.Length == 0 ? [options.YAxisColumn] : configuredColumns;
    }

    private static string GetSeriesName(string yAxisColumn, object? categoryValue)
    {
        return categoryValue is null
            ? yAxisColumn
            : $"{categoryValue} · {yAxisColumn}";
    }

    private static double? AggregateValues(IReadOnlyCollection<double> values, AggregationMethod method)
    {
        if (method == AggregationMethod.Count)
        {
            return values.Count;
        }

        if (values.Count == 0)
        {
            return null;
        }

        return method switch
        {
            AggregationMethod.Sum => values.Sum(),
            AggregationMethod.Min => values.Min(),
            AggregationMethod.Max => values.Max(),
            AggregationMethod.Median => CalculateMedian(values),
            _ => values.Average()
        };
    }

    private static double CalculateMedian(IReadOnlyCollection<double> values)
    {
        var sorted = values.OrderBy(value => value).ToArray();
        var middle = sorted.Length / 2;

        // Median: odd count returns the middle value; even count averages the two central values.
        return sorted.Length % 2 == 1
            ? sorted[middle]
            : (sorted[middle - 1] + sorted[middle]) / 2;
    }

    private static bool MatchesAllFilters(DatasetRecord record, IReadOnlyCollection<FilterRuleDto> filters)
    {
        return filters.Count == 0 || filters.All(filter => Matches(record, filter));
    }

    private static VisualizationPointDto CreatePoint(
        object? xAxisValue,
        IReadOnlyDictionary<string, double?> seriesValues)
    {
        var firstValue = seriesValues.Count == 0 ? null : seriesValues.First().Value;
        return new VisualizationPointDto(
            xAxisValue?.ToString() ?? string.Empty,
            firstValue)
        {
            SeriesValues = seriesValues
        };
    }

    private static bool Matches(DatasetRecord record, FilterRuleDto filter)
    {
        if (!record.Values.TryGetValue(filter.Column, out var currentValue))
        {
            return false;
        }

        var currentText = currentValue?.ToString() ?? string.Empty;
        var expected = filter.Value ?? string.Empty;
        var operation = filter.Operator.Trim().ToLowerInvariant();

        if (DatasetValue.TryGetNumber(currentValue, out var currentNumber) &&
            DatasetValue.TryGetNumber(expected, out var expectedNumber))
        {
            return operation switch
            {
                "eq" or "=" or "==" => currentNumber.Equals(expectedNumber),
                "ne" or "!=" => !currentNumber.Equals(expectedNumber),
                "gt" or ">" => currentNumber > expectedNumber,
                "gte" or ">=" => currentNumber >= expectedNumber,
                "lt" or "<" => currentNumber < expectedNumber,
                "lte" or "<=" => currentNumber <= expectedNumber,
                _ => true
            };
        }

        return operation switch
        {
            "eq" or "=" or "==" => string.Equals(currentText, expected, StringComparison.OrdinalIgnoreCase),
            "ne" or "!=" => !string.Equals(currentText, expected, StringComparison.OrdinalIgnoreCase),
            "contains" => currentText.Contains(expected, StringComparison.OrdinalIgnoreCase),
            _ => true
        };
    }

    private static VisualizationStreamEventDto Progress(
        string jobId,
        string stage,
        int progressPercent,
        int processedRecords,
        int totalRecords)
    {
        return new VisualizationStreamEventDto(
            VisualizationStreamEventTypes.Progress,
            jobId,
            VisualizationJobStatuses.Running,
            stage,
            progressPercent,
            processedRecords,
            totalRecords,
            null,
            null,
            null);
    }

    private static VisualizationStreamEventDto Point(
        string jobId,
        int progressPercent,
        int processedRecords,
        int totalRecords,
        VisualizationPointDto point)
    {
        return new VisualizationStreamEventDto(
            VisualizationStreamEventTypes.Point,
            jobId,
            VisualizationJobStatuses.Running,
            VisualizationJobStages.StreamingPoints,
            progressPercent,
            processedRecords,
            totalRecords,
            point,
            null,
            null);
    }

    private sealed class ProgressPlan
    {
        private const int StartPercent = 1;
        private const int EndPercent = 99;
        private int currentPassIndex;

        private ProgressPlan(int passCount)
        {
            PassCount = passCount;
        }

        public int PassCount { get; }

        public static ProgressPlan Create(PreprocessingOptionsDto options)
        {
            // The stream can require one, two, or three data passes depending on
            // preprocessing choices: final streaming is always present, mean and
            // normalization passes are added only when the selected modes need them.
            var passCount = 1;
            if (options.NullHandlingMode == NullHandlingMode.FillWithMean)
            {
                passCount++;
            }

            if (options.NormalizationMode != NormalizationMode.None)
            {
                passCount++;
            }

            return new ProgressPlan(passCount);
        }

        public ProgressPass NextPass(string stage)
        {
            var passStart = StartPercent + ((EndPercent - StartPercent) * currentPassIndex / PassCount);
            currentPassIndex++;
            var passEnd = StartPercent + ((EndPercent - StartPercent) * currentPassIndex / PassCount);
            return new ProgressPass(stage, passStart, passEnd);
        }
    }

    private sealed class ProgressPass
    {
        private int lastReportedPercent;

        public ProgressPass(string stage, int startPercent, int endPercent)
        {
            Stage = stage;
            StartPercent = startPercent;
            EndPercent = endPercent;
            lastReportedPercent = startPercent - 1;
        }

        public string Stage { get; }

        public int StartPercent { get; }

        public int EndPercent { get; }

        public VisualizationStreamEventDto Start(string jobId, int totalRecords)
        {
            lastReportedPercent = StartPercent;
            return Progress(jobId, Stage, StartPercent, 0, totalRecords);
        }

        public int EstimatePercent(int processedRecords, int totalRecords)
        {
            if (totalRecords <= 0)
            {
                return EndPercent;
            }

            var ratio = Math.Clamp((double)processedRecords / totalRecords, 0, 1);
            var percent = StartPercent + (int)Math.Round((EndPercent - StartPercent) * ratio, MidpointRounding.AwayFromZero);
            return Math.Clamp(percent, StartPercent, EndPercent);
        }

        public VisualizationStreamEventDto? TryProgress(
            string jobId,
            int processedRecords,
            int totalRecords)
        {
            var percent = EstimatePercent(processedRecords, totalRecords);
            if (percent <= lastReportedPercent)
            {
                return null;
            }

            lastReportedPercent = percent;
            return Progress(jobId, Stage, percent, processedRecords, totalRecords);
        }

        public VisualizationStreamEventDto? Complete(
            string jobId,
            int processedRecords,
            int totalRecords)
        {
            if (EndPercent <= lastReportedPercent)
            {
                return null;
            }

            lastReportedPercent = EndPercent;
            return Progress(jobId, Stage, EndPercent, processedRecords, totalRecords);
        }

    }

    private sealed class BinnedPointAggregator
    {
        private readonly PreprocessingOptionsDto options;
        private readonly int binSize;
        private readonly IReadOnlyCollection<string> yAxisColumns;
        private int currentBinIndex;
        private int currentBinCount;
        private object? firstXAxisValue;
        private Dictionary<string, List<double>> seriesValues = new(StringComparer.OrdinalIgnoreCase);

        public BinnedPointAggregator(PreprocessingOptionsDto options)
        {
            this.options = options;
            binSize = Math.Max(1, options.BinSize);
            yAxisColumns = GetYAxisColumns(options);
        }

        public VisualizationPointDto? Add(DatasetRecord record, object? xAxisValue)
        {
            if (currentBinCount == 0)
            {
                firstXAxisValue = xAxisValue ?? $"Bin {currentBinIndex + 1}";
            }

            var categoryValue = string.IsNullOrWhiteSpace(options.CategoryColumn)
                ? null
                : record.Values.GetValueOrDefault(options.CategoryColumn);

            foreach (var yAxisColumn in yAxisColumns)
            {
                if (!DatasetValue.TryGetNumber(record.Values.GetValueOrDefault(yAxisColumn), out var number))
                {
                    continue;
                }

                var seriesName = GetSeriesName(yAxisColumn, categoryValue);
                if (!seriesValues.TryGetValue(seriesName, out var values))
                {
                    values = [];
                    seriesValues[seriesName] = values;
                }

                values.Add(number);
            }

            currentBinCount++;
            if (currentBinCount != binSize)
            {
                return null;
            }

            return FlushCompletedBin();
        }

        public VisualizationPointDto? Flush()
        {
            return currentBinCount == 0
                ? null
                : FlushCompletedBin();
        }

        private VisualizationPointDto FlushCompletedBin()
        {
            var aggregatedValues = seriesValues.ToDictionary(
                series => series.Key,
                series => AggregateValues(series.Value, options.AggregationMethod),
                StringComparer.OrdinalIgnoreCase);
            var point = CreatePoint(firstXAxisValue ?? $"Bin {currentBinIndex + 1}", aggregatedValues);

            currentBinIndex++;
            currentBinCount = 0;
            firstXAxisValue = null;
            seriesValues = new Dictionary<string, List<double>>(StringComparer.OrdinalIgnoreCase);

            return point;
        }
    }

    private sealed record MeanPassUpdate(
        VisualizationStreamEventDto? Event,
        Dictionary<string, double>? MeanValues)
    {
        public static MeanPassUpdate FromEvent(VisualizationStreamEventDto streamEvent)
        {
            return new MeanPassUpdate(streamEvent, null);
        }

        public static MeanPassUpdate FromResult(Dictionary<string, double> meanValues)
        {
            return new MeanPassUpdate(null, meanValues);
        }
    }

    private sealed record NormalizationPassUpdate(
        VisualizationStreamEventDto? Event,
        IReadOnlyDictionary<string, NormalizationStats>? Stats,
        bool IsResult)
    {
        public static NormalizationPassUpdate FromEvent(VisualizationStreamEventDto streamEvent)
        {
            return new NormalizationPassUpdate(streamEvent, null, false);
        }

        public static NormalizationPassUpdate FromResult(IReadOnlyDictionary<string, NormalizationStats> stats)
        {
            return new NormalizationPassUpdate(null, stats, true);
        }
    }

    private sealed class NumericAccumulatorSet : Dictionary<string, NumericAccumulator>
    {
        public NumericAccumulatorSet()
            : base(StringComparer.OrdinalIgnoreCase)
        {
        }

        public NumericAccumulator GetOrAdd(string key)
        {
            if (TryGetValue(key, out var accumulator))
            {
                return accumulator;
            }

            accumulator = new NumericAccumulator();
            this[key] = accumulator;
            return accumulator;
        }
    }

    private sealed class NumericAccumulator
    {
        private double sumOfSquares;

        public int Count { get; private set; }

        public double Sum { get; private set; }

        public double Min { get; private set; } = double.PositiveInfinity;

        public double Max { get; private set; } = double.NegativeInfinity;

        public double Mean => Count == 0 ? 0 : Sum / Count;

        public double StandardDeviation
        {
            get
            {
                if (Count == 0)
                {
                    return 0;
                }

                var mean = Mean;
                var variance = (sumOfSquares / Count) - (mean * mean);
                return Math.Sqrt(Math.Max(0, variance));
            }
        }

        public void Add(double value)
        {
            Count++;
            Sum += value;
            sumOfSquares += value * value;
            Min = Math.Min(Min, value);
            Max = Math.Max(Max, value);
        }
    }

    private sealed record NormalizationStats(
        double Min,
        double Max,
        double Mean,
        double StandardDeviation);
}
