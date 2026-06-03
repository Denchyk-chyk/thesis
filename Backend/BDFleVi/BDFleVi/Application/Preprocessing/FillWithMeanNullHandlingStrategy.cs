using BDFleVi.Application.Abstractions.Preprocessing;
using BDFleVi.Domain.Datasets;
using BDFleVi.Domain.Preprocessing;

namespace BDFleVi.Application.Preprocessing;

public sealed class FillWithMeanNullHandlingStrategy : INullHandlingStrategy
{
    public NullHandlingMode Mode => NullHandlingMode.FillWithMean;

    public Task<IReadOnlyCollection<DatasetRecord>> ApplyAsync(
        IReadOnlyCollection<DatasetRecord> records,
        CancellationToken cancellationToken)
    {
        var columns = records.SelectMany(record => record.Values.Keys).Distinct(StringComparer.OrdinalIgnoreCase).ToArray();
        var means = columns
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
            .ToDictionary(item => item.Column, item => item.Values.Average(), StringComparer.OrdinalIgnoreCase);

        var result = records
            .Select(record =>
            {
                var values = new Dictionary<string, object?>(record.Values, StringComparer.OrdinalIgnoreCase);
                foreach (var column in columns)
                {
                    if ((!values.TryGetValue(column, out var value) || value is null) && means.TryGetValue(column, out var mean))
                    {
                        values[column] = mean;
                    }
                }

                return new DatasetRecord(record.DatasetId, values);
            })
            .ToArray();

        return Task.FromResult<IReadOnlyCollection<DatasetRecord>>(result);
    }
}
