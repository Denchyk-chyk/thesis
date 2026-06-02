namespace BDFleVi.Application.Abstractions.Storage;

public interface IDatasetStorage
{
    Task<string> SaveAsync(string datasetId, string fileName, Stream content, CancellationToken cancellationToken);

    Task<Stream> OpenReadAsync(string storageKey, CancellationToken cancellationToken);

    Task DeleteAsync(string storageKey, CancellationToken cancellationToken);
}
