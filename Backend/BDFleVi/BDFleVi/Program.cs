using System.Text.Json.Serialization;
using System.Text;
using System.Threading.RateLimiting;
using Microsoft.AspNetCore.Http.Features;
using Microsoft.AspNetCore.Authentication.JwtBearer;
using Microsoft.AspNetCore.Identity;
using Microsoft.AspNetCore.RateLimiting;
using Microsoft.IdentityModel.Tokens;
using BDFleVi.Application.Abstractions.Parsing;
using BDFleVi.Application.Abstractions.Preprocessing;
using BDFleVi.Application.Abstractions.Repositories;
using BDFleVi.Application.Abstractions.Services;
using BDFleVi.Application.Abstractions.Storage;
using BDFleVi.Application.Abstractions.Validation;
using BDFleVi.Application.Abstractions.Visualization;
using BDFleVi.Application.Errors;
using BDFleVi.Application.Parsing;
using BDFleVi.Application.Preprocessing;
using BDFleVi.Application.Security;
using BDFleVi.Application.Services;
using BDFleVi.Application.Validation;
using BDFleVi.Application.Visualization;
using BDFleVi.Infrastructure.Errors;
using BDFleVi.Infrastructure.Persistence;
using BDFleVi.Infrastructure.Security;
using BDFleVi.Infrastructure.Storage;
using BDFleVi.Options;
using Microsoft.Extensions.Options;
using MongoDB.Driver;

var builder = WebApplication.CreateBuilder(args);

const string frontendCorsPolicy = "Frontend";
const long maxUploadSizeBytes = 100 * 1024 * 1024;

builder.WebHost.ConfigureKestrel(options =>
{
    options.Limits.MaxRequestBodySize = maxUploadSizeBytes;
});

builder.Services
    .AddControllers()
    .AddJsonOptions(options =>
    {
        options.JsonSerializerOptions.Converters.Add(new JsonStringEnumConverter());
    });
builder.Services.AddOpenApi();
builder.Services.AddTransient<ApiExceptionHandlingMiddleware>();
builder.Services.Configure<FormOptions>(options =>
{
    options.MultipartBodyLengthLimit = maxUploadSizeBytes;
});

builder.Services.Configure<MongoDbOptions>(
    builder.Configuration.GetSection(MongoDbOptions.SectionName));
builder.Services.Configure<JwtOptions>(
    builder.Configuration.GetSection(JwtOptions.SectionName));
builder.Services.Configure<VisualizationJobOptions>(
    builder.Configuration.GetSection(VisualizationJobOptions.SectionName));

var jwtOptions = builder.Configuration
    .GetSection(JwtOptions.SectionName)
    .Get<JwtOptions>() ?? new JwtOptions();

if (string.IsNullOrWhiteSpace(jwtOptions.SigningKey))
{
    throw new InvalidOperationException("JWT signing key is not configured.");
}

builder.Services
    .AddAuthentication(JwtBearerDefaults.AuthenticationScheme)
    .AddJwtBearer(options =>
    {
        options.TokenValidationParameters = new TokenValidationParameters
        {
            ValidateIssuer = true,
            ValidIssuer = jwtOptions.Issuer,
            ValidateAudience = true,
            ValidAudience = jwtOptions.Audience,
            ValidateIssuerSigningKey = true,
            IssuerSigningKey = new SymmetricSecurityKey(Encoding.UTF8.GetBytes(jwtOptions.SigningKey)),
            ValidateLifetime = true,
            ClockSkew = TimeSpan.FromMinutes(1)
        };
    });
builder.Services.AddAuthorization();

builder.Services.AddSingleton<IMongoClient>(serviceProvider =>
{
    var options = serviceProvider.GetRequiredService<IOptions<MongoDbOptions>>().Value;

    if (string.IsNullOrWhiteSpace(options.ConnectionString))
    {
        throw new InvalidOperationException("MongoDB connection string is not configured.");
    }

    return new MongoClient(options.ConnectionString);
});

