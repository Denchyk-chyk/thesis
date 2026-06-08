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

        var series = GetYAxisColumns(options)
            .Select(column => new ChartSeriesDto(
                column,
                options.ChartType,
                processedRecords
                    .Select(record => GetNumericValue(record, column))
                    .ToArray()))
            .ToArray();

        return new VisualizationPayloadDto(
            datasetId,
            xAxis,
            series,
            new VisualizationMetadataDto(
                sourceRecords.Count,
                processedRecords.Count,
                Math.Max(1, options.BinSize),
                DateTimeOffset.UtcNow));
    }

    private static IReadOnlyCollection<string> GetYAxisColumns(PreprocessingOptionsDto options)
    {
        var configuredColumns = options.YAxisColumns
            .Where(column => !string.IsNullOrWhiteSpace(column))
            .Select(column => column.Trim())
            .Distinct(StringComparer.OrdinalIgnoreCase)
            .ToArray();

        return configuredColumns.Length == 0 ? [options.YAxisColumn] : configuredColumns;
    }

    private static double? GetNumericValue(DatasetRecord record, string column)
    {
        var value = record.Values.GetValueOrDefault(column);
        return DatasetValue.TryGetNumber(value, out var number) ? number : null;
    }
}
