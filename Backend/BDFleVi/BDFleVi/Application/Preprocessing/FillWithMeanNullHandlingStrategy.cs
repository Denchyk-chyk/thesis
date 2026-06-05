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
        cancellationToken.ThrowIfCancellationRequested();

        var columns = GetColumns(records);
        var means = CalculateColumnMeans(records, columns);
        var result = records
            .Select(record => FillMissingValues(record, columns, means))
            .ToArray();

        return Task.FromResult<IReadOnlyCollection<DatasetRecord>>(result);
    }

    private static string[] GetColumns(IReadOnlyCollection<DatasetRecord> records)
    {
        return records.SelectMany(record => record.Values.Keys).Distinct(StringComparer.OrdinalIgnoreCase).ToArray();
    }

    private static Dictionary<string, double> CalculateColumnMeans(
        IReadOnlyCollection<DatasetRecord> records,
        IReadOnlyCollection<string> columns)
    {
        return columns
            .Select(column => (Column: column, Values: GetNumericColumnValues(records, column)))
            .Where(item => item.Values.Length > 0)
            .ToDictionary(item => item.Column, item => CalculateMean(item.Values), StringComparer.OrdinalIgnoreCase);
    }

    private static double[] GetNumericColumnValues(IReadOnlyCollection<DatasetRecord> records, string column)
    {
        return records
            .Select(record => record.Values.GetValueOrDefault(column))
            .Where(value => DatasetValue.TryGetNumber(value, out _))
            .Select(value => DatasetValue.GetNumber(value))
            .ToArray();
    }

    private static double CalculateMean(IReadOnlyCollection<double> values)
    {
        // Arithmetic mean: mean = sum(valid numeric values) / count(valid numeric values).
        return values.Sum() / values.Count;
    }

    private static DatasetRecord FillMissingValues(
        DatasetRecord record,
        IReadOnlyCollection<string> columns,
        IReadOnlyDictionary<string, double> means)
    {
        var values = new Dictionary<string, object?>(record.Values, StringComparer.OrdinalIgnoreCase);
        foreach (var column in columns)
        {
            if (IsMissing(values, column) && means.TryGetValue(column, out var mean))
            {
                values[column] = mean;
            }
        }

        return new DatasetRecord(record.DatasetId, values);
    }

    private static bool IsMissing(IReadOnlyDictionary<string, object?> values, string column)
    {
        return !values.TryGetValue(column, out var value) || value is null;
    }
}
