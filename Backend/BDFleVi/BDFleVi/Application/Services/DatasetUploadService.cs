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

        await using var bufferedContent = new MemoryStream();
        await request.Content.CopyToAsync(bufferedContent, cancellationToken);
        bufferedContent.Position = 0;

        var parser = parserFactory.Create(request.Format);
        var parsedDataset = await parser.ParseAsync(bufferedContent, cancellationToken);

        var datasetId = Guid.NewGuid().ToString("N");
        var records = parsedDataset.Records
            .Select(record => new DatasetRecord(datasetId, record.Values))
            .ToArray();

        bufferedContent.Position = 0;
        var storageKey = await storage.SaveAsync(datasetId, request.FileName, bufferedContent, cancellationToken);

        var metadata = new DatasetMetadata(
            datasetId,
            request.OwnerId,
            request.FileName,
            request.Format,
            storageKey,
            bufferedContent.Length,
            records.Length,
            parsedDataset.Columns,
            DatasetProcessingStatus.Ready,
            DateTimeOffset.UtcNow);

        await repository.AddMetadataAsync(metadata, cancellationToken);
        await repository.AddRecordsAsync(datasetId, records, cancellationToken);

        return new DatasetUploadResult(
            datasetId,
            metadata.FileName,
            metadata.RecordCount,
            metadata.Columns.Select(column => column.ToDto()).ToArray());
    }
}
