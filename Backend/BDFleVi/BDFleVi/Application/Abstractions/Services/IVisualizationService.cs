using BDFleVi.Application.Contracts.Preprocessing;
using BDFleVi.Application.Contracts.Visualization;

namespace BDFleVi.Application.Abstractions.Services;

/// <summary>
/// Builds visualization-ready payloads from stored dataset records.
/// </summary>
public interface IVisualizationService
{
    /// <summary>
    /// Applies preprocessing options and returns a payload suitable for Apache ECharts.
    /// </summary>
    /// <param name="datasetId">Unique dataset identifier.</param>
    /// <param name="options">Preprocessing and chart mapping options.</param>
    /// <param name="cancellationToken">Token used to cancel the operation.</param>
    /// <returns>Visualization payload prepared for the frontend chart renderer.</returns>
    Task<VisualizationPayloadDto> BuildPayloadAsync(
        string datasetId,
        PreprocessingOptionsDto options,
        CancellationToken cancellationToken);
}
