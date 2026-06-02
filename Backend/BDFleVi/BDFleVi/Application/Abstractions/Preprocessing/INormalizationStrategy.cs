using BDFleVi.Domain.Datasets;
using BDFleVi.Domain.Preprocessing;

namespace BDFleVi.Application.Abstractions.Preprocessing;

public interface INormalizationStrategy
{
    NormalizationMode Mode { get; }

    Task<IReadOnlyCollection<DatasetRecord>> ApplyAsync(
        IReadOnlyCollection<DatasetRecord> records,
        IReadOnlyCollection<string> numericColumns,
        CancellationToken cancellationToken);
}
