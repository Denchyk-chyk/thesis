namespace BDFleVi.Domain.Datasets;

public sealed record DatasetMetadata(
    string Id,
    string OwnerId,
    string FileName,
    DatasetFileFormat Format,
    string StorageKey,
    long SizeBytes,
    int RecordCount,
    IReadOnlyCollection<DatasetColumn> Columns,
    DatasetProcessingStatus Status,
    DateTimeOffset CreatedAt);
