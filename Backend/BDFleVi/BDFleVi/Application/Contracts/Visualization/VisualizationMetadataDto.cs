namespace BDFleVi.Application.Contracts.Visualization;

public sealed record VisualizationMetadataDto(
    int SourceRecordCount,
    int RenderedPointCount,
    int BinSize,
    DateTimeOffset GeneratedAt);
