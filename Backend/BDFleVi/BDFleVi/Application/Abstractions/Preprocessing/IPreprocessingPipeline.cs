using BDFleVi.Application.Contracts.Preprocessing;
using BDFleVi.Domain.Datasets;

namespace BDFleVi.Application.Abstractions.Preprocessing;

public interface IPreprocessingPipeline
{
    Task<IReadOnlyCollection<DatasetRecord>> ProcessAsync(
        IReadOnlyCollection<DatasetRecord> records,
        PreprocessingOptionsDto options,
        CancellationToken cancellationToken);
}
