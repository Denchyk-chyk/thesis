using BDFleVi.Application.Abstractions.Parsing;
using BDFleVi.Application.Abstractions.Repositories;
using BDFleVi.Application.Abstractions.Services;
using BDFleVi.Application.Abstractions.Storage;
using BDFleVi.Application.Abstractions.Validation;
using BDFleVi.Application.Contracts.Datasets;
using BDFleVi.Application.Mapping;
using BDFleVi.Domain.Datasets;

namespace BDFleVi.Application.Services;

public sealed class DatasetUploadService : IDatasetUploadService, IUploadStrategy
{
    private const int RecordInsertBatchSize = 1_000;

    private readonly IDatasetValidator validator;
    private readonly IDatasetParserFactory parserFactory;
    private readonly IDatasetRepository repository;
    private readonly IDatasetStorage storage;

    public DatasetUploadService(
        IDatasetValidator validator,
        IDatasetParserFactory parserFactory,
        IDatasetRepository repository,
        IDatasetStorage storage)
    {
        this.validator = validator;
        this.parserFactory = parserFactory;
        this.repository = repository;
        this.storage = storage;
    }

    public async Task<DatasetUploadResult> UploadAsync(DatasetUploadRequest request, CancellationToken cancellationToken)
    {
        await validator.ValidateUploadAsync(request, cancellationToken);

        var parser = parserFactory.Create(request.Format);
        var datasetId = Guid.NewGuid().ToString("N");
        string? storageKey = null;

        try
        {
            storageKey = await storage.SaveAsync(datasetId, request.FileName, request.Content, cancellationToken);

            await using var inspectionStream = await storage.OpenReadAsync(storageKey, cancellationToken);
            var inspection = await parser.InspectAsync(inspectionStream, cancellationToken);

            var metadata = new DatasetMetadata(
                datasetId,
                request.OwnerId,
                request.FileName,
                request.Format,
                storageKey,
                inspectionStream.CanSeek ? inspectionStream.Length : 0,
                inspection.RecordCount,
                inspection.Columns,
                DatasetProcessingStatus.Ready,
                DateTimeOffset.UtcNow);

            await repository.AddMetadataAsync(metadata, cancellationToken);

            await using var recordsStream = await storage.OpenReadAsync(storageKey, cancellationToken);
            await PersistRecordsAsync(parser, datasetId, recordsStream, cancellationToken);

            return new DatasetUploadResult(
                datasetId,
                metadata.FileName,
                metadata.RecordCount,
                metadata.Columns.Select(column => column.ToDto()).ToArray());
        }
        catch
        {
            await repository.DeleteAsync(datasetId, CancellationToken.None);

            if (storageKey is not null)
            {
                await storage.DeleteAsync(storageKey, CancellationToken.None);
            }

            throw;
        }
    }

    private async Task PersistRecordsAsync(
        IDatasetParser parser,
        string datasetId,
        Stream recordsStream,
        CancellationToken cancellationToken)
    {
        var batch = new List<DatasetRecord>(RecordInsertBatchSize);

        await foreach (var record in parser.ReadRecordsAsync(datasetId, recordsStream, cancellationToken))
        {
            batch.Add(record);

            if (batch.Count == RecordInsertBatchSize)
            {
                await repository.AddRecordsAsync(datasetId, batch, cancellationToken);
                batch.Clear();
            }
        }

        if (batch.Count > 0)
        {
            await repository.AddRecordsAsync(datasetId, batch, cancellationToken);
        }
    }
}
