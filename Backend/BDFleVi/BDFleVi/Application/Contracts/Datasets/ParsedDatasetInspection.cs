using BDFleVi.Domain.Datasets;

namespace BDFleVi.Application.Contracts.Datasets;

public sealed record ParsedDatasetInspection(
    IReadOnlyCollection<DatasetColumn> Columns,
    int RecordCount);
