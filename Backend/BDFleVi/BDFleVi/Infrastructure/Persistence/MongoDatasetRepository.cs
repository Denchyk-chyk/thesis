using System.Runtime.CompilerServices;
using BDFleVi.Application.Abstractions.Repositories;
using BDFleVi.Domain.Datasets;
using MongoDB.Bson;
using MongoDB.Driver;

namespace BDFleVi.Infrastructure.Persistence;

public sealed class MongoDatasetRepository : IDatasetRepository
{
    public const string MetadataCollectionName = "dataset_metadata";
    public const string RecordsCollectionName = "dataset_records";

    private readonly IMongoCollection<DatasetMetadataDocument> metadataCollection;
    private readonly IMongoCollection<DatasetRecordDocument> recordsCollection;

    public MongoDatasetRepository(IMongoDatabase database)
    {
        metadataCollection = database.GetCollection<DatasetMetadataDocument>(MetadataCollectionName);
        recordsCollection = database.GetCollection<DatasetRecordDocument>(RecordsCollectionName);
    }

    public async Task<DatasetMetadata?> GetMetadataAsync(string datasetId, CancellationToken cancellationToken)
    {
        var document = await metadataCollection
            .Find(metadata => metadata.Id == datasetId)
            .FirstOrDefaultAsync(cancellationToken);

        return document?.ToDomain();
    }

    public async Task<IReadOnlyCollection<DatasetMetadata>> ListByOwnerAsync(
        string ownerId,
        CancellationToken cancellationToken)
    {
        var documents = await metadataCollection
            .Find(metadata => metadata.OwnerId == ownerId)
            .SortByDescending(metadata => metadata.CreatedAt)
            .ToListAsync(cancellationToken);

        return documents.Select(document => document.ToDomain()).ToArray();
    }

    public async Task AddMetadataAsync(DatasetMetadata metadata, CancellationToken cancellationToken)
    {
        await metadataCollection.InsertOneAsync(DatasetMetadataDocument.FromDomain(metadata), cancellationToken: cancellationToken);
    }

    public async Task UpdateStatusAsync(
        string datasetId,
        DatasetProcessingStatus status,
        CancellationToken cancellationToken)
    {
        var update = Builders<DatasetMetadataDocument>.Update.Set(metadata => metadata.Status, status);
        await metadataCollection.UpdateOneAsync(
            metadata => metadata.Id == datasetId,
            update,
            cancellationToken: cancellationToken);
    }

    public async Task AddRecordsAsync(
        string datasetId,
        IReadOnlyCollection<DatasetRecord> records,
        CancellationToken cancellationToken)
    {
        if (records.Count == 0)
        {
            return;
        }

        var documents = records.Select(DatasetRecordDocument.FromDomain).ToArray();
        await recordsCollection.InsertManyAsync(documents, cancellationToken: cancellationToken);
    }

    public async Task<IReadOnlyCollection<DatasetRecord>> GetRecordsAsync(
        string datasetId,
        CancellationToken cancellationToken)
    {
        var documents = await recordsCollection
            .Find(record => record.DatasetId == datasetId)
            .SortBy(record => record.Id)
            .ToListAsync(cancellationToken);

        return documents.Select(document => document.ToDomain()).ToArray();
    }

    public async IAsyncEnumerable<DatasetRecord> StreamRecordsAsync(
        string datasetId,
        [EnumeratorCancellation] CancellationToken cancellationToken)
    {
        using var cursor = await recordsCollection
            .Find(record => record.DatasetId == datasetId)
            .SortBy(record => record.Id)
            .ToCursorAsync(cancellationToken);

        while (await cursor.MoveNextAsync(cancellationToken))
        {
            foreach (var document in cursor.Current)
            {
                cancellationToken.ThrowIfCancellationRequested();
                yield return document.ToDomain();
            }
        }
    }

    public async Task DeleteAsync(string datasetId, CancellationToken cancellationToken)
    {
        await recordsCollection.DeleteManyAsync(record => record.DatasetId == datasetId, cancellationToken);
        await metadataCollection.DeleteOneAsync(metadata => metadata.Id == datasetId, cancellationToken);
    }

