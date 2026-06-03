using BDFleVi.Application.Abstractions.Preprocessing;
using BDFleVi.Domain.Datasets;
using BDFleVi.Domain.Preprocessing;

namespace BDFleVi.Application.Preprocessing;

public sealed class ZScoreNormalizationStrategy : INormalizationStrategy
{
    public NormalizationMode Mode => NormalizationMode.ZScore;

    public Task<IReadOnlyCollection<DatasetRecord>> ApplyAsync(
        IReadOnlyCollection<DatasetRecord> records,
        IReadOnlyCollection<string> numericColumns,
        CancellationToken cancellationToken)
    {
        var stats = numericColumns
            .Select(column =>
            {
                var values = records
                    .Select(record => record.Values.GetValueOrDefault(column))
                    .Where(value => DatasetValue.TryGetNumber(value, out _))
                    .Select(value =>
                    {
                        DatasetValue.TryGetNumber(value, out var number);
                        return number;
                    })
                    .ToArray();

                var mean = values.Length == 0 ? 0 : values.Average();
                var variance = values.Length == 0 ? 0 : values.Select(value => Math.Pow(value - mean, 2)).Average();

                return new
                {
                    Column = column,
                    Mean = mean,
                    StandardDeviation = Math.Sqrt(variance),
                    HasValues = values.Length > 0
                };
            })
            .Where(item => item.HasValues)
            .ToDictionary(item => item.Column, item => (item.Mean, item.StandardDeviation), StringComparer.OrdinalIgnoreCase);

        var result = records.Select(record =>
        {
            var values = new Dictionary<string, object?>(record.Values, StringComparer.OrdinalIgnoreCase);
            foreach (var column in numericColumns)
            {
                if (!stats.TryGetValue(column, out var stat) || !DatasetValue.TryGetNumber(values.GetValueOrDefault(column), out var number))
                {
                    continue;
                }

                values[column] = stat.StandardDeviation.Equals(0) ? 0 : (number - stat.Mean) / stat.StandardDeviation;
            }

            return new DatasetRecord(record.DatasetId, values);
        }).ToArray();

        return Task.FromResult<IReadOnlyCollection<DatasetRecord>>(result);
    }
}
