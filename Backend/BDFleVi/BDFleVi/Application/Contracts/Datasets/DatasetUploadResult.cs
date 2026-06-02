namespace BDFleVi.Application.Contracts.Datasets;

public sealed record DatasetUploadResult(
    string DatasetId,
    string FileName,
    int RecordCount,
    IReadOnlyCollection<DatasetColumnDto> Columns);
