using BDFleVi.Application.Abstractions.Preprocessing;
using BDFleVi.Application.Abstractions.Repositories;
using BDFleVi.Application.Abstractions.Services;
using BDFleVi.Application.Abstractions.Visualization;
using BDFleVi.Application.Contracts.Preprocessing;
using BDFleVi.Application.Contracts.Visualization;

namespace BDFleVi.Application.Services;

public sealed class VisualizationService : IVisualizationService
{
    private readonly IDatasetRepository repository;
    private readonly IPreprocessingPipeline preprocessingPipeline;
    private readonly IEChartsPayloadMapper payloadMapper;

    public VisualizationService(
        IDatasetRepository repository,
        IPreprocessingPipeline preprocessingPipeline,
        IEChartsPayloadMapper payloadMapper)
    {
        this.repository = repository;
        this.preprocessingPipeline = preprocessingPipeline;
        this.payloadMapper = payloadMapper;
    }

    public async Task<VisualizationPayloadDto> BuildPayloadAsync(
        string datasetId,
        PreprocessingOptionsDto options,
        CancellationToken cancellationToken)
    {
        var sourceRecords = await repository.GetRecordsAsync(datasetId, cancellationToken);
        if (sourceRecords.Count == 0)
        {
            throw new InvalidOperationException("Dataset has no records or does not exist.");
        }

        var processedRecords = await preprocessingPipeline.ProcessAsync(sourceRecords, options, cancellationToken);
        return payloadMapper.Map(datasetId, sourceRecords, processedRecords, options);
    }
}
