using BDFleVi.Application.Abstractions.Preprocessing;
using BDFleVi.Domain.Datasets;
using BDFleVi.Domain.Preprocessing;

namespace BDFleVi.Application.Preprocessing;

public sealed class InterpolateNullHandlingStrategy : INullHandlingStrategy
{
    public NullHandlingMode Mode => NullHandlingMode.Interpolate;

    public Task<IReadOnlyCollection<DatasetRecord>> ApplyAsync(
        IReadOnlyCollection<DatasetRecord> records,
        CancellationToken cancellationToken)
    {
        cancellationToken.ThrowIfCancellationRequested();

        var result = CopyRecords(records);
        var columns = result.SelectMany(record => record.Values.Keys).Distinct(StringComparer.OrdinalIgnoreCase).ToArray();
        foreach (var column in columns)
        {
            cancellationToken.ThrowIfCancellationRequested();
            InterpolateColumn(result, column);
        }

        return Task.FromResult<IReadOnlyCollection<DatasetRecord>>(result);
    }

    private static DatasetRecord[] CopyRecords(IReadOnlyCollection<DatasetRecord> records)
    {
        return records
            .Select(record => new DatasetRecord(
                record.DatasetId,
                new Dictionary<string, object?>(record.Values, StringComparer.OrdinalIgnoreCase)))
            .ToArray();
    }

    private static void InterpolateColumn(IReadOnlyList<DatasetRecord> records, string column)
    {
        var knownPoints = GetKnownNumericPoints(records, column);
        for (var index = 0; index < knownPoints.Length - 1; index++)
        {
            FillGap(records, column, knownPoints[index], knownPoints[index + 1]);
        }
    }

    private static (int Index, double Value)[] GetKnownNumericPoints(IReadOnlyList<DatasetRecord> records, string column)
    {
        return records
            .Select((record, index) => (
                Index: index,
                HasNumber: DatasetValue.TryGetNumber(record.Values.GetValueOrDefault(column), out var value),
                Value: value))
            .Where(point => point.HasNumber)
            .Select(point => (point.Index, point.Value))
            .ToArray();
    }

    private static void FillGap(
        IReadOnlyList<DatasetRecord> records,
        string column,
        (int Index, double Value) previous,
        (int Index, double Value) next)
    {
        for (var index = previous.Index + 1; index < next.Index; index++)
        {
            if (!IsMissing(records[index], column))
            {
                continue;
            }

            ((Dictionary<string, object?>)records[index].Values)[column] = InterpolateValue(index, previous, next);
        }
    }

    private static double InterpolateValue(
        int currentIndex,
        (int Index, double Value) previous,
        (int Index, double Value) next)
    {
        // Linear interpolation: y = y1 + ((i - i1) * (y2 - y1) / (i2 - i1)).
        return previous.Value + ((currentIndex - previous.Index) * (next.Value - previous.Value) / (next.Index - previous.Index));
    }

    private static bool IsMissing(DatasetRecord record, string column)
    {
        return !record.Values.TryGetValue(column, out var value) || value is null;
    }
}
