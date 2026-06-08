namespace BDFleVi.Application.Contracts.Visualization;

public sealed record VisualizationPointDto(
    string X,
    double? Y)
{
    public IReadOnlyDictionary<string, double?> SeriesValues { get; init; } =
        new Dictionary<string, double?>(StringComparer.OrdinalIgnoreCase);
}
