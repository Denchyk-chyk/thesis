using System.Runtime.CompilerServices;
using System.Security.Claims;
using BDFleVi.Application.Abstractions.Repositories;
using BDFleVi.Application.Abstractions.Services;
using BDFleVi.Application.Contracts.Datasets;
using BDFleVi.Application.Contracts.Preprocessing;
using BDFleVi.Application.Contracts.Visualization;
using BDFleVi.Application.Errors;
using BDFleVi.Controllers;
using BDFleVi.Domain.Datasets;
using BDFleVi.Domain.Preprocessing;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Mvc;

namespace BDFleVi.Tests.Controllers;

public sealed class DatasetsControllerTests
{
    [Fact]
    public async Task Visualize_ReturnsForbiddenWhenDatasetBelongsToAnotherUser()
    {
        var controller = CreateController(ownerId: "owner-1", requestUserId: "owner-2");

        var exception = await Assert.ThrowsAsync<ApiException>(() => controller.Visualize(
            "dataset-1",
            new PreprocessingOptionsDto(NullHandlingMode.Drop, NormalizationMode.None, 1, "day", "value", []),
            CancellationToken.None));

        Assert.Equal(ApiErrorCode.Forbidden, exception.Code);
        Assert.Equal(403, exception.StatusCode);
    }

    [Fact]
    public async Task Visualize_RejectsMissingRequestBody()
    {
        var controller = CreateController(ownerId: "owner-1", requestUserId: "owner-1");

        var exception = await Assert.ThrowsAsync<ApiException>(() => controller.Visualize(
            "dataset-1",
            null,
            CancellationToken.None));

        Assert.Equal(ApiErrorCode.ValidationFailed, exception.Code);
        Assert.Equal(400, exception.StatusCode);
        Assert.Equal("Visualization request body is required.", exception.Message);
    }

    [Fact]
    public async Task List_UsesAuthenticatedUserClaimAsOwnerScope()
    {
        var repository = new FakeDatasetRepository(ownerId: "owner-1");
        var controller = CreateController(repository, requestUserId: "owner-1");

        var result = await controller.List(CancellationToken.None);

        var okResult = Assert.IsType<OkObjectResult>(result.Result);
        var datasets = Assert.IsAssignableFrom<IReadOnlyCollection<DatasetSummaryDto>>(okResult.Value);
        Assert.Single(datasets);
    }

    private static DatasetsController CreateController(string ownerId, string requestUserId)
    {
        return CreateController(new FakeDatasetRepository(ownerId), requestUserId);
    }

    private static DatasetsController CreateController(FakeDatasetRepository repository, string requestUserId)
    {
        var queryService = new FakeDatasetQueryService(repository);
        var controller = new DatasetsController(
            new FakeDatasetUploadService(),
            queryService,
            new FakeVisualizationService(),
            new FakeDatasetDeletionService(),
            repository);

        controller.ControllerContext = new ControllerContext
        {
            HttpContext = new DefaultHttpContext()
        };
        controller.ControllerContext.HttpContext.User = new ClaimsPrincipal(
            new ClaimsIdentity(
                [new Claim(ClaimTypes.NameIdentifier, requestUserId)],
                authenticationType: "TestAuth"));

        return controller;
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

        public Task<DatasetMetadata?> GetMetadataAsync(string datasetId, CancellationToken cancellationToken)
        {
            return Task.FromResult<DatasetMetadata?>(metadata.Id == datasetId ? metadata : null);
        }

        public Task<IReadOnlyCollection<DatasetMetadata>> ListByOwnerAsync(
            string ownerId,
            CancellationToken cancellationToken)
        {
            IReadOnlyCollection<DatasetMetadata> result = metadata.OwnerId == ownerId ? [metadata] : [];
            return Task.FromResult(result);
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
            throw new NotSupportedException();
        }
    }

    private sealed class FakeDatasetQueryService : IDatasetQueryService
    {
        private readonly IDatasetRepository repository;

        public FakeDatasetQueryService(IDatasetRepository repository)
        {
            this.repository = repository;
        }

        public async Task<DatasetSummaryDto?> GetAsync(string datasetId, CancellationToken cancellationToken)
        {
            var metadata = await repository.GetMetadataAsync(datasetId, cancellationToken);
            return metadata is null
                ? null
                : new DatasetSummaryDto(
                    metadata.Id,
                    metadata.FileName,
                    metadata.Format,
                    metadata.StorageKey,
                    metadata.RecordCount,
                    [new DatasetColumnDto("value", DatasetColumnType.Number, false)],
                    metadata.Status,
                    metadata.CreatedAt);
        }

        public async Task<IReadOnlyCollection<DatasetSummaryDto>> ListByOwnerAsync(
            string ownerId,
            CancellationToken cancellationToken)
        {
            var datasets = await repository.ListByOwnerAsync(ownerId, cancellationToken);
            return datasets
                .Select(dataset => new DatasetSummaryDto(
                    dataset.Id,
                    dataset.FileName,
                    dataset.Format,
                    dataset.StorageKey,
                    dataset.RecordCount,
                    [new DatasetColumnDto("value", DatasetColumnType.Number, false)],
                    dataset.Status,
                    dataset.CreatedAt))
                .ToArray();
        }
    }

    private sealed class FakeDatasetUploadService : IDatasetUploadService
    {
        public Task<DatasetUploadResult> UploadAsync(
            DatasetUploadRequest request,
            CancellationToken cancellationToken)
        {
            throw new NotSupportedException();
        }
    }

    private sealed class FakeVisualizationService : IVisualizationService
    {
        public Task<VisualizationPayloadDto> BuildPayloadAsync(
            string datasetId,
            PreprocessingOptionsDto options,
            CancellationToken cancellationToken)
        {
            return Task.FromResult(new VisualizationPayloadDto(
                datasetId,
                ["1"],
                [new ChartSeriesDto("value", "line", [10])],
                new VisualizationMetadataDto(1, 1, 1, DateTimeOffset.UtcNow)));
        }
    }

    private sealed class FakeDatasetDeletionService : IDatasetDeletionService
    {
        public Task DeleteAsync(string datasetId, string ownerId, CancellationToken cancellationToken)
        {
            throw new NotSupportedException();
        }
    }
}
