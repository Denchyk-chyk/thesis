using BDFleVi.Application.Contracts.Preprocessing;
using BDFleVi.Application.Contracts.Visualization;
using BDFleVi.Domain.Datasets;

namespace BDFleVi.Application.Abstractions.Visualization;

public interface IVisualizationStreamProcessor
{
    Task<VisualizationPayloadDto> BuildPayloadAsync(
        string datasetId,
        int sourceRecordCount,
        Func<CancellationToken, IAsyncEnumerable<DatasetRecord>> sourceFactory,
        PreprocessingOptionsDto options,
        CancellationToken cancellationToken);

    IAsyncEnumerable<VisualizationStreamEventDto> StreamAsync(
        string jobId,
        string datasetId,
        int sourceRecordCount,
        Func<CancellationToken, IAsyncEnumerable<DatasetRecord>> sourceFactory,
        PreprocessingOptionsDto options,
        CancellationToken cancellationToken);
}
