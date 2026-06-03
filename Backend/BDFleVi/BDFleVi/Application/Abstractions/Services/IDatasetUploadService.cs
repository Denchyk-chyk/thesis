using BDFleVi.Application.Contracts.Datasets;

namespace BDFleVi.Application.Abstractions.Services;

/// <summary>
/// Coordinates validation, parsing, storage, and metadata persistence for dataset uploads.
/// </summary>
public interface IDatasetUploadService
{
    /// <summary>
    /// Uploads a dataset and returns the created dataset summary.
    /// </summary>
    /// <param name="request">Dataset upload request.</param>
    /// <param name="cancellationToken">Token used to cancel the operation.</param>
    /// <returns>Information about the uploaded dataset.</returns>
    Task<DatasetUploadResult> UploadAsync(DatasetUploadRequest request, CancellationToken cancellationToken);
}
