using BDFleVi.Application.Contracts.Preprocessing;
using BDFleVi.Domain.Datasets;

namespace BDFleVi.Application.Abstractions.Preprocessing;

public interface IFilteringService
{
    Task<IReadOnlyCollection<DatasetRecord>> ApplyAsync(
        IReadOnlyCollection<DatasetRecord> records,
        IReadOnlyCollection<FilterRuleDto> filters,
        CancellationToken cancellationToken);
}
