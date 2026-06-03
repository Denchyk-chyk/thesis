using BDFleVi.Application.Contracts.Preprocessing;
using BDFleVi.Application.Contracts.Visualization;
using BDFleVi.Domain.Datasets;

namespace BDFleVi.Application.Abstractions.Visualization;

/// <summary>
/// Converts processed dataset records into an Apache ECharts-compatible payload.
/// </summary>
public interface IEChartsPayloadMapper
{
    /// <summary>
    /// Maps source and processed records to a visualization DTO.
    /// </summary>
    /// <param name="datasetId">Unique dataset identifier.</param>
    /// <param name="sourceRecords">Original records before preprocessing.</param>
    /// <param name="processedRecords">Records after preprocessing and aggregation.</param>
    /// <param name="options">Preprocessing and chart mapping options.</param>
    /// <returns>Payload that can be serialized and consumed by Apache ECharts.</returns>
    VisualizationPayloadDto Map(
        string datasetId,
        IReadOnlyCollection<DatasetRecord> sourceRecords,
        IReadOnlyCollection<DatasetRecord> processedRecords,
        PreprocessingOptionsDto options);
}
