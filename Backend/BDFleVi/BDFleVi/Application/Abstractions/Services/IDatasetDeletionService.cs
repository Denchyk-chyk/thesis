namespace BDFleVi.Application.Abstractions.Services;

/// <summary>
/// Coordinates deletion of dataset metadata, parsed records, and raw stored files.
/// </summary>
public interface IDatasetDeletionService
{
    /// <summary>
    /// Deletes a dataset owned by the specified user.
    /// </summary>
    /// <param name="datasetId">Unique dataset identifier.</param>
    /// <param name="ownerId">Identifier of the dataset owner.</param>
    /// <param name="cancellationToken">Token used to cancel the operation.</param>
    Task DeleteAsync(string datasetId, string ownerId, CancellationToken cancellationToken);
}
