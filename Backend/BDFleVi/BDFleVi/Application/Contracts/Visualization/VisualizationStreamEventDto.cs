namespace BDFleVi.Application.Contracts.Visualization;

public sealed record VisualizationStreamEventDto(
    string Type,
    string JobId,
    string Status,
    string Stage,
    int? ProgressPercent,
    int ProcessedRecords,
    int? TotalRecords,
    VisualizationPointDto? Point,
    VisualizationMetadataDto? Metadata,
    string? Error);
