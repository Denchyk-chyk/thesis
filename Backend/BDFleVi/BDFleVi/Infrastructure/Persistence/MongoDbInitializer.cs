using MongoDB.Bson;
using MongoDB.Driver;

namespace BDFleVi.Infrastructure.Persistence;

public sealed class MongoDbInitializer : IMongoDbInitializer
{
    private readonly IMongoDatabase database;

    public MongoDbInitializer(IMongoDatabase database)
    {
        this.database = database;
    }

    public async Task InitializeAsync(CancellationToken cancellationToken)
    {
        await CreateMetadataIndexesAsync(cancellationToken);
        await CreateRecordIndexesAsync(cancellationToken);
        await CreateUserIndexesAsync(cancellationToken);
        await CreateVisualizationJobIndexesAsync(cancellationToken);
        await CreateVisualizationJobEventIndexesAsync(cancellationToken);
    }

    public static IReadOnlyCollection<CreateIndexModel<BsonDocument>> BuildMetadataIndexes()
    {
        return
        [
            new CreateIndexModel<BsonDocument>(
                Builders<BsonDocument>.IndexKeys
                    .Ascending("OwnerId")
                    .Descending("CreatedAt"),
                new CreateIndexOptions { Name = "ix_dataset_metadata_owner_created" })
        ];
    }

    public static IReadOnlyCollection<CreateIndexModel<BsonDocument>> BuildRecordIndexes()
    {
        return
        [
            new CreateIndexModel<BsonDocument>(
                Builders<BsonDocument>.IndexKeys.Ascending("DatasetId"),
                new CreateIndexOptions { Name = "ix_dataset_records_dataset_id" })
        ];
    }

    public static IReadOnlyCollection<CreateIndexModel<BsonDocument>> BuildUserIndexes()
    {
        return
        [
            new CreateIndexModel<BsonDocument>(
                Builders<BsonDocument>.IndexKeys.Ascending("NormalizedEmail"),
                new CreateIndexOptions { Unique = true, Name = "ux_users_normalized_email" })
        ];
    }

    public static IReadOnlyCollection<CreateIndexModel<BsonDocument>> BuildVisualizationJobIndexes()
    {
        return
        [
            new CreateIndexModel<BsonDocument>(
                Builders<BsonDocument>.IndexKeys
                    .Ascending("OwnerId")
                    .Descending("CreatedAt"),
                new CreateIndexOptions { Name = "ix_visualization_jobs_owner_created" }),
            new CreateIndexModel<BsonDocument>(
                Builders<BsonDocument>.IndexKeys
                    .Ascending("OwnerId")
                    .Ascending("Status"),
                new CreateIndexOptions { Name = "ix_visualization_jobs_owner_status" }),
            new CreateIndexModel<BsonDocument>(
                Builders<BsonDocument>.IndexKeys
                    .Ascending("Status")
                    .Ascending("CompletedAt"),
                new CreateIndexOptions { Name = "ix_visualization_jobs_status_completed" }),
            new CreateIndexModel<BsonDocument>(
                Builders<BsonDocument>.IndexKeys.Ascending("DatasetId"),
                new CreateIndexOptions { Name = "ix_visualization_jobs_dataset" })
        ];
    }

    public static IReadOnlyCollection<CreateIndexModel<BsonDocument>> BuildVisualizationJobEventIndexes()
    {
        return
        [
            new CreateIndexModel<BsonDocument>(
                Builders<BsonDocument>.IndexKeys
                    .Ascending("JobId")
                    .Ascending("Sequence"),
                new CreateIndexOptions { Unique = true, Name = "ux_visualization_job_events_job_sequence" })
        ];
    }

    private async Task CreateMetadataIndexesAsync(CancellationToken cancellationToken)
    {
        var collection = database.GetCollection<BsonDocument>(MongoDatasetRepository.MetadataCollectionName);
        await DropLegacyIdIndexAsync(collection, cancellationToken);
        await collection.Indexes.CreateManyAsync(BuildMetadataIndexes(), cancellationToken);
    }

    private async Task CreateRecordIndexesAsync(CancellationToken cancellationToken)
    {
        var collection = database.GetCollection<BsonDocument>(MongoDatasetRepository.RecordsCollectionName);
        await collection.Indexes.CreateManyAsync(BuildRecordIndexes(), cancellationToken);
    }

    private async Task CreateUserIndexesAsync(CancellationToken cancellationToken)
    {
        var collection = database.GetCollection<BsonDocument>(MongoUserRepository.UsersCollectionName);
        await collection.Indexes.CreateManyAsync(BuildUserIndexes(), cancellationToken);
    }

    private async Task CreateVisualizationJobIndexesAsync(CancellationToken cancellationToken)
    {
        var collection = database.GetCollection<BsonDocument>(MongoVisualizationJobRepository.JobsCollectionName);
        await collection.Indexes.CreateManyAsync(BuildVisualizationJobIndexes(), cancellationToken);
    }

    private async Task CreateVisualizationJobEventIndexesAsync(CancellationToken cancellationToken)
    {
        var collection = database.GetCollection<BsonDocument>(MongoVisualizationJobRepository.EventsCollectionName);
        await collection.Indexes.CreateManyAsync(BuildVisualizationJobEventIndexes(), cancellationToken);
    }

    private static async Task DropLegacyIdIndexAsync(
        IMongoCollection<BsonDocument> collection,
        CancellationToken cancellationToken)
    {
        try
        {
            await collection.Indexes.DropOneAsync("ux_dataset_metadata_id", cancellationToken);
        }
        catch (MongoCommandException exception) when (exception.Code == 27 || exception.CodeName == "IndexNotFound")
        {
            // The bad index existed only in early MVP builds. Fresh databases will not have it.
        }
    }
}
