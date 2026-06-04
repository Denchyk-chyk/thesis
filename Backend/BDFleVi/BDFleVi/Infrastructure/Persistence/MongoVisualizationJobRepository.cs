using System.Runtime.CompilerServices;
using BDFleVi.Application.Abstractions.Repositories;
using BDFleVi.Application.Contracts.Visualization;
using MongoDB.Bson;
using MongoDB.Driver;

namespace BDFleVi.Infrastructure.Persistence;

public sealed class MongoVisualizationJobRepository : IVisualizationJobRepository
{
    public const string JobsCollectionName = "visualization_jobs";
    public const string EventsCollectionName = "visualization_job_events";

    private readonly IMongoCollection<VisualizationJobDocument> jobsCollection;
    private readonly IMongoCollection<VisualizationJobEventDocument> eventsCollection;

    public MongoVisualizationJobRepository(IMongoDatabase database)
    {
        jobsCollection = database.GetCollection<VisualizationJobDocument>(JobsCollectionName);
        eventsCollection = database.GetCollection<VisualizationJobEventDocument>(EventsCollectionName);
    }

    public async Task AddAsync(VisualizationJobSnapshot job, CancellationToken cancellationToken)
    {
        await jobsCollection.InsertOneAsync(
            VisualizationJobDocument.FromSnapshot(job),
            cancellationToken: cancellationToken);
    }

    public async Task<VisualizationJobSnapshot?> GetAsync(string jobId, CancellationToken cancellationToken)
    {
        var document = await jobsCollection
            .Find(job => job.Id == jobId)
            .FirstOrDefaultAsync(cancellationToken);

        return document?.ToSnapshot();
    }

    public async Task UpdateFromEventAsync(
        string jobId,
        VisualizationStreamEventDto streamEvent,
        CancellationToken cancellationToken)
    {
        var update = Builders<VisualizationJobDocument>.Update
            .Set(job => job.Status, streamEvent.Status)
            .Set(job => job.Stage, streamEvent.Stage)
            .Set(job => job.ProgressPercent, streamEvent.ProgressPercent)
            .Set(job => job.ProcessedRecords, streamEvent.ProcessedRecords)
            .Set(job => job.TotalRecords, streamEvent.TotalRecords)
            .Set(job => job.Error, streamEvent.Error);

        if (streamEvent.Type is "completed" or "error")
        {
            update = update.Set(job => job.CompletedAt, DateTimeOffset.UtcNow);
        }

        await jobsCollection.UpdateOneAsync(
            job => job.Id == jobId,
            update,
            cancellationToken: cancellationToken);
    }

    public async Task AppendEventAsync(
        string jobId,
        long sequence,
        VisualizationStreamEventDto streamEvent,
        CancellationToken cancellationToken)
    {
        await eventsCollection.InsertOneAsync(
            VisualizationJobEventDocument.FromEvent(jobId, sequence, streamEvent),
            cancellationToken: cancellationToken);
    }

    public async IAsyncEnumerable<VisualizationJobStoredEvent> StreamEventsAsync(
        string jobId,
        long afterSequence,
        [EnumeratorCancellation] CancellationToken cancellationToken)
    {
        using var cursor = await eventsCollection
            .Find(streamEvent => streamEvent.JobId == jobId && streamEvent.Sequence > afterSequence)
            .SortBy(streamEvent => streamEvent.Sequence)
            .ToCursorAsync(cancellationToken);

        while (await cursor.MoveNextAsync(cancellationToken))
        {
            foreach (var document in cursor.Current)
            {
                cancellationToken.ThrowIfCancellationRequested();
                yield return new VisualizationJobStoredEvent(document.Sequence, document.Event);
            }
        }
    }

    private sealed class VisualizationJobDocument
    {
        public string Id { get; set; } = string.Empty;

        public string OwnerId { get; set; } = string.Empty;

        public string DatasetId { get; set; } = string.Empty;

        public string Status { get; set; } = string.Empty;

        public string Stage { get; set; } = string.Empty;

        public int? ProgressPercent { get; set; }

        public int ProcessedRecords { get; set; }

        public int? TotalRecords { get; set; }

        public string? Error { get; set; }

        public DateTimeOffset CreatedAt { get; set; }

        public DateTimeOffset? CompletedAt { get; set; }

        public static VisualizationJobDocument FromSnapshot(VisualizationJobSnapshot job)
        {
            return new VisualizationJobDocument
            {
                Id = job.Id,
                OwnerId = job.OwnerId,
                DatasetId = job.DatasetId,
                Status = job.Status,
                Stage = job.Stage,
                ProgressPercent = job.ProgressPercent,
                ProcessedRecords = job.ProcessedRecords,
                TotalRecords = job.TotalRecords,
                Error = job.Error,
                CreatedAt = job.CreatedAt,
                CompletedAt = job.CompletedAt
            };
        }

        public VisualizationJobSnapshot ToSnapshot()
        {
            return new VisualizationJobSnapshot(
                Id,
                OwnerId,
                DatasetId,
                Status,
                Stage,
                ProgressPercent,
                ProcessedRecords,
                TotalRecords,
                Error,
                CreatedAt,
                CompletedAt);
        }
    }

    private sealed class VisualizationJobEventDocument
    {
        public ObjectId Id { get; set; }

        public string JobId { get; set; } = string.Empty;

        public long Sequence { get; set; }

        public VisualizationStreamEventDto Event { get; set; } = new(
            string.Empty,
            string.Empty,
            string.Empty,
            string.Empty,
            null,
            0,
            null,
            null,
            null,
            null);

        public DateTimeOffset CreatedAt { get; set; }

        public static VisualizationJobEventDocument FromEvent(
            string jobId,
            long sequence,
            VisualizationStreamEventDto streamEvent)
        {
            return new VisualizationJobEventDocument
            {
                Id = ObjectId.GenerateNewId(),
                JobId = jobId,
                Sequence = sequence,
                Event = streamEvent,
                CreatedAt = DateTimeOffset.UtcNow
            };
        }
    }
}
