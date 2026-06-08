using BDFleVi.Application.Contracts.Visualization;

namespace BDFleVi.Application.Abstractions.Repositories;

public interface IVisualizationJobRepository
{
    Task AddAsync(VisualizationJobSnapshot job, CancellationToken cancellationToken);

    Task<VisualizationJobSnapshot?> GetAsync(string jobId, CancellationToken cancellationToken);

    Task<int> CountActiveByOwnerAsync(string ownerId, CancellationToken cancellationToken);

    Task<long> GetLastSequenceAsync(string jobId, CancellationToken cancellationToken);

    Task UpdateFromEventAsync(
        string jobId,
        VisualizationStreamEventDto streamEvent,
        CancellationToken cancellationToken);

    Task AppendEventAsync(
        string jobId,
        long sequence,
        VisualizationStreamEventDto streamEvent,
        CancellationToken cancellationToken);

    IAsyncEnumerable<VisualizationJobStoredEvent> StreamEventsAsync(
        string jobId,
        long afterSequence,
        CancellationToken cancellationToken);

    Task<long> DeleteTerminalJobsOlderThanAsync(
        DateTimeOffset cutoff,
        int maxJobs,
        CancellationToken cancellationToken);
}
