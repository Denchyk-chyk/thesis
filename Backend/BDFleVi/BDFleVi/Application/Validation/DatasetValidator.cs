using BDFleVi.Application.Abstractions.Validation;
using BDFleVi.Application.Contracts.Datasets;

namespace BDFleVi.Application.Validation;

public sealed class DatasetValidator : IDatasetValidator
{
    private const long MaxUploadSizeBytes = 25 * 1024 * 1024;

    public Task ValidateUploadAsync(DatasetUploadRequest request, CancellationToken cancellationToken)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(request.OwnerId);
        ArgumentException.ThrowIfNullOrWhiteSpace(request.FileName);

        if (request.Content is null || !request.Content.CanRead)
        {
            throw new InvalidOperationException("Dataset content must be readable.");
        }

        if (request.Content.CanSeek && request.Content.Length > MaxUploadSizeBytes)
        {
            throw new InvalidOperationException("Dataset file is too large for the MVP upload limit.");
        }

        return Task.CompletedTask;
    }
}
