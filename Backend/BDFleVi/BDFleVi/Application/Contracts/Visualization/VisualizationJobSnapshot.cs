namespace BDFleVi.Application.Contracts.Visualization;

public sealed record VisualizationJobSnapshot(
    string Id,
    string OwnerId,
    string DatasetId,
    string Status,
    string Stage,
    int? ProgressPercent,
    int ProcessedRecords,
    int? TotalRecords,
    string? Error,
    DateTimeOffset CreatedAt,
    DateTimeOffset? CompletedAt);
