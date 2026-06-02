using BDFleVi.Domain.Datasets;

namespace BDFleVi.Application.Abstractions.Preprocessing;

public interface IBinnedAggregationStrategy
{
    Task<IReadOnlyCollection<DatasetRecord>> AggregateAsync(
        IReadOnlyCollection<DatasetRecord> records,
        string xAxisColumn,
        string yAxisColumn,
        int binSize,
        CancellationToken cancellationToken);
}
