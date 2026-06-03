using BDFleVi.Application.Abstractions.Repositories;
using BDFleVi.Application.Abstractions.Services;
using BDFleVi.Application.Abstractions.Storage;
using BDFleVi.Application.Errors;

namespace BDFleVi.Application.Services;

public sealed class DatasetDeletionService : IDatasetDeletionService
{
    private readonly IDatasetRepository repository;
    private readonly IDatasetStorage storage;

    public DatasetDeletionService(IDatasetRepository repository, IDatasetStorage storage)
    {
        this.repository = repository;
        this.storage = storage;
    }

    public async Task DeleteAsync(string datasetId, string ownerId, CancellationToken cancellationToken)
    {
        var metadata = await repository.GetMetadataAsync(datasetId, cancellationToken);
        if (metadata is null)
        {
            throw ApiException.NotFound("Dataset was not found.");
        }

        if (!string.Equals(metadata.OwnerId, ownerId, StringComparison.Ordinal))
        {
            throw ApiException.Forbidden("Dataset belongs to another user.");
        }

        await repository.DeleteAsync(datasetId, cancellationToken);
        await storage.DeleteAsync(metadata.StorageKey, cancellationToken);
    }
}
