using BDFleVi.Application.Abstractions.Preprocessing;
using BDFleVi.Domain.Datasets;

namespace BDFleVi.Application.Preprocessing;

public sealed class BinnedAggregationStrategy : IBinnedAggregationStrategy
{
    public Task<IReadOnlyCollection<DatasetRecord>> AggregateAsync(
        IReadOnlyCollection<DatasetRecord> records,
        string xAxisColumn,
        string yAxisColumn,
        int binSize,
        CancellationToken cancellationToken)
    {
        cancellationToken.ThrowIfCancellationRequested();

        var actualBinSize = Math.Max(1, binSize);
        var aggregated = records
            .Select((record, index) => new IndexedRecord(record, index))
            .GroupBy(item => item.Index / actualBinSize)
            .Select(group => AggregateGroup(group, xAxisColumn, yAxisColumn))
            .ToArray();

        return Task.FromResult<IReadOnlyCollection<DatasetRecord>>(aggregated);
    }

    private static DatasetRecord AggregateGroup(
        IGrouping<int, IndexedRecord> group,
        string xAxisColumn,
        string yAxisColumn)
    {
        var firstRecord = group.First().Record;
        var numericValues = group
            .Select(item => item.Record.Values.GetValueOrDefault(yAxisColumn))
            .Where(value => DatasetValue.TryGetNumber(value, out _))
            .Select(value => DatasetValue.GetNumber(value))
            .ToArray();

        var values = new Dictionary<string, object?>(StringComparer.OrdinalIgnoreCase)
        {
            [xAxisColumn] = firstRecord.Values.GetValueOrDefault(xAxisColumn) ?? $"Bin {group.Key + 1}",
            [yAxisColumn] = numericValues.Length == 0 ? null : CalculateMean(numericValues)
        };

        return new DatasetRecord(firstRecord.DatasetId, values);
    }

    private static double CalculateMean(IReadOnlyCollection<double> values)
    {
        // Bin average: aggregatedY = sum(valid numeric y values in bin) / count(valid numeric y values in bin).
        return values.Sum() / values.Count;
    }

    private sealed record IndexedRecord(DatasetRecord Record, int Index);
}
