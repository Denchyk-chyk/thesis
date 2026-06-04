using BDFleVi.Application.Abstractions.Preprocessing;
using BDFleVi.Application.Abstractions.Repositories;
using BDFleVi.Application.Abstractions.Visualization;
using BDFleVi.Application.Contracts.Preprocessing;
using BDFleVi.Application.Contracts.Visualization;
using BDFleVi.Application.Errors;
using BDFleVi.Application.Services;
using BDFleVi.Application.Validation;
using BDFleVi.Domain.Datasets;
using BDFleVi.Domain.Preprocessing;

namespace BDFleVi.Tests.Services;

public sealed class VisualizationServiceTests
{
    [Fact]
    public async Task BuildPayloadAsync_ThrowsNotFoundForMissingDataset()
    {
        var repository = new FakeDatasetRepository(metadata: null);
        var service = CreateService(repository);

        var exception = await Assert.ThrowsAsync<ApiException>(() =>
            service.BuildPayloadAsync("missing", ValidOptions(), CancellationToken.None));

        Assert.Equal(ApiErrorCode.NotFound, exception.Code);
        Assert.Equal(404, exception.StatusCode);
        Assert.Equal("Dataset was not found.", exception.Message);
    }

    [Fact]
    public async Task BuildPayloadAsync_DoesNotRunPipelineWhenOptionsAreInvalid()
    {
        var repository = new FakeDatasetRepository(Metadata());
        var pipeline = new SpyPreprocessingPipeline();
        var service = CreateService(repository, pipeline);
        var options = ValidOptions() with
        {
            BinSize = 0
        };

        var exception = await Assert.ThrowsAsync<ApiException>(() =>
            service.BuildPayloadAsync("dataset-1", options, CancellationToken.None));

        Assert.Equal(ApiErrorCode.ValidationFailed, exception.Code);
        Assert.Equal(0, repository.GetRecordsCallCount);
        Assert.Equal(0, pipeline.ProcessCallCount);
    }

    private static VisualizationService CreateService(
        FakeDatasetRepository repository,
        SpyPreprocessingPipeline? pipeline = null)
    {
        return new VisualizationService(
            repository,
            pipeline ?? new SpyPreprocessingPipeline(),
            new FakePayloadMapper(),
            new DatasetValidator());
    }

    private static PreprocessingOptionsDto ValidOptions()
    {
        return new PreprocessingOptionsDto(
            NullHandlingMode.Drop,
            NormalizationMode.None,
            BinSize: 1,
            XAxisColumn: "day",
            YAxisColumn: "value",
            Filters: []);
    }

    private static DatasetMetadata Metadata()
    {
        return new DatasetMetadata(
            "dataset-1",
            "user-1",
            "sample.csv",
            DatasetFileFormat.Csv,
            "dataset-1.csv",
            100,
            1,
            [
                new DatasetColumn("day", DatasetColumnType.Number, false),
                new DatasetColumn("value", DatasetColumnType.Number, false)
            ],
            DatasetProcessingStatus.Ready,
            DateTimeOffset.UtcNow);
    }

    private sealed class FakeDatasetRepository : IDatasetRepository
    {
        private readonly DatasetMetadata? metadata;

        public FakeDatasetRepository(DatasetMetadata? metadata)
        {
            this.metadata = metadata;
        }

        public int GetRecordsCallCount { get; private set; }

        public Task<DatasetMetadata?> GetMetadataAsync(string datasetId, CancellationToken cancellationToken)
        {
            return Task.FromResult(metadata);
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
            GetRecordsCallCount++;
            return Task.FromResult<IReadOnlyCollection<DatasetRecord>>(
                [new DatasetRecord(datasetId, new Dictionary<string, object?>())]);
        }

        public Task DeleteAsync(string datasetId, CancellationToken cancellationToken)
        {
            throw new NotSupportedException();
        }
    }

    private sealed class SpyPreprocessingPipeline : IPreprocessingPipeline
    {
        public int ProcessCallCount { get; private set; }

        public Task<IReadOnlyCollection<DatasetRecord>> ProcessAsync(
            IReadOnlyCollection<DatasetRecord> records,
            PreprocessingOptionsDto options,
            CancellationToken cancellationToken)
        {
            ProcessCallCount++;
            return Task.FromResult(records);
        }
    }

    private sealed class FakePayloadMapper : IEChartsPayloadMapper
    {
        public VisualizationPayloadDto Map(
            string datasetId,
            IReadOnlyCollection<DatasetRecord> sourceRecords,
            IReadOnlyCollection<DatasetRecord> processedRecords,
            PreprocessingOptionsDto options)
        {
            return new VisualizationPayloadDto(
                datasetId,
                [],
                [],
                new VisualizationMetadataDto(sourceRecords.Count, processedRecords.Count, options.BinSize, DateTimeOffset.UtcNow));
        }
    }
}
