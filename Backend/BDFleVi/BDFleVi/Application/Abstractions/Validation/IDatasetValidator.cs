using BDFleVi.Application.Contracts.Datasets;
using BDFleVi.Application.Contracts.Preprocessing;
using BDFleVi.Domain.Datasets;

namespace BDFleVi.Application.Abstractions.Validation;

/// <summary>
/// Validates dataset upload and preprocessing requests before they reach storage or processing pipelines.
/// </summary>
public interface IDatasetValidator
{
    /// <summary>
    /// Validates file type, size, and basic upload constraints.
    /// </summary>
    /// <param name="request">Dataset upload request to validate.</param>
    /// <param name="cancellationToken">Token used to cancel the operation.</param>
    Task ValidateUploadAsync(DatasetUploadRequest request, CancellationToken cancellationToken);

    /// <summary>
    /// Validates preprocessing and visualization options against the dataset schema.
    /// </summary>
    /// <param name="options">User-selected preprocessing and visualization options.</param>
    /// <param name="columns">Columns available in the selected dataset.</param>
    /// <param name="cancellationToken">Token used to cancel the operation.</param>
    Task ValidatePreprocessingAsync(
        PreprocessingOptionsDto options,
        IReadOnlyCollection<DatasetColumn> columns,
        CancellationToken cancellationToken);
}
