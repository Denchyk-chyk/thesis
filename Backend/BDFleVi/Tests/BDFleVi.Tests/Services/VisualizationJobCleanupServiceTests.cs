using System.Runtime.CompilerServices;
using BDFleVi.Application.Abstractions.Repositories;
using BDFleVi.Application.Contracts.Visualization;
using BDFleVi.Application.Services;
using BDFleVi.Options;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging.Abstractions;
using Microsoft.Extensions.Options;

namespace BDFleVi.Tests.Services;

public sealed class VisualizationJobCleanupServiceTests
{
    [Fact]
    public async Task CleanupOnceAsync_DeletesExpiredTerminalJobsUsingConfiguredBatchSize()
    {
        var repository = new FakeVisualizationJobRepository(deletedCount: 12);
        var service = CreateService(repository, new VisualizationJobOptions
        {
            RetentionDays = 14,
            CleanupBatchSize = 25
        });

        var deletedCount = await service.CleanupOnceAsync(CancellationToken.None);

        Assert.Equal(12, deletedCount);
        Assert.Equal(1, repository.DeleteTerminalJobsOlderThanCallCount);
        Assert.Equal(25, repository.LastMaxJobs);
        Assert.True(repository.LastCutoff <= DateTimeOffset.UtcNow.AddDays(-14));
        Assert.True(repository.LastCutoff > DateTimeOffset.UtcNow.AddDays(-15));
    }

    [Fact]
    public async Task CleanupOnceAsync_ClampsBatchSizeToOne()
    {
        var repository = new FakeVisualizationJobRepository(deletedCount: 1);
        var service = CreateService(repository, new VisualizationJobOptions
        {
            RetentionDays = 7,
            CleanupBatchSize = 0
        });

        await service.CleanupOnceAsync(CancellationToken.None);

        Assert.Equal(1, repository.LastMaxJobs);
    }

    [Fact]
    public async Task CleanupOnceAsync_DoesNothingWhenRetentionIsDisabled()
    {
        var repository = new FakeVisualizationJobRepository(deletedCount: 1);
        var service = CreateService(repository, new VisualizationJobOptions
        {
            RetentionDays = 0
        });

        var deletedCount = await service.CleanupOnceAsync(CancellationToken.None);

        Assert.Equal(0, deletedCount);
        Assert.Equal(0, repository.DeleteTerminalJobsOlderThanCallCount);
    }

    private static VisualizationJobCleanupService CreateService(
        IVisualizationJobRepository repository,
        VisualizationJobOptions options)
    {
        var services = new ServiceCollection();
        services.AddSingleton(repository);
        var provider = services.BuildServiceProvider();

        return new VisualizationJobCleanupService(
            provider.GetRequiredService<IServiceScopeFactory>(),
            NullLogger<VisualizationJobCleanupService>.Instance,
            Microsoft.Extensions.Options.Options.Create(options));
    }

    private sealed class FakeVisualizationJobRepository : IVisualizationJobRepository
    {
        private readonly long deletedCount;

        public FakeVisualizationJobRepository(long deletedCount)
        {
            this.deletedCount = deletedCount;
        }

        public int DeleteTerminalJobsOlderThanCallCount { get; private set; }

        public DateTimeOffset LastCutoff { get; private set; }

        public int LastMaxJobs { get; private set; }

        public Task AddAsync(VisualizationJobSnapshot job, CancellationToken cancellationToken)
        {
            throw new NotSupportedException();
        }

        public Task<VisualizationJobSnapshot?> GetAsync(string jobId, CancellationToken cancellationToken)
        {
            throw new NotSupportedException();
        }

        public Task<int> CountActiveByOwnerAsync(string ownerId, CancellationToken cancellationToken)
        {
            throw new NotSupportedException();
        }

        public Task<long> GetLastSequenceAsync(string jobId, CancellationToken cancellationToken)
        {
            throw new NotSupportedException();
        }

        public Task UpdateFromEventAsync(
            string jobId,
            VisualizationStreamEventDto streamEvent,
            CancellationToken cancellationToken)
        {
            throw new NotSupportedException();
        }

        public Task AppendEventAsync(
            string jobId,
            long sequence,
            VisualizationStreamEventDto streamEvent,
            CancellationToken cancellationToken)
        {
            throw new NotSupportedException();
        }

        public async IAsyncEnumerable<VisualizationJobStoredEvent> StreamEventsAsync(
            string jobId,
            long afterSequence,
            [EnumeratorCancellation] CancellationToken cancellationToken)
        {
            await Task.CompletedTask;
            yield break;
        }

        public Task<long> DeleteTerminalJobsOlderThanAsync(
            DateTimeOffset cutoff,
            int maxJobs,
            CancellationToken cancellationToken)
        {
            DeleteTerminalJobsOlderThanCallCount++;
            LastCutoff = cutoff;
            LastMaxJobs = maxJobs;
            return Task.FromResult(deletedCount);
        }
    }
}
