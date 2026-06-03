namespace BDFleVi.Infrastructure.Persistence;

public interface IMongoDbInitializer
{
    Task InitializeAsync(CancellationToken cancellationToken);
}
