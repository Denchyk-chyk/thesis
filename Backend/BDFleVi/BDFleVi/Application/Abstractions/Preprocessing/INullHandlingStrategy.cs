using BDFleVi.Domain.Datasets;
using BDFleVi.Domain.Preprocessing;

namespace BDFleVi.Application.Abstractions.Preprocessing;

/// <summary>
/// Defines a replaceable strategy for handling missing dataset values.
/// </summary>
public interface INullHandlingStrategy
{
    /// <summary>
    /// Gets the null-handling mode implemented by this strategy.
    /// </summary>
    NullHandlingMode Mode { get; }

    /// <summary>
    /// Applies the strategy to the provided records.
    /// </summary>
    /// <param name="records">Dataset records that may contain missing values.</param>
    /// <param name="cancellationToken">Token used to cancel the operation.</param>
    /// <returns>Records after missing-value handling.</returns>
    Task<IReadOnlyCollection<DatasetRecord>> ApplyAsync(
        IReadOnlyCollection<DatasetRecord> records,
        CancellationToken cancellationToken);
}
