using BDFleVi.Application.Contracts.Visualization;

namespace BDFleVi.Application.Abstractions.Services;

public interface IVisualizationJobService
{
    Task<VisualizationJobSnapshot> GetAsync(
        string jobId,
        string ownerId,
        CancellationToken cancellationToken);

    Task<VisualizationJobCreatedDto> CreateAsync(
        string ownerId,
        CreateVisualizationJobRequest request,
        CancellationToken cancellationToken);

    Task<VisualizationJobSnapshot> CancelAsync(
        string jobId,
        string ownerId,
        CancellationToken cancellationToken);

    IAsyncEnumerable<VisualizationStreamEventDto> StreamAsync(
        string jobId,
        string ownerId,
        CancellationToken cancellationToken);
}
