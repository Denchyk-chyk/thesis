namespace BDFleVi.Domain.Datasets;

public sealed record DatasetRecord(
    string DatasetId,
    IReadOnlyDictionary<string, object?> Values);
