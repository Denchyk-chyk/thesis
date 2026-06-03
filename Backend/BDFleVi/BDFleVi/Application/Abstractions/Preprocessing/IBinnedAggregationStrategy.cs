using BDFleVi.Domain.Datasets;

namespace BDFleVi.Application.Abstractions.Preprocessing;

/// <summary>
/// Reduces dense point clouds into interval-based aggregates for browser-friendly rendering.
/// </summary>
public interface IBinnedAggregationStrategy
{
    /// <summary>
    /// Aggregates records by bins using selected axis columns.
    /// </summary>
    /// <param name="records">Dataset records to aggregate.</param>
    /// <param name="xAxisColumn">Column used as the x-axis dimension.</param>
    /// <param name="yAxisColumn">Column used as the y-axis metric.</param>
    /// <param name="binSize">Number of source records or units grouped into one bin.</param>
    /// <param name="cancellationToken">Token used to cancel the operation.</param>
    /// <returns>Aggregated records with reduced point count.</returns>
    Task<IReadOnlyCollection<DatasetRecord>> AggregateAsync(
        IReadOnlyCollection<DatasetRecord> records,
        string xAxisColumn,
        string yAxisColumn,
        int binSize,
        CancellationToken cancellationToken);
}
