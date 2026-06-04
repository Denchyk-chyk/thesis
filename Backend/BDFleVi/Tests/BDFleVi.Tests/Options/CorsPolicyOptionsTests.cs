using BDFleVi.Options;

namespace BDFleVi.Tests.Options;

public sealed class CorsPolicyOptionsTests
{
    [Fact]
    public void BuildAllowedOrigins_IncludesFrontendAndSwaggerOriginsInDevelopment()
    {
        var origins = CorsPolicyOptions.BuildAllowedOrigins(
            ["http://localhost:5173/"],
            includeDevelopmentOrigins: true);

        Assert.Contains("http://localhost:5173", origins);
        Assert.Contains("http://127.0.0.1:5173", origins);
        Assert.Contains("http://localhost:5255", origins);
        Assert.Contains("https://localhost:7144", origins);
        Assert.Equal(origins.Count, origins.Distinct(StringComparer.OrdinalIgnoreCase).Count());
    }

    [Fact]
    public void BuildAllowedOrigins_UsesOnlyConfiguredOriginsOutsideDevelopment()
    {
        var origins = CorsPolicyOptions.BuildAllowedOrigins(
            ["https://client.example.com/"],
            includeDevelopmentOrigins: false);

        Assert.Equal(["https://client.example.com"], origins);
    }
}
