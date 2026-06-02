using BDFleVi.Application.Contracts.Datasets;

namespace BDFleVi.Application.Abstractions.Services;

public interface IDatasetUploadService
{
    Task<DatasetUploadResult> UploadAsync(DatasetUploadRequest request, CancellationToken cancellationToken);
}
