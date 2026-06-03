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
}
