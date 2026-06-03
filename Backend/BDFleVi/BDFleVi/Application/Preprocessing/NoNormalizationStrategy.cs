using BDFleVi.Application.Abstractions.Preprocessing;
using BDFleVi.Domain.Datasets;
using BDFleVi.Domain.Preprocessing;

namespace BDFleVi.Application.Preprocessing;

public sealed class NoNormalizationStrategy : INormalizationStrategy
{
    public NormalizationMode Mode => NormalizationMode.None;

    public Task<IReadOnlyCollection<DatasetRecord>> ApplyAsync(
        IReadOnlyCollection<DatasetRecord> records,
        IReadOnlyCollection<string> numericColumns,
        CancellationToken cancellationToken)
    {
        return Task.FromResult(records);
    }
}
