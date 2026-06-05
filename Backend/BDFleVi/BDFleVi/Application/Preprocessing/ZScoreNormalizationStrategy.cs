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
        cancellationToken.ThrowIfCancellationRequested();

        var stats = CalculateStatistics(records, numericColumns);
        var result = records.Select(record => NormalizeRecord(record, numericColumns, stats)).ToArray();

        return Task.FromResult<IReadOnlyCollection<DatasetRecord>>(result);
    }

    private static Dictionary<string, (double Mean, double StandardDeviation)> CalculateStatistics(
        IReadOnlyCollection<DatasetRecord> records,
        IReadOnlyCollection<string> numericColumns)
    {
        return numericColumns
            .Select(column => (Column: column, Values: GetNumericColumnValues(records, column)))
            .Where(item => item.Values.Length > 0)
            .ToDictionary(
                item => item.Column,
                item => (Mean: CalculateMean(item.Values), StandardDeviation: CalculateStandardDeviation(item.Values)),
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

    private static double CalculateMean(IReadOnlyCollection<double> values)
    {
        // Arithmetic mean: mean = sum(valid numeric values) / count(valid numeric values).
        return values.Sum() / values.Count;
    }

    private static double CalculateStandardDeviation(IReadOnlyCollection<double> values)
    {
        var mean = CalculateMean(values);
        var variance = CalculatePopulationVariance(values, mean);

        // Population standard deviation: standardDeviation = sqrt(variance).
        return Math.Sqrt(variance);
    }

    private static double CalculatePopulationVariance(IReadOnlyCollection<double> values, double mean)
    {
        // Population variance: variance = sum((x - mean)^2) / count(values).
        return values.Sum(value => Math.Pow(value - mean, 2)) / values.Count;
    }

    private static DatasetRecord NormalizeRecord(
        DatasetRecord record,
        IReadOnlyCollection<string> numericColumns,
        IReadOnlyDictionary<string, (double Mean, double StandardDeviation)> stats)
    {
        var values = new Dictionary<string, object?>(record.Values, StringComparer.OrdinalIgnoreCase);
        foreach (var column in numericColumns)
        {
            if (!stats.TryGetValue(column, out var stat) || !DatasetValue.TryGetNumber(values.GetValueOrDefault(column), out var number))
            {
                continue;
            }

            values[column] = Normalize(number, stat);
        }

        return new DatasetRecord(record.DatasetId, values);
    }

    private static double Normalize(double value, (double Mean, double StandardDeviation) stat)
    {
        if (stat.StandardDeviation.Equals(0))
        {
            return 0;
        }

        // Z-score normalization: z = (x - mean) / standardDeviation.
        return (value - stat.Mean) / stat.StandardDeviation;
    }
}
