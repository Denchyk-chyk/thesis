using BDFleVi.Application.Abstractions.Preprocessing;
using BDFleVi.Application.Abstractions.Repositories;
using BDFleVi.Application.Abstractions.Services;
using BDFleVi.Application.Abstractions.Validation;
using BDFleVi.Application.Abstractions.Visualization;
using BDFleVi.Application.Contracts.Preprocessing;
using BDFleVi.Application.Contracts.Visualization;
using BDFleVi.Application.Errors;

namespace BDFleVi.Application.Services;

public sealed class VisualizationService : IVisualizationService
{
    private readonly IDatasetRepository repository;
    private readonly IPreprocessingPipeline preprocessingPipeline;
    private readonly IEChartsPayloadMapper payloadMapper;
    private readonly IDatasetValidator validator;

    public VisualizationService(
        IDatasetRepository repository,
        IPreprocessingPipeline preprocessingPipeline,
        IEChartsPayloadMapper payloadMapper,
        IDatasetValidator validator)
    {
        this.repository = repository;
        this.preprocessingPipeline = preprocessingPipeline;
        this.payloadMapper = payloadMapper;
        this.validator = validator;
    }

    public async Task<VisualizationPayloadDto> BuildPayloadAsync(
        string datasetId,
        PreprocessingOptionsDto options,
        CancellationToken cancellationToken)
    {
        var metadata = await repository.GetMetadataAsync(datasetId, cancellationToken);
        if (metadata is null)
        {
            throw ApiException.NotFound("Dataset was not found.");
        }

        await validator.ValidatePreprocessingAsync(options, metadata.Columns, cancellationToken);

        var sourceRecords = await repository.GetRecordsAsync(datasetId, cancellationToken);
        if (sourceRecords.Count == 0)
        {
            throw ApiException.NotFound("Dataset has no records.");
        }

        var processedRecords = await preprocessingPipeline.ProcessAsync(sourceRecords, options, cancellationToken);
        return payloadMapper.Map(datasetId, sourceRecords, processedRecords, options);
    }
}
