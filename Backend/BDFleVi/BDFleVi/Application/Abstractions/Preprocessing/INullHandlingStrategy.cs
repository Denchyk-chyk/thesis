using BDFleVi.Domain.Datasets;
using BDFleVi.Domain.Preprocessing;

namespace BDFleVi.Application.Abstractions.Preprocessing;

public interface INullHandlingStrategy
{
    NullHandlingMode Mode { get; }

    Task<IReadOnlyCollection<DatasetRecord>> ApplyAsync(
        IReadOnlyCollection<DatasetRecord> records,
        CancellationToken cancellationToken);
}
