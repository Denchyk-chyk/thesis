using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.AspNetCore.Hosting;
using System.Text;
using Microsoft.AspNetCore.Authentication.JwtBearer;
using Microsoft.AspNetCore.TestHost;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.IdentityModel.Tokens;
using MongoDB.Driver;

namespace BDFleVi.Tests.Integration;

public sealed class IntegrationTestWebApplicationFactory : WebApplicationFactory<Program>, IAsyncLifetime
{
    private const string MongoConnectionString = "mongodb://127.0.0.1:27017";
    private const string JwtIssuer = "BDFleVi.Api";
    private const string JwtAudience = "BDFleVi.Client";
    private const string JwtSigningKey = "BDFleVi-integration-test-signing-key-2026-change-before-production";
    private readonly MongoClient mongoClient = new(MongoConnectionString);

    public string DatabaseName { get; } = $"bdflevi_integration_{Guid.NewGuid():N}";

    protected override void ConfigureWebHost(Microsoft.AspNetCore.Hosting.IWebHostBuilder builder)
    {
        builder.UseEnvironment("IntegrationTesting");
        builder.ConfigureAppConfiguration((_, configuration) =>
        {
            configuration.AddInMemoryCollection(new Dictionary<string, string?>
            {
                ["MongoDb:ConnectionString"] = MongoConnectionString,
                ["MongoDb:DatabaseName"] = DatabaseName,
                ["Jwt:Issuer"] = JwtIssuer,
                ["Jwt:Audience"] = JwtAudience,
                ["Jwt:SigningKey"] = JwtSigningKey,
                ["Jwt:ExpiresInMinutes"] = "60",
                ["Cors:AllowedOrigins:0"] = "http://127.0.0.1:5173",
                ["VisualizationJobs:MaxActiveJobsPerUser"] = "3",
                ["VisualizationJobs:RetentionDays"] = "7",
                ["VisualizationJobs:CleanupIntervalMinutes"] = "60",
                ["VisualizationJobs:CleanupBatchSize"] = "500"
            });
        });
        builder.ConfigureTestServices(services =>
        {
            services.PostConfigure<JwtBearerOptions>(JwtBearerDefaults.AuthenticationScheme, options =>
            {
                options.TokenValidationParameters = new TokenValidationParameters
                {
                    ValidateIssuer = true,
                    ValidIssuer = JwtIssuer,
                    ValidateAudience = true,
                    ValidAudience = JwtAudience,
                    ValidateIssuerSigningKey = true,
                    IssuerSigningKey = new SymmetricSecurityKey(Encoding.UTF8.GetBytes(JwtSigningKey)),
                    ValidateLifetime = true,
                    ClockSkew = TimeSpan.FromMinutes(1)
                };
            });
        });
    }

    public IMongoDatabase GetDatabase()
    {
        return mongoClient.GetDatabase(DatabaseName);
    }

    public async Task InitializeAsync()
    {
        using var cancellation = new CancellationTokenSource(TimeSpan.FromSeconds(5));
        await mongoClient.GetDatabase("admin")
            .RunCommandAsync((Command<MongoDB.Bson.BsonDocument>)"{ ping: 1 }", cancellationToken: cancellation.Token);
    }

    public new async Task DisposeAsync()
    {
        using var cancellation = new CancellationTokenSource(TimeSpan.FromSeconds(10));
        await mongoClient.DropDatabaseAsync(DatabaseName, cancellation.Token);
        await base.DisposeAsync();
    }
}
