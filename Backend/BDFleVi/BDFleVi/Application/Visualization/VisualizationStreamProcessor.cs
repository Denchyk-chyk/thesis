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
        var xAxis = new List<string>();
        var data = new List<double?>();
        VisualizationMetadataDto? metadata = null;

        await foreach (var streamEvent in StreamAsync(
            "sync",
            datasetId,
            sourceRecordCount,
            sourceFactory,
            options,
            cancellationToken))
        {
            if (streamEvent.Point is not null)
            {
                xAxis.Add(streamEvent.Point.X);
                data.Add(streamEvent.Point.Y);
            }

            if (streamEvent.Metadata is not null)
            {
                metadata = streamEvent.Metadata;
            }
        }

        return new VisualizationPayloadDto(
            datasetId,
            xAxis,
            [new ChartSeriesDto(options.YAxisColumn, "line", data)],
            metadata ?? new VisualizationMetadataDto(sourceRecordCount, data.Count, Math.Max(1, options.BinSize), DateTimeOffset.UtcNow));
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

        NormalizationStats? normalizationStats = null;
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
                    normalizationStats = update.Stats;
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
        var accumulator = new NumericAccumulator();
        var interpolationState = new Dictionary<string, object?>(StringComparer.OrdinalIgnoreCase);

        await foreach (var sourceRecord in sourceFactory(cancellationToken).WithCancellation(cancellationToken))
        {
            scannedRecords++;

            if (MatchesAllFilters(sourceRecord, options.Filters) &&
                TryApplyNullHandling(sourceRecord, options, meanValues, interpolationState, out var record) &&
                DatasetValue.TryGetNumber(record.Values.GetValueOrDefault(options.YAxisColumn), out var number))
            {
                accumulator.Add(number);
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

        yield return NormalizationPassUpdate.FromResult(accumulator.Count == 0
            ? null
            : new NormalizationStats(accumulator.Min, accumulator.Max, accumulator.Mean, accumulator.StandardDeviation));
    }

    private static async IAsyncEnumerable<VisualizationStreamEventDto> RunStreamingPassAsync(
        string jobId,
        int sourceRecordCount,
        Func<CancellationToken, IAsyncEnumerable<DatasetRecord>> sourceFactory,
        PreprocessingOptionsDto options,
        IReadOnlyDictionary<string, double> meanValues,
        NormalizationStats? normalizationStats,
        ProgressPass pass,
        [EnumeratorCancellation] CancellationToken cancellationToken)
    {
        yield return pass.Start(jobId, sourceRecordCount);

        var scannedRecords = 0;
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
                point = aggregator.Add(record);
            }

            var progressPercent = pass.EstimatePercent(scannedRecords, sourceRecordCount);
            if (point is not null)
            {
                pass.MarkReported(progressPercent);
                yield return Point(jobId, progressPercent, scannedRecords, sourceRecordCount, point);
            }
            else
            {
                var progress = pass.TryProgress(jobId, scannedRecords, sourceRecordCount);
                if (progress is not null)
                {
                    yield return progress;
                }
            }
        }

        var finalPoint = aggregator.Flush();
        if (finalPoint is not null)
        {
            var progressPercent = pass.EstimatePercent(scannedRecords, sourceRecordCount);
            pass.MarkReported(progressPercent);
            yield return Point(jobId, progressPercent, scannedRecords, sourceRecordCount, finalPoint);
        }

        var completedProgress = pass.Complete(jobId, scannedRecords, sourceRecordCount);
        if (completedProgress is not null)
        {
            yield return completedProgress;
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
        NormalizationStats? stats)
    {
        if (options.NormalizationMode == NormalizationMode.None ||
            stats is null ||
            !DatasetValue.TryGetNumber(record.Values.GetValueOrDefault(options.YAxisColumn), out var number))
        {
            return record;
        }

        var values = new Dictionary<string, object?>(record.Values, StringComparer.OrdinalIgnoreCase);
        values[options.YAxisColumn] = options.NormalizationMode switch
        {
            NormalizationMode.MinMax => stats.Max.Equals(stats.Min) ? 0 : (number - stats.Min) / (stats.Max - stats.Min),
            NormalizationMode.ZScore => stats.StandardDeviation.Equals(0) ? 0 : (number - stats.Mean) / stats.StandardDeviation,
            _ => number
        };

        return new DatasetRecord(record.DatasetId, values);
    }

    private static bool MatchesAllFilters(DatasetRecord record, IReadOnlyCollection<FilterRuleDto> filters)
    {
        return filters.Count == 0 || filters.All(filter => Matches(record, filter));
    }

    private static VisualizationPointDto CreatePoint(
        object? xAxisValue,
        double numericSum,
        int numericCount)
    {
        return new VisualizationPointDto(
            xAxisValue?.ToString() ?? string.Empty,
            numericCount == 0 ? null : numericSum / numericCount);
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

        public void MarkReported(int percent)
        {
            lastReportedPercent = Math.Max(lastReportedPercent, percent);
        }
    }

    private sealed class BinnedPointAggregator
    {
        private readonly PreprocessingOptionsDto options;
        private readonly int binSize;
        private int currentBinIndex;
        private int currentBinCount;
        private int numericCount;
        private double numericSum;
        private object? firstXAxisValue;

        public BinnedPointAggregator(PreprocessingOptionsDto options)
        {
            this.options = options;
            binSize = Math.Max(1, options.BinSize);
        }

        public VisualizationPointDto? Add(DatasetRecord record)
        {
            if (currentBinCount == 0)
            {
                firstXAxisValue = record.Values.GetValueOrDefault(options.XAxisColumn) ?? $"Bin {currentBinIndex + 1}";
            }

            if (DatasetValue.TryGetNumber(record.Values.GetValueOrDefault(options.YAxisColumn), out var number))
            {
                numericSum += number;
                numericCount++;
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
            var point = CreatePoint(firstXAxisValue ?? $"Bin {currentBinIndex + 1}", numericSum, numericCount);

            currentBinIndex++;
            currentBinCount = 0;
            numericCount = 0;
            numericSum = 0;
            firstXAxisValue = null;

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
        NormalizationStats? Stats,
        bool IsResult)
    {
        public static NormalizationPassUpdate FromEvent(VisualizationStreamEventDto streamEvent)
        {
            return new NormalizationPassUpdate(streamEvent, null, false);
        }

        public static NormalizationPassUpdate FromResult(NormalizationStats? stats)
        {
            return new NormalizationPassUpdate(null, stats, true);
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
