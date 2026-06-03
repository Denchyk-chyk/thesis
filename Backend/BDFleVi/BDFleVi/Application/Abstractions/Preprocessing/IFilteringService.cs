using BDFleVi.Application.Contracts.Preprocessing;
using BDFleVi.Domain.Datasets;

namespace BDFleVi.Application.Abstractions.Preprocessing;

/// <summary>
/// Applies user-selected filtering rules to dataset records.
/// </summary>
public interface IFilteringService
{
    /// <summary>
    /// Filters records according to the provided rule set.
    /// </summary>
    /// <param name="records">Dataset records to filter.</param>
    /// <param name="filters">Filtering rules selected by the user.</param>
    /// <param name="cancellationToken">Token used to cancel the operation.</param>
    /// <returns>Records that satisfy the provided filters.</returns>
    Task<IReadOnlyCollection<DatasetRecord>> ApplyAsync(
        IReadOnlyCollection<DatasetRecord> records,
        IReadOnlyCollection<FilterRuleDto> filters,
        CancellationToken cancellationToken);
}
