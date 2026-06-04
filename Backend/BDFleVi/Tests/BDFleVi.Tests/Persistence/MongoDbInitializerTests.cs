using BDFleVi.Infrastructure.Persistence;

namespace BDFleVi.Tests.Persistence;

public sealed class MongoDbInitializerTests
{
    [Fact]
    public void BuildMetadataIndexes_DefinesOwnerCreatedIndexOnly()
    {
        var indexes = MongoDbInitializer.BuildMetadataIndexes();

        Assert.Single(indexes);
        Assert.Equal("ix_dataset_metadata_owner_created", indexes.Single().Options.Name);
        Assert.DoesNotContain(indexes, index => index.Options.Name == "ux_dataset_metadata_id");
    }

    [Fact]
    public void BuildRecordIndexes_DefinesDatasetIdIndex()
    {
        var indexes = MongoDbInitializer.BuildRecordIndexes();

        Assert.Single(indexes);
        Assert.Equal("ix_dataset_records_dataset_id", indexes.Single().Options.Name);
    }

    [Fact]
    public void BuildUserIndexes_DefinesUniqueNormalizedEmailIndex()
    {
        var indexes = MongoDbInitializer.BuildUserIndexes();

        Assert.Single(indexes);
        Assert.Equal("ux_users_normalized_email", indexes.Single().Options.Name);
        Assert.True(indexes.Single().Options.Unique);
    }

    [Fact]
    public void BuildVisualizationJobIndexes_DefinesOwnerAndDatasetIndexes()
    {
        var indexes = MongoDbInitializer.BuildVisualizationJobIndexes();

        Assert.Equal(4, indexes.Count);
        Assert.Contains(indexes, index => index.Options.Name == "ix_visualization_jobs_owner_created");
        Assert.Contains(indexes, index => index.Options.Name == "ix_visualization_jobs_owner_status");
        Assert.Contains(indexes, index => index.Options.Name == "ix_visualization_jobs_status_completed");
        Assert.Contains(indexes, index => index.Options.Name == "ix_visualization_jobs_dataset");
    }

    [Fact]
    public void BuildVisualizationJobEventIndexes_DefinesUniqueJobSequenceIndex()
    {
        var indexes = MongoDbInitializer.BuildVisualizationJobEventIndexes();

        Assert.Single(indexes);
        Assert.Equal("ux_visualization_job_events_job_sequence", indexes.Single().Options.Name);
        Assert.True(indexes.Single().Options.Unique);
    }
}
