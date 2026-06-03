using BDFleVi.Application.Contracts.Preprocessing;
using BDFleVi.Domain.Datasets;

namespace BDFleVi.Application.Abstractions.Preprocessing;

/// <summary>
/// Coordinates filtering, null handling, normalization, and aggregation of dataset records.
/// </summary>
public interface IPreprocessingPipeline
{
    /// <summary>
    /// Processes dataset records according to the selected preprocessing options.
    /// </summary>
    /// <param name="records">Source dataset records.</param>
    /// <param name="options">Preprocessing options selected by the user.</param>
    /// <param name="cancellationToken">Token used to cancel the operation.</param>
    /// <returns>Processed records ready for visualization mapping.</returns>
    Task<IReadOnlyCollection<DatasetRecord>> ProcessAsync(
        IReadOnlyCollection<DatasetRecord> records,
        PreprocessingOptionsDto options,
        CancellationToken cancellationToken);
}
