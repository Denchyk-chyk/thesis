using BDFleVi.Domain.Datasets;

namespace BDFleVi.Application.Abstractions.Repositories;

public interface IDatasetRepository
{
    Task<DatasetMetadata?> GetMetadataAsync(string datasetId, CancellationToken cancellationToken);

    Task<IReadOnlyCollection<DatasetMetadata>> ListByOwnerAsync(string ownerId, CancellationToken cancellationToken);

    Task AddMetadataAsync(DatasetMetadata metadata, CancellationToken cancellationToken);

    Task UpdateStatusAsync(string datasetId, DatasetProcessingStatus status, CancellationToken cancellationToken);

    Task AddRecordsAsync(string datasetId, IReadOnlyCollection<DatasetRecord> records, CancellationToken cancellationToken);

    Task<IReadOnlyCollection<DatasetRecord>> GetRecordsAsync(string datasetId, CancellationToken cancellationToken);
}
