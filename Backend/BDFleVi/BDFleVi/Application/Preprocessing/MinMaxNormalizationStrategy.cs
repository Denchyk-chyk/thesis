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
        cancellationToken.ThrowIfCancellationRequested();

        var ranges = CalculateRanges(records, numericColumns);
        var result = records.Select(record => NormalizeRecord(record, numericColumns, ranges)).ToArray();

        return Task.FromResult<IReadOnlyCollection<DatasetRecord>>(result);
    }

    private static Dictionary<string, (double Min, double Max)> CalculateRanges(
        IReadOnlyCollection<DatasetRecord> records,
        IReadOnlyCollection<string> numericColumns)
    {
        return numericColumns
            .Select(column => (Column: column, Values: GetNumericColumnValues(records, column)))
            .Where(item => item.Values.Length > 0)
            .ToDictionary(
                item => item.Column,
                item => (Min: item.Values.Min(), Max: item.Values.Max()),
                StringComparer.OrdinalIgnoreCase);
    }

    private static double[] GetNumericColumnValues(IReadOnlyCollection<DatasetRecord> records, string column)
    {
        return records
            .Select(record => record.Values.GetValueOrDefault(column))
            .Where(value => DatasetValue.TryGetNumber(value, out _))
            .Select(value => DatasetValue.GetNumber(value))
            .ToArray();
    }

    private static DatasetRecord NormalizeRecord(
        DatasetRecord record,
        IReadOnlyCollection<string> numericColumns,
        IReadOnlyDictionary<string, (double Min, double Max)> ranges)
    {
        var values = new Dictionary<string, object?>(record.Values, StringComparer.OrdinalIgnoreCase);
        foreach (var column in numericColumns)
        {
            if (!ranges.TryGetValue(column, out var range) || !DatasetValue.TryGetNumber(values.GetValueOrDefault(column), out var number))
            {
                continue;
            }

            values[column] = Normalize(number, range);
        }

        return new DatasetRecord(record.DatasetId, values);
    }

    private static double Normalize(double value, (double Min, double Max) range)
    {
        if (range.Max.Equals(range.Min))
        {
            return 0;
        }

        // Min-max normalization: x' = (x - min) / (max - min).
        return (value - range.Min) / (range.Max - range.Min);
    }
}
