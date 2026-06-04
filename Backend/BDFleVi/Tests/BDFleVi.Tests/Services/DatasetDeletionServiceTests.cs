using System.Runtime.CompilerServices;
using BDFleVi.Application.Abstractions.Repositories;
using BDFleVi.Application.Abstractions.Storage;
using BDFleVi.Application.Errors;
using BDFleVi.Application.Services;
using BDFleVi.Domain.Datasets;

namespace BDFleVi.Tests.Services;

public sealed class DatasetDeletionServiceTests
{
    [Fact]
    public async Task DeleteAsync_RemovesRecordsMetadataAndRawFileForOwner()
    {
        var repository = new FakeDatasetRepository(ownerId: "owner-1");
        var storage = new FakeDatasetStorage();
        var service = new DatasetDeletionService(repository, storage);

        await service.DeleteAsync("dataset-1", "owner-1", CancellationToken.None);

        Assert.Equal("dataset-1", repository.DeletedDatasetId);
        Assert.Equal("dataset-1.csv", storage.DeletedStorageKey);
    }

    [Fact]
    public async Task DeleteAsync_ThrowsForbiddenForAnotherOwner()
    {
        var service = new DatasetDeletionService(
            new FakeDatasetRepository(ownerId: "owner-1"),
            new FakeDatasetStorage());

        var exception = await Assert.ThrowsAsync<ApiException>(() =>
            service.DeleteAsync("dataset-1", "owner-2", CancellationToken.None));

        Assert.Equal(ApiErrorCode.Forbidden, exception.Code);
        Assert.Equal(403, exception.StatusCode);
    }

    [Fact]
    public async Task DeleteAsync_ThrowsNotFoundForMissingDataset()
    {
        var service = new DatasetDeletionService(
            new FakeDatasetRepository(ownerId: "owner-1"),
            new FakeDatasetStorage());

        var exception = await Assert.ThrowsAsync<ApiException>(() =>
            service.DeleteAsync("missing", "owner-1", CancellationToken.None));

        Assert.Equal(ApiErrorCode.NotFound, exception.Code);
        Assert.Equal(404, exception.StatusCode);
    }

    private sealed class FakeDatasetRepository : IDatasetRepository
    {
        private readonly DatasetMetadata metadata;

        public FakeDatasetRepository(string ownerId)
        {
            metadata = new DatasetMetadata(
                "dataset-1",
                ownerId,
                "sample.csv",
                DatasetFileFormat.Csv,
                "dataset-1.csv",
                100,
                1,
                [new DatasetColumn("value", DatasetColumnType.Number, false)],
                DatasetProcessingStatus.Ready,
                DateTimeOffset.UtcNow);
        }

        public string? DeletedDatasetId { get; private set; }

        public Task<DatasetMetadata?> GetMetadataAsync(string datasetId, CancellationToken cancellationToken)
        {
            return Task.FromResult<DatasetMetadata?>(datasetId == metadata.Id ? metadata : null);
        }

        public Task<IReadOnlyCollection<DatasetMetadata>> ListByOwnerAsync(
            string ownerId,
            CancellationToken cancellationToken)
        {
            throw new NotSupportedException();
        }

        public Task AddMetadataAsync(DatasetMetadata metadata, CancellationToken cancellationToken)
        {
            throw new NotSupportedException();
        }

        public Task UpdateStatusAsync(
            string datasetId,
            DatasetProcessingStatus status,
            CancellationToken cancellationToken)
        {
            throw new NotSupportedException();
        }

        public Task AddRecordsAsync(
            string datasetId,
            IReadOnlyCollection<DatasetRecord> records,
            CancellationToken cancellationToken)
        {
            throw new NotSupportedException();
        }

        public Task<IReadOnlyCollection<DatasetRecord>> GetRecordsAsync(
            string datasetId,
            CancellationToken cancellationToken)
        {
            throw new NotSupportedException();
        }

        public async IAsyncEnumerable<DatasetRecord> StreamRecordsAsync(
            string datasetId,
            [EnumeratorCancellation] CancellationToken cancellationToken)
        {
            await Task.CompletedTask;
            yield break;
        }

        public Task DeleteAsync(string datasetId, CancellationToken cancellationToken)
        {
            DeletedDatasetId = datasetId;
            return Task.CompletedTask;
        }
    }

    private sealed class FakeDatasetStorage : IDatasetStorage
    {
        public string? DeletedStorageKey { get; private set; }

        public Task<string> SaveAsync(
            string datasetId,
            string fileName,
            Stream content,
            CancellationToken cancellationToken)
        {
            throw new NotSupportedException();
        }

        public Task<Stream> OpenReadAsync(string storageKey, CancellationToken cancellationToken)
        {
            throw new NotSupportedException();
        }

        public Task DeleteAsync(string storageKey, CancellationToken cancellationToken)
        {
            DeletedStorageKey = storageKey;
            return Task.CompletedTask;
        }
    }
}
