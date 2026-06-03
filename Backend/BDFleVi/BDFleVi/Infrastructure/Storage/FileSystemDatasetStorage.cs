using BDFleVi.Application.Abstractions.Storage;

namespace BDFleVi.Infrastructure.Storage;

public sealed class FileSystemDatasetStorage : IDatasetStorage
{
    private readonly string uploadRoot;

    public FileSystemDatasetStorage(IWebHostEnvironment environment)
    {
        uploadRoot = Path.Combine(environment.ContentRootPath, "App_Data", "uploads");
    }

    public async Task<string> SaveAsync(
        string datasetId,
        string fileName,
        Stream content,
        CancellationToken cancellationToken)
    {
        Directory.CreateDirectory(uploadRoot);

        var extension = Path.GetExtension(fileName);
        var storageKey = $"{datasetId}{extension}";
        var path = GetPath(storageKey);

        await using var file = File.Create(path);
        await content.CopyToAsync(file, cancellationToken);

        return storageKey;
    }

    public Task<Stream> OpenReadAsync(string storageKey, CancellationToken cancellationToken)
    {
        Stream stream = File.OpenRead(GetPath(storageKey));
        return Task.FromResult(stream);
    }

    public Task DeleteAsync(string storageKey, CancellationToken cancellationToken)
    {
        var path = GetPath(storageKey);
        if (File.Exists(path))
        {
            File.Delete(path);
        }

        return Task.CompletedTask;
    }

    private string GetPath(string storageKey)
    {
        return Path.Combine(uploadRoot, Path.GetFileName(storageKey));
    }
}
