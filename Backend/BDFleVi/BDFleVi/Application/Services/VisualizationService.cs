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
    private readonly IDatasetValidator validator;
    private readonly IVisualizationStreamProcessor streamProcessor;

    public VisualizationService(
        IDatasetRepository repository,
        IDatasetValidator validator,
        IVisualizationStreamProcessor streamProcessor)
    {
        this.repository = repository;
        this.validator = validator;
        this.streamProcessor = streamProcessor;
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

        return await streamProcessor.BuildPayloadAsync(
            datasetId,
            metadata.RecordCount,
            token => repository.StreamRecordsAsync(datasetId, token),
            options,
            cancellationToken);
    }
}
