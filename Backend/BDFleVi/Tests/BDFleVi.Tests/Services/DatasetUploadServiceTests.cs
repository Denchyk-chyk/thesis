using System.Runtime.CompilerServices;
using BDFleVi.Application.Abstractions.Parsing;
using BDFleVi.Application.Abstractions.Repositories;
using BDFleVi.Application.Abstractions.Storage;
using BDFleVi.Application.Contracts.Datasets;
using BDFleVi.Application.Services;
using BDFleVi.Application.Validation;
using BDFleVi.Domain.Datasets;

namespace BDFleVi.Tests.Services;

public sealed class DatasetUploadServiceTests
{
    [Fact]
    public async Task UploadAsync_StoresRawFileAndPersistsRecordsInBatchesWithoutMaterializingParserResult()
    {
        var parser = new StreamingOnlyParser(recordCount: 1_005);
        var repository = new FakeDatasetRepository();
        var storage = new FakeDatasetStorage();
        var service = new DatasetUploadService(
            new DatasetValidator(),
            new FakeDatasetParserFactory(parser),
            repository,
            storage);

        var result = await service.UploadAsync(
            new DatasetUploadRequest(
                "user-1",
                "sample.csv",
                "text/csv",
                DatasetFileFormat.Csv,
                new NonSeekableReadStream("raw-content")),
            CancellationToken.None);

        Assert.False(parser.ParseAsyncCalled);
        Assert.Equal(2, storage.OpenReadCallCount);
        Assert.Equal(1_005, result.RecordCount);
        Assert.Equal([1_000, 5], repository.InsertBatchSizes);
        Assert.NotNull(repository.CreatedMetadata);
        Assert.Equal(1_005, repository.CreatedMetadata.RecordCount);
    }

    private sealed class FakeDatasetParserFactory : IDatasetParserFactory
    {
        private readonly IDatasetParser parser;

        public FakeDatasetParserFactory(IDatasetParser parser)
        {
            this.parser = parser;
        }

        public IDatasetParser Create(DatasetFileFormat format)
        {
            return parser;
        }
    }

    private sealed class StreamingOnlyParser : IDatasetParser
    {
        private readonly int recordCount;

        public StreamingOnlyParser(int recordCount)
        {
            this.recordCount = recordCount;
        }

        public DatasetFileFormat Format => DatasetFileFormat.Csv;

        public bool ParseAsyncCalled { get; private set; }

        public Task<ParsedDatasetInspection> InspectAsync(Stream content, CancellationToken cancellationToken)
        {
            return Task.FromResult(new ParsedDatasetInspection(
                [new DatasetColumn("value", DatasetColumnType.Number, false)],
                recordCount));
        }

        public async IAsyncEnumerable<DatasetRecord> ReadRecordsAsync(
            string datasetId,
            Stream content,
            [EnumeratorCancellation] CancellationToken cancellationToken)
        {
            for (var index = 0; index < recordCount; index++)
            {
                cancellationToken.ThrowIfCancellationRequested();
                yield return new DatasetRecord(
                    datasetId,
                    new Dictionary<string, object?> { ["value"] = index });
                await Task.Yield();
            }
        }

        public Task<ParsedDataset> ParseAsync(Stream content, CancellationToken cancellationToken)
        {
            ParseAsyncCalled = true;
            throw new InvalidOperationException("Upload should use streaming parser methods.");
        }
    }

    private sealed class FakeDatasetRepository : IDatasetRepository
    {
        public DatasetMetadata? CreatedMetadata { get; private set; }

        public List<int> InsertBatchSizes { get; } = [];

        public Task<DatasetMetadata?> GetMetadataAsync(string datasetId, CancellationToken cancellationToken)
        {
            throw new NotSupportedException();
        }

        public Task<IReadOnlyCollection<DatasetMetadata>> ListByOwnerAsync(
            string ownerId,
            CancellationToken cancellationToken)
        {
            throw new NotSupportedException();
        }

        public Task AddMetadataAsync(DatasetMetadata metadata, CancellationToken cancellationToken)
        {
            CreatedMetadata = metadata;
            return Task.CompletedTask;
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
            InsertBatchSizes.Add(records.Count);
            return Task.CompletedTask;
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
            return Task.CompletedTask;
        }
    }

    private sealed class FakeDatasetStorage : IDatasetStorage
    {
        private byte[] savedContent = [];

        public int OpenReadCallCount { get; private set; }

        public async Task<string> SaveAsync(
            string datasetId,
            string fileName,
            Stream content,
            CancellationToken cancellationToken)
        {
            await using var memory = new MemoryStream();
            await content.CopyToAsync(memory, cancellationToken);
            savedContent = memory.ToArray();
            return $"{datasetId}{Path.GetExtension(fileName)}";
        }

        public Task<Stream> OpenReadAsync(string storageKey, CancellationToken cancellationToken)
        {
            OpenReadCallCount++;
            Stream stream = new MemoryStream(savedContent);
            return Task.FromResult(stream);
        }

        public Task DeleteAsync(string storageKey, CancellationToken cancellationToken)
        {
            savedContent = [];
            return Task.CompletedTask;
        }
    }

    private sealed class NonSeekableReadStream : MemoryStream
    {
        public NonSeekableReadStream(string content)
            : base(System.Text.Encoding.UTF8.GetBytes(content))
        {
        }

        public override bool CanSeek => false;
    }
}
