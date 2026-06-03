using BDFleVi.Application.Contracts.Datasets;

namespace BDFleVi.Application.Abstractions.Storage;

/// <summary>
/// Defines a replaceable strategy for accepting and storing uploaded datasets.
/// </summary>
public interface IUploadStrategy
{
    /// <summary>
    /// Uploads a dataset using the strategy-specific storage mechanism.
    /// </summary>
    /// <param name="request">Dataset upload request.</param>
    /// <param name="cancellationToken">Token used to cancel the operation.</param>
    /// <returns>Information about the uploaded dataset.</returns>
    Task<DatasetUploadResult> UploadAsync(DatasetUploadRequest request, CancellationToken cancellationToken);
}
