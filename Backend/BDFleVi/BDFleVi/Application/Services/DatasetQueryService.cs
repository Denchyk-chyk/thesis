using BDFleVi.Application.Abstractions.Repositories;
using BDFleVi.Application.Abstractions.Services;
using BDFleVi.Application.Contracts.Datasets;
using BDFleVi.Application.Mapping;

namespace BDFleVi.Application.Services;

public sealed class DatasetQueryService : IDatasetQueryService
{
    private readonly IDatasetRepository repository;

    public DatasetQueryService(IDatasetRepository repository)
    {
        this.repository = repository;
    }

    public async Task<DatasetSummaryDto?> GetAsync(string datasetId, CancellationToken cancellationToken)
    {
        var metadata = await repository.GetMetadataAsync(datasetId, cancellationToken);
        return metadata?.ToSummaryDto();
    }

    public async Task<IReadOnlyCollection<DatasetSummaryDto>> ListByOwnerAsync(
        string ownerId,
        CancellationToken cancellationToken)
    {
        var datasets = await repository.ListByOwnerAsync(ownerId, cancellationToken);
        return datasets.Select(dataset => dataset.ToSummaryDto()).ToArray();
    }
}
