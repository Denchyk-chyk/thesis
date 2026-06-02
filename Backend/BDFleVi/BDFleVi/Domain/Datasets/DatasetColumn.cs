namespace BDFleVi.Domain.Datasets;

public sealed record DatasetColumn(
    string Name,
    DatasetColumnType Type,
    bool HasMissingValues);
