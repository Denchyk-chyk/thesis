using BDFleVi.Application.Contracts.Datasets;
using BDFleVi.Domain.Datasets;

namespace BDFleVi.Application.Mapping;

public static class DatasetMappingExtensions
{
    public static DatasetColumnDto ToDto(this DatasetColumn column)
    {
        return new DatasetColumnDto(column.Name, column.Type, column.HasMissingValues);
    }

    public static DatasetSummaryDto ToSummaryDto(this DatasetMetadata metadata)
    {
        return new DatasetSummaryDto(
            metadata.Id,
            metadata.FileName,
            metadata.Format,
            metadata.StorageKey,
            metadata.RecordCount,
            metadata.Columns.Select(column => column.ToDto()).ToArray(),
            metadata.Status,
            metadata.CreatedAt);
    }
}
