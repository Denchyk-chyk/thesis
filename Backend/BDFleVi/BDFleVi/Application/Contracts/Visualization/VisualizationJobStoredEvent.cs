namespace BDFleVi.Application.Contracts.Visualization;

public sealed record VisualizationJobStoredEvent(
    long Sequence,
    VisualizationStreamEventDto Event);
