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
        yield return Progress(jobId, VisualizationJobStages.Preparing, 0, 0, sourceRecordCount);

        var meanValues = new Dictionary<string, double>(StringComparer.OrdinalIgnoreCase);
        if (options.NullHandlingMode == NullHandlingMode.FillWithMean)
        {
            yield return Progress(jobId, VisualizationJobStages.ComputingMean, 5, 0, sourceRecordCount);
            meanValues = await ComputeMeanValuesAsync(sourceFactory, options, cancellationToken);
            yield return Progress(jobId, VisualizationJobStages.ComputingMean, 30, sourceRecordCount, sourceRecordCount);
        }

        NormalizationStats? normalizationStats = null;
        if (options.NormalizationMode != NormalizationMode.None)
        {
            yield return Progress(jobId, VisualizationJobStages.ComputingNormalizationStats, 35, 0, sourceRecordCount);
            normalizationStats = await ComputeNormalizationStatsAsync(sourceFactory, options, meanValues, cancellationToken);
            yield return Progress(jobId, VisualizationJobStages.ComputingNormalizationStats, 60, sourceRecordCount, sourceRecordCount);
        }

        yield return Progress(jobId, VisualizationJobStages.StreamingPoints, 65, 0, sourceRecordCount);

        var processedRecords = CreateNormalizedRecords(
            CreateNullHandledRecords(sourceFactory(cancellationToken), options, meanValues, cancellationToken),
            options,
            normalizationStats,
            cancellationToken);

        var renderedPointCount = 0;
        await foreach (var point in StreamAggregatedPointsAsync(processedRecords, options, cancellationToken))
        {
            renderedPointCount++;

            yield return new VisualizationStreamEventDto(
                VisualizationStreamEventTypes.Point,
                jobId,
                VisualizationJobStatuses.Running,
                VisualizationJobStages.StreamingPoints,
                null,
                renderedPointCount,
                null,
                point,
                null,
                null);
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

    private static async Task<Dictionary<string, double>> ComputeMeanValuesAsync(
        Func<CancellationToken, IAsyncEnumerable<DatasetRecord>> sourceFactory,
        PreprocessingOptionsDto options,
        CancellationToken cancellationToken)
    {
        var stats = new Dictionary<string, NumericAccumulator>(StringComparer.OrdinalIgnoreCase);

        await foreach (var record in CreateFilteredRecords(sourceFactory(cancellationToken), options.Filters, cancellationToken))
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

        return stats
            .Where(stat => stat.Value.Count > 0)
            .ToDictionary(stat => stat.Key, stat => stat.Value.Mean, StringComparer.OrdinalIgnoreCase);
    }

    private static async Task<NormalizationStats?> ComputeNormalizationStatsAsync(
        Func<CancellationToken, IAsyncEnumerable<DatasetRecord>> sourceFactory,
        PreprocessingOptionsDto options,
        IReadOnlyDictionary<string, double> meanValues,
        CancellationToken cancellationToken)
    {
        var accumulator = new NumericAccumulator();
        var records = CreateNullHandledRecords(sourceFactory(cancellationToken), options, meanValues, cancellationToken);

        await foreach (var record in records)
        {
            if (DatasetValue.TryGetNumber(record.Values.GetValueOrDefault(options.YAxisColumn), out var number))
            {
                accumulator.Add(number);
            }
        }

        return accumulator.Count == 0
            ? null
            : new NormalizationStats(accumulator.Min, accumulator.Max, accumulator.Mean, accumulator.StandardDeviation);
    }

    private static async IAsyncEnumerable<DatasetRecord> CreateNullHandledRecords(
        IAsyncEnumerable<DatasetRecord> records,
        PreprocessingOptionsDto options,
        IReadOnlyDictionary<string, double> meanValues,
        [EnumeratorCancellation] CancellationToken cancellationToken)
    {
        var filtered = CreateFilteredRecords(records, options.Filters, cancellationToken);

        if (options.NullHandlingMode == NullHandlingMode.Interpolate)
        {
            var lastSeenValues = new Dictionary<string, object?>(StringComparer.OrdinalIgnoreCase);

            await foreach (var record in filtered)
            {
                var values = new Dictionary<string, object?>(record.Values, StringComparer.OrdinalIgnoreCase);

                foreach (var value in values.Where(value => value.Value is not null).ToArray())
                {
                    lastSeenValues[value.Key] = value.Value;
                }

                foreach (var value in lastSeenValues)
                {
                    if (!values.TryGetValue(value.Key, out var currentValue) || currentValue is null)
                    {
                        values[value.Key] = value.Value;
                    }
                }

                yield return new DatasetRecord(record.DatasetId, values);
            }

            yield break;
        }

        await foreach (var record in filtered)
        {
            if (options.NullHandlingMode == NullHandlingMode.Drop)
            {
                if (record.Values.Values.All(value => value is not null))
                {
                    yield return record;
                }

                continue;
            }

            var values = new Dictionary<string, object?>(record.Values, StringComparer.OrdinalIgnoreCase);
            foreach (var mean in meanValues)
            {
                if (!values.TryGetValue(mean.Key, out var currentValue) || currentValue is null)
                {
                    values[mean.Key] = mean.Value;
                }
            }

            yield return new DatasetRecord(record.DatasetId, values);
        }
    }

    private static async IAsyncEnumerable<DatasetRecord> CreateFilteredRecords(
        IAsyncEnumerable<DatasetRecord> records,
        IReadOnlyCollection<FilterRuleDto> filters,
        [EnumeratorCancellation] CancellationToken cancellationToken)
    {
        await foreach (var record in records.WithCancellation(cancellationToken))
        {
            if (filters.Count == 0 || filters.All(filter => Matches(record, filter)))
            {
                yield return record;
            }
        }
    }

    private static async IAsyncEnumerable<DatasetRecord> CreateNormalizedRecords(
        IAsyncEnumerable<DatasetRecord> records,
        PreprocessingOptionsDto options,
        NormalizationStats? stats,
        [EnumeratorCancellation] CancellationToken cancellationToken)
    {
        await foreach (var record in records.WithCancellation(cancellationToken))
        {
            if (options.NormalizationMode == NormalizationMode.None ||
                stats is null ||
                !DatasetValue.TryGetNumber(record.Values.GetValueOrDefault(options.YAxisColumn), out var number))
            {
                yield return record;
                continue;
            }

            var values = new Dictionary<string, object?>(record.Values, StringComparer.OrdinalIgnoreCase);
            values[options.YAxisColumn] = options.NormalizationMode switch
            {
                NormalizationMode.MinMax => stats.Max.Equals(stats.Min) ? 0 : (number - stats.Min) / (stats.Max - stats.Min),
                NormalizationMode.ZScore => stats.StandardDeviation.Equals(0) ? 0 : (number - stats.Mean) / stats.StandardDeviation,
                _ => number
            };

            yield return new DatasetRecord(record.DatasetId, values);
        }
    }

    private static async IAsyncEnumerable<VisualizationPointDto> StreamAggregatedPointsAsync(
        IAsyncEnumerable<DatasetRecord> records,
        PreprocessingOptionsDto options,
        [EnumeratorCancellation] CancellationToken cancellationToken)
    {
        var actualBinSize = Math.Max(1, options.BinSize);
        var currentBinIndex = 0;
        var currentBinCount = 0;
        var numericCount = 0;
        var numericSum = 0d;
        object? firstXAxisValue = null;

        await foreach (var record in records.WithCancellation(cancellationToken))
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
            if (currentBinCount == actualBinSize)
            {
                yield return CreatePoint(firstXAxisValue, numericSum, numericCount);

                currentBinIndex++;
                currentBinCount = 0;
                numericCount = 0;
                numericSum = 0;
                firstXAxisValue = null;
            }
        }

        if (currentBinCount > 0)
        {
            yield return CreatePoint(firstXAxisValue ?? $"Bin {currentBinIndex + 1}", numericSum, numericCount);
        }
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
