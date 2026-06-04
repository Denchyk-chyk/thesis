using System.Runtime.CompilerServices;
using BDFleVi.Application.Abstractions.Preprocessing;
using BDFleVi.Application.Abstractions.Repositories;
using BDFleVi.Application.Abstractions.Visualization;
using BDFleVi.Application.Contracts.Preprocessing;
using BDFleVi.Application.Contracts.Visualization;
using BDFleVi.Application.Errors;
using BDFleVi.Application.Services;
using BDFleVi.Application.Validation;
using BDFleVi.Application.Visualization;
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
        Assert.Equal(0, repository.StreamRecordsCallCount);
        Assert.Equal(0, pipeline.ProcessCallCount);
    }

    [Fact]
    public async Task BuildPayloadAsync_StreamsRecordsAndAggregatesWithoutMaterializingSourceRecords()
    {
        var repository = new FakeDatasetRepository(Metadata(), SampleRecords());
        var pipeline = new SpyPreprocessingPipeline();
        var service = CreateService(repository, pipeline);

        var payload = await service.BuildPayloadAsync("dataset-1", ValidOptions() with { BinSize = 2 }, CancellationToken.None);

        Assert.Equal(0, repository.GetRecordsCallCount);
        Assert.Equal(1, repository.StreamRecordsCallCount);
        Assert.Equal(0, pipeline.ProcessCallCount);
        Assert.Equal(5, payload.Metadata.SourceRecordCount);
        Assert.Equal(3, payload.Metadata.RenderedPointCount);
        Assert.Equal(["1", "3", "5"], payload.XAxis);
        Assert.Equal([15d, 40d, 70d], payload.Series.Single().Data);
    }

    [Fact]
    public async Task BuildPayloadAsync_ComputesStreamingStatsForFillMeanAndMinMax()
    {
        var repository = new FakeDatasetRepository(
            Metadata(),
            [
                Record(1, 10),
                new DatasetRecord(
                    "dataset-1",
                    new Dictionary<string, object?>
                    {
                        ["day"] = 2,
                        ["value"] = null
                    }),
                Record(3, 30)
            ]);
        var service = CreateService(repository);
        var options = ValidOptions() with
        {
            NullHandlingMode = NullHandlingMode.FillWithMean,
            NormalizationMode = NormalizationMode.MinMax
        };

        var payload = await service.BuildPayloadAsync("dataset-1", options, CancellationToken.None);

        Assert.Equal(0, repository.GetRecordsCallCount);
        Assert.Equal(3, repository.StreamRecordsCallCount);
        Assert.Equal(["1", "2", "3"], payload.XAxis);
        Assert.Equal([0d, 0.5d, 1d], payload.Series.Single().Data);
    }

    private static VisualizationService CreateService(
        FakeDatasetRepository repository,
        SpyPreprocessingPipeline? pipeline = null)
    {
        return new VisualizationService(
            repository,
            new DatasetValidator(),
            new VisualizationStreamProcessor());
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
            5,
            [
                new DatasetColumn("day", DatasetColumnType.Number, false),
                new DatasetColumn("value", DatasetColumnType.Number, false)
            ],
            DatasetProcessingStatus.Ready,
            DateTimeOffset.UtcNow);
    }

    private static IReadOnlyCollection<DatasetRecord> SampleRecords()
    {
        return
        [
            Record(1, 10),
            Record(2, 20),
            Record(3, 30),
            Record(4, 50),
            Record(5, 70)
        ];
    }

    private static DatasetRecord Record(double day, double value)
    {
        return new DatasetRecord(
            "dataset-1",
            new Dictionary<string, object?>
            {
                ["day"] = day,
                ["value"] = value
            });
    }

    private sealed class FakeDatasetRepository : IDatasetRepository
    {
        private readonly DatasetMetadata? metadata;
        private readonly IReadOnlyCollection<DatasetRecord> records;

        public FakeDatasetRepository(DatasetMetadata? metadata, IReadOnlyCollection<DatasetRecord>? records = null)
        {
            this.metadata = metadata;
            this.records = records ?? [];
        }

        public int GetRecordsCallCount { get; private set; }

        public int StreamRecordsCallCount { get; private set; }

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
            throw new InvalidOperationException("Visualization should stream records instead of materializing them.");
        }

        public async IAsyncEnumerable<DatasetRecord> StreamRecordsAsync(
            string datasetId,
            [EnumeratorCancellation] CancellationToken cancellationToken)
        {
            StreamRecordsCallCount++;

            foreach (var record in records)
            {
                cancellationToken.ThrowIfCancellationRequested();
                yield return record;
                await Task.Yield();
            }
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

}