    private sealed class DatasetMetadataDocument
    {
        public string Id { get; set; } = string.Empty;

        public string OwnerId { get; set; } = string.Empty;

        public string FileName { get; set; } = string.Empty;

        public DatasetFileFormat Format { get; set; }

        public string StorageKey { get; set; } = string.Empty;

        public long SizeBytes { get; set; }

        public int RecordCount { get; set; }

        public List<DatasetColumnDocument> Columns { get; set; } = [];

        public DatasetProcessingStatus Status { get; set; }

        public DateTimeOffset CreatedAt { get; set; }

        public static DatasetMetadataDocument FromDomain(DatasetMetadata metadata)
        {
            return new DatasetMetadataDocument
            {
                Id = metadata.Id,
                OwnerId = metadata.OwnerId,
                FileName = metadata.FileName,
                Format = metadata.Format,
                StorageKey = metadata.StorageKey,
                SizeBytes = metadata.SizeBytes,
                RecordCount = metadata.RecordCount,
                Columns = metadata.Columns.Select(DatasetColumnDocument.FromDomain).ToList(),
                Status = metadata.Status,
                CreatedAt = metadata.CreatedAt
            };
        }

        public DatasetMetadata ToDomain()
        {
            return new DatasetMetadata(
                Id,
                OwnerId,
                FileName,
                Format,
                StorageKey,
                SizeBytes,
                RecordCount,
                Columns.Select(column => column.ToDomain()).ToArray(),
                Status,
                CreatedAt);
        }
    }

    private sealed class DatasetColumnDocument
    {
        public string Name { get; set; } = string.Empty;

        public DatasetColumnType Type { get; set; }

        public bool HasMissingValues { get; set; }

        public static DatasetColumnDocument FromDomain(DatasetColumn column)
        {
            return new DatasetColumnDocument
            {
                Name = column.Name,
                Type = column.Type,
                HasMissingValues = column.HasMissingValues
            };
        }

        public DatasetColumn ToDomain()
        {
            return new DatasetColumn(Name, Type, HasMissingValues);
        }
    }

    private sealed class DatasetRecordDocument
    {
        public ObjectId Id { get; set; }

        public string DatasetId { get; set; } = string.Empty;

        public BsonDocument Values { get; set; } = [];

        public static DatasetRecordDocument FromDomain(DatasetRecord record)
        {
            return new DatasetRecordDocument
            {
                Id = ObjectId.GenerateNewId(),
                DatasetId = record.DatasetId,
                Values = new BsonDocument(record.Values.Select(value => new BsonElement(value.Key, ToBsonValue(value.Value))))
            };
        }

        public DatasetRecord ToDomain()
        {
            return new DatasetRecord(
                DatasetId,
                Values.ToDictionary(element => element.Name, element => FromBsonValue(element.Value), StringComparer.OrdinalIgnoreCase));
        }

        private static BsonValue ToBsonValue(object? value)
        {
            return value switch
            {
                null => BsonNull.Value,
                double doubleValue => doubleValue,
                float floatValue => (double)floatValue,
                decimal decimalValue => (double)decimalValue,
                int intValue => intValue,
                long longValue => longValue,
                bool boolValue => boolValue,
                DateTimeOffset dateTimeOffset => dateTimeOffset.UtcDateTime,
                DateTime dateTime => dateTime,
                _ => value.ToString() ?? string.Empty
            };
        }

        private static object? FromBsonValue(BsonValue value)
        {
            if (value.IsBsonNull)
            {
                return null;
            }

            return value.BsonType switch
            {
                BsonType.Double => value.AsDouble,
                BsonType.Int32 => value.AsInt32,
                BsonType.Int64 => value.AsInt64,
                BsonType.Boolean => value.AsBoolean,
                BsonType.DateTime => DateTimeOffset.FromUnixTimeMilliseconds(value.AsBsonDateTime.MillisecondsSinceEpoch),
                _ => value.ToString()
            };
        }
    }
}