builder.Services.AddScoped(serviceProvider =>
{
    var options = serviceProvider.GetRequiredService<IOptions<MongoDbOptions>>().Value;
    var client = serviceProvider.GetRequiredService<IMongoClient>();

    if (string.IsNullOrWhiteSpace(options.DatabaseName))
    {
        throw new InvalidOperationException("MongoDB database name is not configured.");
    }

    return client.GetDatabase(options.DatabaseName);
});
builder.Services.AddScoped<IDatasetRepository, MongoDatasetRepository>();
builder.Services.AddScoped<IVisualizationJobRepository, MongoVisualizationJobRepository>();
builder.Services.AddScoped<IUserRepository, MongoUserRepository>();
builder.Services.AddScoped<IDatasetStorage, FileSystemDatasetStorage>();
builder.Services.AddScoped<IDatasetValidator, DatasetValidator>();
builder.Services.AddScoped<IPasswordHasher<BDFleVi.Domain.Users.ApplicationUser>, PasswordHasher<BDFleVi.Domain.Users.ApplicationUser>>();
builder.Services.AddScoped<IAuthService, AuthService>();
builder.Services.AddScoped<IJwtTokenService, JwtTokenService>();
builder.Services.AddScoped<IDatasetParser, CsvDatasetParser>();
builder.Services.AddScoped<IDatasetParser, JsonDatasetParser>();
builder.Services.AddScoped<IDatasetParserFactory, DatasetParserFactory>();
builder.Services.AddScoped<IDatasetUploadService, DatasetUploadService>();
builder.Services.AddScoped<IUploadStrategy, DatasetUploadService>();
builder.Services.AddScoped<IDatasetQueryService, DatasetQueryService>();
builder.Services.AddScoped<IDatasetDeletionService, DatasetDeletionService>();
builder.Services.AddScoped<IVisualizationService, VisualizationService>();
builder.Services.AddScoped<IFilteringService, FilteringService>();
builder.Services.AddScoped<INullHandlingStrategy, DropNullHandlingStrategy>();
builder.Services.AddScoped<INullHandlingStrategy, FillWithMeanNullHandlingStrategy>();
builder.Services.AddScoped<INullHandlingStrategy, InterpolateNullHandlingStrategy>();
builder.Services.AddScoped<INormalizationStrategy, NoNormalizationStrategy>();
builder.Services.AddScoped<INormalizationStrategy, MinMaxNormalizationStrategy>();
builder.Services.AddScoped<INormalizationStrategy, ZScoreNormalizationStrategy>();
builder.Services.AddScoped<IBinnedAggregationStrategy, BinnedAggregationStrategy>();
builder.Services.AddScoped<IPreprocessingPipeline, PreprocessingPipeline>();
builder.Services.AddScoped<IEChartsPayloadMapper, EChartsPayloadMapper>();
builder.Services.AddScoped<IVisualizationStreamProcessor, VisualizationStreamProcessor>();
builder.Services.AddSingleton<IVisualizationJobService, PersistentVisualizationJobService>();
builder.Services.AddHostedService<VisualizationJobCleanupService>();
builder.Services.AddScoped<IMongoDbInitializer, MongoDbInitializer>();

var configuredCorsOrigins = builder.Configuration
    .GetSection(CorsPolicyOptions.SectionName)
    .Get<CorsPolicyOptions>()?.AllowedOrigins;
var allowedOrigins = CorsPolicyOptions.BuildAllowedOrigins(
    configuredCorsOrigins,
    builder.Environment.IsDevelopment())
    .ToArray();

builder.Services.AddCors(options =>
{
    options.AddPolicy(frontendCorsPolicy, policy =>
    {
        policy
            .WithOrigins(allowedOrigins)
            .AllowAnyHeader()
            .AllowAnyMethod();
    });
});
builder.Services.AddRateLimiter(options =>
{
    options.RejectionStatusCode = StatusCodes.Status429TooManyRequests;
    options.OnRejected = async (context, cancellationToken) =>
    {
        var httpContext = context.HttpContext;
        httpContext.Response.StatusCode = StatusCodes.Status429TooManyRequests;
        httpContext.Response.ContentType = "application/json";

        var response = new ApiErrorResponse(
            $"https://bdflevi.local/errors/{ApiErrorCode.RateLimitExceeded}",
            "Rate limit exceeded.",
            StatusCodes.Status429TooManyRequests,
            ApiErrorCode.RateLimitExceeded.ToString(),
            "Too many requests. Please wait a moment and try again.",
            httpContext.TraceIdentifier);

        await httpContext.Response.WriteAsJsonAsync(response, cancellationToken);
    };

    options.AddPolicy(RateLimitPolicyNames.Auth, context => RateLimitPartition.GetFixedWindowLimiter(
        GetClientPartitionKey(context),
        _ => new FixedWindowRateLimiterOptions
        {
            AutoReplenishment = true,
            PermitLimit = 10,
            QueueLimit = 0,
            Window = TimeSpan.FromMinutes(1)
        }));
    options.AddPolicy(RateLimitPolicyNames.Upload, context => RateLimitPartition.GetFixedWindowLimiter(
        GetClientPartitionKey(context),
        _ => new FixedWindowRateLimiterOptions
        {
            AutoReplenishment = true,
            PermitLimit = 5,
            QueueLimit = 0,
            Window = TimeSpan.FromMinutes(5)
        }));
    options.AddPolicy(RateLimitPolicyNames.VisualizationJobs, context => RateLimitPartition.GetFixedWindowLimiter(
        GetClientPartitionKey(context),
        _ => new FixedWindowRateLimiterOptions
        {
            AutoReplenishment = true,
            PermitLimit = 20,
            QueueLimit = 0,
            Window = TimeSpan.FromMinutes(1)
        }));
});

var app = builder.Build();

using (var scope = app.Services.CreateScope())
{
    var initializer = scope.ServiceProvider.GetRequiredService<IMongoDbInitializer>();
    await initializer.InitializeAsync(CancellationToken.None);
}

if (app.Environment.IsDevelopment())
{
    app.MapOpenApi();
}

app.UseMiddleware<ApiExceptionHandlingMiddleware>();
app.UseMiddleware<SecurityHeadersMiddleware>();
app.UseHttpsRedirection();
app.UseRouting();
app.UseRateLimiter();
app.UseCors(frontendCorsPolicy);
app.UseAuthentication();
app.UseAuthorization();

app.MapControllers();
app.MapGet("/", () => Results.Redirect("/health"));

app.Run();

static string GetClientPartitionKey(HttpContext context)
{
    return context.Connection.RemoteIpAddress?.ToString() ?? "unknown-client";
}

public partial class Program;
