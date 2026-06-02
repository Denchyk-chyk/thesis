using BDFleVi.Application.Contracts.Preprocessing;
using BDFleVi.Application.Contracts.Visualization;

namespace BDFleVi.Application.Abstractions.Services;

public interface IVisualizationService
{
    Task<VisualizationPayloadDto> BuildPayloadAsync(
        string datasetId,
        PreprocessingOptionsDto options,
        CancellationToken cancellationToken);
}
