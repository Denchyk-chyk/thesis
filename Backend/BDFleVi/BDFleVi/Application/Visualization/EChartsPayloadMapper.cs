using BDFleVi.Application.Abstractions.Visualization;
using BDFleVi.Application.Contracts.Preprocessing;
using BDFleVi.Application.Contracts.Visualization;
using BDFleVi.Application.Preprocessing;
using BDFleVi.Domain.Datasets;

namespace BDFleVi.Application.Visualization;

public sealed class EChartsPayloadMapper : IEChartsPayloadMapper
{
    public VisualizationPayloadDto Map(
        string datasetId,
        IReadOnlyCollection<DatasetRecord> sourceRecords,
        IReadOnlyCollection<DatasetRecord> processedRecords,
        PreprocessingOptionsDto options)
    {
        var xAxis = processedRecords
            .Select(record => record.Values.GetValueOrDefault(options.XAxisColumn)?.ToString() ?? string.Empty)
            .ToArray();

        var data = processedRecords
            .Select(record =>
            {
                var value = record.Values.GetValueOrDefault(options.YAxisColumn);
                return DatasetValue.TryGetNumber(value, out var number) ? number : (double?)null;
            })
            .ToArray();

        return new VisualizationPayloadDto(
            datasetId,
            xAxis,
            [new ChartSeriesDto(options.YAxisColumn, "line", data)],
            new VisualizationMetadataDto(
                sourceRecords.Count,
                processedRecords.Count,
                Math.Max(1, options.BinSize),
                DateTimeOffset.UtcNow));
    }
}
