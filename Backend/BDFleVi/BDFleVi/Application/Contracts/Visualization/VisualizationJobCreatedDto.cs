namespace BDFleVi.Application.Contracts.Visualization;

public sealed record VisualizationJobCreatedDto(
    string JobId,
    string Status,
    string StreamUrl);
