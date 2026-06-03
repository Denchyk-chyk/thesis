using BDFleVi.Application.Abstractions.Preprocessing;
using BDFleVi.Domain.Datasets;
using BDFleVi.Domain.Preprocessing;

namespace BDFleVi.Application.Preprocessing;

public sealed class MinMaxNormalizationStrategy : INormalizationStrategy
{
    public NormalizationMode Mode => NormalizationMode.MinMax;

    public Task<IReadOnlyCollection<DatasetRecord>> ApplyAsync(
        IReadOnlyCollection<DatasetRecord> records,
        IReadOnlyCollection<string> numericColumns,
        CancellationToken cancellationToken)
    {
        var ranges = numericColumns
            .Select(column => new
            {
                Column = column,
                Values = records
                    .Select(record => record.Values.GetValueOrDefault(column))
                    .Where(value => DatasetValue.TryGetNumber(value, out _))
                    .Select(value =>
                    {
                        DatasetValue.TryGetNumber(value, out var number);
                        return number;
                    })
                    .ToArray()
            })
            .Where(item => item.Values.Length > 0)
            .ToDictionary(
                item => item.Column,
                item => (Min: item.Values.Min(), Max: item.Values.Max()),
                StringComparer.OrdinalIgnoreCase);

        var result = records.Select(record =>
        {
            var values = new Dictionary<string, object?>(record.Values, StringComparer.OrdinalIgnoreCase);
            foreach (var column in numericColumns)
            {
                if (!ranges.TryGetValue(column, out var range) || !DatasetValue.TryGetNumber(values.GetValueOrDefault(column), out var number))
                {
                    continue;
                }

                values[column] = range.Max.Equals(range.Min) ? 0 : (number - range.Min) / (range.Max - range.Min);
            }

            return new DatasetRecord(record.DatasetId, values);
        }).ToArray();

        return Task.FromResult<IReadOnlyCollection<DatasetRecord>>(result);
    }
}
