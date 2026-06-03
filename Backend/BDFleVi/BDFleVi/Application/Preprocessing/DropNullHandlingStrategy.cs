using BDFleVi.Application.Abstractions.Preprocessing;
using BDFleVi.Domain.Datasets;
using BDFleVi.Domain.Preprocessing;

namespace BDFleVi.Application.Preprocessing;

public sealed class DropNullHandlingStrategy : INullHandlingStrategy
{
    public NullHandlingMode Mode => NullHandlingMode.Drop;

    public Task<IReadOnlyCollection<DatasetRecord>> ApplyAsync(
        IReadOnlyCollection<DatasetRecord> records,
        CancellationToken cancellationToken)
    {
        var filtered = records
            .Where(record => record.Values.Values.All(value => value is not null))
            .ToArray();

        return Task.FromResult<IReadOnlyCollection<DatasetRecord>>(filtered);
    }
}
