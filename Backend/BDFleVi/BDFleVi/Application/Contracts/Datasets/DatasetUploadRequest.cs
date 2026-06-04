using BDFleVi.Domain.Datasets;

namespace BDFleVi.Application.Contracts.Datasets;

public sealed record DatasetUploadRequest(
    string OwnerId,
    string FileName,
    string ContentType,
    DatasetFileFormat Format,
    Stream Content,
    long? ContentLength = null);
