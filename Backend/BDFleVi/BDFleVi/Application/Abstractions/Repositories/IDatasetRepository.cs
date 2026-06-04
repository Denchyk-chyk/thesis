using BDFleVi.Domain.Datasets;

namespace BDFleVi.Application.Abstractions.Repositories;

/// <summary>
/// Provides persistence operations for dataset metadata and parsed dataset records.
/// </summary>
public interface IDatasetRepository
{
    /// <summary>
    /// Gets metadata for a single dataset.
    /// </summary>
    /// <param name="datasetId">Unique dataset identifier.</param>
    /// <param name="cancellationToken">Token used to cancel the operation.</param>
    /// <returns>The dataset metadata when found; otherwise, <see langword="null" />.</returns>
    Task<DatasetMetadata?> GetMetadataAsync(string datasetId, CancellationToken cancellationToken);

    /// <summary>
    /// Lists dataset metadata records that belong to a specific owner.
    /// </summary>
    /// <param name="ownerId">Identifier of the dataset owner.</param>
    /// <param name="cancellationToken">Token used to cancel the operation.</param>
    /// <returns>Collection of matching dataset metadata records.</returns>
    Task<IReadOnlyCollection<DatasetMetadata>> ListByOwnerAsync(string ownerId, CancellationToken cancellationToken);

    /// <summary>
    /// Adds metadata for a newly uploaded dataset.
    /// </summary>
    /// <param name="metadata">Dataset metadata to persist.</param>
    /// <param name="cancellationToken">Token used to cancel the operation.</param>
    Task AddMetadataAsync(DatasetMetadata metadata, CancellationToken cancellationToken);

    /// <summary>
    /// Updates the processing status of an existing dataset.
    /// </summary>
    /// <param name="datasetId">Unique dataset identifier.</param>
    /// <param name="status">New processing status.</param>
    /// <param name="cancellationToken">Token used to cancel the operation.</param>
    Task UpdateStatusAsync(string datasetId, DatasetProcessingStatus status, CancellationToken cancellationToken);

    /// <summary>
    /// Adds a batch of parsed records for a dataset.
    /// </summary>
    /// <param name="datasetId">Unique dataset identifier.</param>
    /// <param name="records">Parsed record batch to persist.</param>
    /// <param name="cancellationToken">Token used to cancel the operation.</param>
    Task AddRecordsAsync(string datasetId, IReadOnlyCollection<DatasetRecord> records, CancellationToken cancellationToken);

    /// <summary>
    /// Gets all parsed records for a dataset.
    /// </summary>
    /// <param name="datasetId">Unique dataset identifier.</param>
    /// <param name="cancellationToken">Token used to cancel the operation.</param>
    /// <returns>Collection of dataset records.</returns>
    Task<IReadOnlyCollection<DatasetRecord>> GetRecordsAsync(string datasetId, CancellationToken cancellationToken);

    /// <summary>
    /// Streams parsed records for a dataset without materializing the full record set in memory.
    /// </summary>
    /// <param name="datasetId">Unique dataset identifier.</param>
    /// <param name="cancellationToken">Token used to cancel the operation.</param>
    /// <returns>Asynchronous sequence of dataset records.</returns>
    IAsyncEnumerable<DatasetRecord> StreamRecordsAsync(string datasetId, CancellationToken cancellationToken);

    /// <summary>
    /// Deletes dataset metadata and all parsed records for a dataset.
    /// </summary>
    /// <param name="datasetId">Unique dataset identifier.</param>
    /// <param name="cancellationToken">Token used to cancel the operation.</param>
    Task DeleteAsync(string datasetId, CancellationToken cancellationToken);
}
