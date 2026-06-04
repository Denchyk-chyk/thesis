namespace BDFleVi.Options;

public sealed class CorsPolicyOptions
{
    public const string SectionName = "Cors";

    private static readonly string[] DevelopmentOrigins =
    [
        "http://localhost:5173",
        "http://127.0.0.1:5173",
        "https://localhost:5173",
        "https://127.0.0.1:5173",
        "http://localhost:5174",
        "http://127.0.0.1:5174",
        "http://localhost:3000",
        "http://127.0.0.1:3000",
        "http://localhost:5255",
        "https://localhost:7144"
    ];

    public string[] AllowedOrigins { get; set; } = [];

    public static IReadOnlyCollection<string> BuildAllowedOrigins(
        IEnumerable<string>? configuredOrigins,
        bool includeDevelopmentOrigins)
    {
        var origins = configuredOrigins ?? [];

        if (includeDevelopmentOrigins)
        {
            origins = origins.Concat(DevelopmentOrigins);
        }

        return origins
            .Where(origin => !string.IsNullOrWhiteSpace(origin))
            .Select(origin => origin.Trim().TrimEnd('/'))
            .Distinct(StringComparer.OrdinalIgnoreCase)
            .ToArray();
    }
}
