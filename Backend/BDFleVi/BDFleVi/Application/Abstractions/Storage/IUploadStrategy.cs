using BDFleVi.Application.Contracts.Datasets;

namespace BDFleVi.Application.Abstractions.Storage;

public interface IUploadStrategy
{
    Task<DatasetUploadResult> UploadAsync(DatasetUploadRequest request, CancellationToken cancellationToken);
}
