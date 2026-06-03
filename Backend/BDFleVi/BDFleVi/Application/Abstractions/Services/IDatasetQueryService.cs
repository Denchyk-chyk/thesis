using BDFleVi.Application.Contracts.Datasets;

namespace BDFleVi.Application.Abstractions.Services;

/// <summary>
/// Provides read-oriented dataset queries for API endpoints.
/// </summary>
public interface IDatasetQueryService
{
    /// <summary>
    /// Gets a dataset summary by identifier.
    /// </summary>
    /// <param name="datasetId">Unique dataset identifier.</param>
    /// <param name="cancellationToken">Token used to cancel the operation.</param>
    /// <returns>The dataset summary when found; otherwise, <see langword="null" />.</returns>
    Task<DatasetSummaryDto?> GetAsync(string datasetId, CancellationToken cancellationToken);

    /// <summary>
    /// Lists dataset summaries for a specific owner.
    /// </summary>
    /// <param name="ownerId">Identifier of the dataset owner.</param>
    /// <param name="cancellationToken">Token used to cancel the operation.</param>
    /// <returns>Collection of dataset summaries.</returns>
    Task<IReadOnlyCollection<DatasetSummaryDto>> ListByOwnerAsync(string ownerId, CancellationToken cancellationToken);
}
