using BDFleVi.Domain.Datasets;
using BDFleVi.Domain.Preprocessing;

namespace BDFleVi.Application.Abstractions.Preprocessing;

/// <summary>
/// Defines a replaceable strategy for normalizing numeric dataset values.
/// </summary>
public interface INormalizationStrategy
{
    /// <summary>
    /// Gets the normalization mode implemented by this strategy.
    /// </summary>
    NormalizationMode Mode { get; }

    /// <summary>
    /// Applies normalization to selected numeric columns.
    /// </summary>
    /// <param name="records">Dataset records to normalize.</param>
    /// <param name="numericColumns">Columns that should be treated as numeric values.</param>
    /// <param name="cancellationToken">Token used to cancel the operation.</param>
    /// <returns>Records after numeric normalization.</returns>
    Task<IReadOnlyCollection<DatasetRecord>> ApplyAsync(
        IReadOnlyCollection<DatasetRecord> records,
        IReadOnlyCollection<string> numericColumns,
        CancellationToken cancellationToken);
}
