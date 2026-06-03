using BDFleVi.Application.Contracts.Datasets;

namespace BDFleVi.Application.Abstractions.Validation;

/// <summary>
/// Validates dataset upload requests before storage and parsing.
/// </summary>
public interface IDatasetValidator
{
    /// <summary>
    /// Validates file type, size, and basic upload constraints.
    /// </summary>
    /// <param name="request">Dataset upload request to validate.</param>
    /// <param name="cancellationToken">Token used to cancel the operation.</param>
    Task ValidateUploadAsync(DatasetUploadRequest request, CancellationToken cancellationToken);
}
