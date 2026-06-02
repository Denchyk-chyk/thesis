using BDFleVi.Domain.Datasets;

namespace BDFleVi.Application.Contracts.Datasets;

public sealed record DatasetSummaryDto(
    string Id,
    string FileName,
    DatasetFileFormat Format,
    int RecordCount,
    IReadOnlyCollection<DatasetColumnDto> Columns,
    DatasetProcessingStatus Status,
    DateTimeOffset CreatedAt);
