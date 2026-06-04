namespace BDFleVi.Application.Contracts.Visualization;

public static class VisualizationJobStages
{
    public const string Queued = "Queued";
    public const string Preparing = "Preparing";
    public const string ComputingMean = "ComputingMean";
    public const string ComputingNormalizationStats = "ComputingNormalizationStats";
    public const string StreamingPoints = "StreamingPoints";
    public const string Completed = "Completed";
    public const string Failed = "Failed";
    public const string Canceled = "Canceled";
    public const string Interrupted = "Interrupted";
}
