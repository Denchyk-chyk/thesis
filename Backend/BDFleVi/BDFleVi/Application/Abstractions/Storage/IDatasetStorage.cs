namespace BDFleVi.Application.Abstractions.Storage;

/// <summary>
/// Provides raw dataset file storage operations.
/// </summary>
public interface IDatasetStorage
{
    /// <summary>
    /// Saves an uploaded dataset file and returns a storage-specific key.
    /// </summary>
    /// <param name="datasetId">Unique dataset identifier.</param>
    /// <param name="fileName">Original uploaded file name.</param>
    /// <param name="content">File content stream.</param>
    /// <param name="cancellationToken">Token used to cancel the operation.</param>
    /// <returns>Storage key that can be used to read or delete the file later.</returns>
    Task<string> SaveAsync(string datasetId, string fileName, Stream content, CancellationToken cancellationToken);

    /// <summary>
    /// Opens a saved dataset file for reading.
    /// </summary>
    /// <param name="storageKey">Storage key returned by <see cref="SaveAsync" />.</param>
    /// <param name="cancellationToken">Token used to cancel the operation.</param>
    /// <returns>Readable stream for the saved file.</returns>
    Task<Stream> OpenReadAsync(string storageKey, CancellationToken cancellationToken);

    /// <summary>
    /// Deletes a saved dataset file.
    /// </summary>
    /// <param name="storageKey">Storage key of the file to delete.</param>
    /// <param name="cancellationToken">Token used to cancel the operation.</param>
    Task DeleteAsync(string storageKey, CancellationToken cancellationToken);
}
