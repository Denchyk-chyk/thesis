using BDFleVi.Domain.Datasets;

namespace BDFleVi.Application.Contracts.Datasets;

public sealed record DatasetColumnDto(
    string Name,
    DatasetColumnType Type,
    bool HasMissingValues);
