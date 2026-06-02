using BDFleVi.Application.Contracts.Preprocessing;
using BDFleVi.Application.Contracts.Visualization;
using BDFleVi.Domain.Datasets;

namespace BDFleVi.Application.Abstractions.Visualization;

public interface IEChartsPayloadMapper
{
    VisualizationPayloadDto Map(
        string datasetId,
        IReadOnlyCollection<DatasetRecord> sourceRecords,
        IReadOnlyCollection<DatasetRecord> processedRecords,
        PreprocessingOptionsDto options);
}
