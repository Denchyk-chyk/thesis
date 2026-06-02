using BDFleVi.Application.Contracts.Datasets;

namespace BDFleVi.Application.Abstractions.Services;

public interface IDatasetQueryService
{
    Task<DatasetSummaryDto?> GetAsync(string datasetId, CancellationToken cancellationToken);

    Task<IReadOnlyCollection<DatasetSummaryDto>> ListByOwnerAsync(string ownerId, CancellationToken cancellationToken);
}
