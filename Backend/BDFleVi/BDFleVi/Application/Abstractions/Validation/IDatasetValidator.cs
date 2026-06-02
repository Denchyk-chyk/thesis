using BDFleVi.Application.Contracts.Datasets;

namespace BDFleVi.Application.Abstractions.Validation;

public interface IDatasetValidator
{
    Task ValidateUploadAsync(DatasetUploadRequest request, CancellationToken cancellationToken);
}
