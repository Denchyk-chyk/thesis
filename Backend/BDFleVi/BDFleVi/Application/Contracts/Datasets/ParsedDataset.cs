using BDFleVi.Domain.Datasets;

namespace BDFleVi.Application.Contracts.Datasets;

public sealed record ParsedDataset(
    IReadOnlyCollection<DatasetColumn> Columns,
    IReadOnlyCollection<DatasetRecord> Records);
