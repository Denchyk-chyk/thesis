namespace BDFleVi.Application.Contracts.Visualization;

public sealed record ChartSeriesDto(
    string Name,
    string Type,
    IReadOnlyCollection<double?> Data);
