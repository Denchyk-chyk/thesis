namespace BDFleVi.Options;

public sealed class VisualizationJobOptions
{
    public const string SectionName = "VisualizationJobs";

    public int MaxActiveJobsPerUser { get; set; } = 3;

    public int RetentionDays { get; set; } = 7;

    public int CleanupIntervalMinutes { get; set; } = 60;

    public int CleanupBatchSize { get; set; } = 500;
}
