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
        var result = records
            .Select(record => new DatasetRecord(
                record.DatasetId,
                new Dictionary<string, object?>(record.Values, StringComparer.OrdinalIgnoreCase)))
            .ToArray();

        var columns = result.SelectMany(record => record.Values.Keys).Distinct(StringComparer.OrdinalIgnoreCase).ToArray();
        foreach (var column in columns)
        {
            object? lastSeen = null;

            foreach (var record in result)
            {
                if (record.Values.TryGetValue(column, out var value) && value is not null)
                {
                    lastSeen = value;
                    continue;
                }

                if (lastSeen is not null)
                {
                    ((Dictionary<string, object?>)record.Values)[column] = lastSeen;
                }
            }
        }

        return Task.FromResult<IReadOnlyCollection<DatasetRecord>>(result);
    }
}
