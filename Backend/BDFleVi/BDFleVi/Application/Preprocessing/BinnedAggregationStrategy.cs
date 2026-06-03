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
        var actualBinSize = Math.Max(1, binSize);
        var aggregated = records
            .Select((record, index) => new { record, index })
            .GroupBy(item => item.index / actualBinSize)
            .Select(group =>
            {
                var firstRecord = group.First().record;
                var numericValues = group
                    .Select(item => item.record.Values.GetValueOrDefault(yAxisColumn))
                    .Where(value => DatasetValue.TryGetNumber(value, out _))
                    .Select(value =>
                    {
                        DatasetValue.TryGetNumber(value, out var number);
                        return number;
                    })
                    .ToArray();

                var values = new Dictionary<string, object?>(StringComparer.OrdinalIgnoreCase)
                {
                    [xAxisColumn] = firstRecord.Values.GetValueOrDefault(xAxisColumn) ?? $"Bin {group.Key + 1}",
                    [yAxisColumn] = numericValues.Length == 0 ? null : numericValues.Average()
                };

                return new DatasetRecord(firstRecord.DatasetId, values);
            })
            .ToArray();

        return Task.FromResult<IReadOnlyCollection<DatasetRecord>>(aggregated);
    }
}
