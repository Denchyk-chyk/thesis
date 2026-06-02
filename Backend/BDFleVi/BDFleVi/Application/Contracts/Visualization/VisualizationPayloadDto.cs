namespace BDFleVi.Application.Contracts.Visualization;

public sealed record VisualizationPayloadDto(
    string DatasetId,
    IReadOnlyCollection<string> XAxis,
    IReadOnlyCollection<ChartSeriesDto> Series,
    VisualizationMetadataDto Metadata);
