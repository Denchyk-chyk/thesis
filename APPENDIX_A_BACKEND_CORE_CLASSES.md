# Додаток А. Основні класи backend-частини BDFleVi

У цьому додатку наведено 10 ключових файлів backend-частини, які найкраще демонструють архітектуру застосунку: конфігурацію API, автентифікацію, роботу з dataset, валідацію, MongoDB persistence, lifecycle visualization jobs та streaming pipeline.

## А.1 Backend/BDFleVi/BDFleVi/Program.cs

Composition root застосунку: реєструє залежності, middleware, CORS, rate limiting, authentication/authorization, MongoDB initialization та API pipeline.

```csharp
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
```

## А.2 Backend/BDFleVi/BDFleVi/Application/Services/AuthService.cs

Application service для реєстрації, входу та refresh-flow користувача; координує user repository, перевірку паролів і генерацію JWT.

```csharp
using BDFleVi.Application.Abstractions.Repositories;
using BDFleVi.Application.Abstractions.Services;
using BDFleVi.Application.Contracts.Auth;
using BDFleVi.Application.Errors;
using BDFleVi.Domain.Users;
using Microsoft.AspNetCore.Identity;
using System.Net.Mail;

namespace BDFleVi.Application.Services;

public sealed class AuthService : IAuthService
{
    private static readonly string[] DefaultRoles = ["User"];
    private const int MaxEmailLength = 254;
    private const int MaxPasswordLength = 128;
    private const int MaxDisplayNameLength = 100;

    private readonly IUserRepository userRepository;
    private readonly IPasswordHasher<ApplicationUser> passwordHasher;
    private readonly IJwtTokenService jwtTokenService;

    public AuthService(
        IUserRepository userRepository,
        IPasswordHasher<ApplicationUser> passwordHasher,
        IJwtTokenService jwtTokenService)
    {
        this.userRepository = userRepository;
        this.passwordHasher = passwordHasher;
        this.jwtTokenService = jwtTokenService;
    }

    public async Task<AuthResponse> RegisterAsync(RegisterRequest request, CancellationToken cancellationToken)
    {
        ValidateRegisterRequest(request);

        var normalizedEmail = NormalizeEmail(request.Email);
        var existingUser = await userRepository.GetByNormalizedEmailAsync(normalizedEmail, cancellationToken);
        if (existingUser is not null)
        {
            throw new ApiException(ApiErrorCode.Conflict, "User with this email already exists.", StatusCodes.Status409Conflict);
        }

        var userWithoutPassword = new ApplicationUser(
            Guid.NewGuid().ToString("N"),
            request.Email.Trim(),
            normalizedEmail,
            request.DisplayName.Trim(),
            string.Empty,
            DefaultRoles,
            DateTimeOffset.UtcNow);

        var passwordHash = passwordHasher.HashPassword(userWithoutPassword, request.Password);
        var user = userWithoutPassword with { PasswordHash = passwordHash };

        await userRepository.AddAsync(user, cancellationToken);
        return jwtTokenService.CreateToken(user);
    }

    public async Task<AuthResponse> LoginAsync(LoginRequest request, CancellationToken cancellationToken)
    {
        ValidateLoginRequest(request);

        var user = await userRepository.GetByNormalizedEmailAsync(NormalizeEmail(request.Email), cancellationToken);
        if (user is null)
        {
            throw ApiException.Validation("Invalid email or password.");
        }

        var result = passwordHasher.VerifyHashedPassword(user, user.PasswordHash, request.Password);
        if (result == PasswordVerificationResult.Failed)
        {
            throw ApiException.Validation("Invalid email or password.");
        }

        return jwtTokenService.CreateToken(user);
    }

    public async Task<AuthResponse> RefreshAsync(string userId, CancellationToken cancellationToken)
    {
        if (string.IsNullOrWhiteSpace(userId))
        {
            throw ApiException.Forbidden("Authenticated user id claim is missing.");
        }

        var user = await userRepository.GetByIdAsync(userId, cancellationToken);
        if (user is null)
        {
            throw ApiException.Forbidden("Authenticated user no longer exists.");
        }

        return jwtTokenService.CreateToken(user);
    }

    private static void ValidateRegisterRequest(RegisterRequest request)
    {
        if (request is null)
        {
            throw ApiException.Validation("Registration request body is required.");
        }

        if (string.IsNullOrWhiteSpace(request.Email) ||
            string.IsNullOrWhiteSpace(request.Password) ||
            string.IsNullOrWhiteSpace(request.DisplayName))
        {
            throw ApiException.Validation("Email, password, and display name are required.");
        }

        if (request.Password.Length < 8)
        {
            throw ApiException.Validation("Password must contain at least 8 characters.");
        }

        ValidateEmail(request.Email);
        ValidateDisplayName(request.DisplayName);
        ValidatePasswordStrength(request.Password);
    }

    private static void ValidateLoginRequest(LoginRequest request)
    {
        if (request is null)
        {
            throw ApiException.Validation("Login request body is required.");
        }

        if (string.IsNullOrWhiteSpace(request.Email) || string.IsNullOrWhiteSpace(request.Password))
        {
            throw ApiException.Validation("Email and password are required.");
        }

        ValidateEmail(request.Email);
    }

    private static string NormalizeEmail(string email)
    {
        return email.Trim().ToUpperInvariant();
    }

    private static void ValidateEmail(string email)
    {
        var trimmed = email.Trim();
        if (trimmed.Length > MaxEmailLength)
        {
            throw ApiException.Validation("Email must not exceed 254 characters.");
        }

        try
        {
            var address = new MailAddress(trimmed);
            if (!string.Equals(address.Address, trimmed, StringComparison.OrdinalIgnoreCase))
            {
                throw ApiException.Validation("Email format is invalid.");
            }
        }
        catch (FormatException)
        {
            throw ApiException.Validation("Email format is invalid.");
        }
    }

    private static void ValidateDisplayName(string displayName)
    {
        var trimmed = displayName.Trim();
        if (trimmed.Length > MaxDisplayNameLength)
        {
            throw ApiException.Validation("Display name must not exceed 100 characters.");
        }

        if (trimmed.Any(char.IsControl))
        {
            throw ApiException.Validation("Display name must not contain control characters.");
        }
    }

    private static void ValidatePasswordStrength(string password)
    {
        if (password.Length > MaxPasswordLength)
        {
            throw ApiException.Validation("Password must not exceed 128 characters.");
        }

        if (password.Any(char.IsWhiteSpace))
        {
            throw ApiException.Validation("Password must not contain whitespace.");
        }

        if (!password.Any(char.IsUpper) ||
            !password.Any(char.IsLower) ||
            !password.Any(char.IsDigit) ||
            !password.Any(character => !char.IsLetterOrDigit(character)))
        {
            throw ApiException.Validation("Password must include uppercase, lowercase, digit, and symbol characters.");
        }
    }
}
```

## А.3 Backend/BDFleVi/BDFleVi/Application/Services/DatasetUploadService.cs

Сервіс завантаження dataset: валідовує файл, парсить CSV/JSON, зберігає raw file, metadata та parsed records у MongoDB.

```csharp
using BDFleVi.Application.Abstractions.Parsing;
using BDFleVi.Application.Abstractions.Repositories;
using BDFleVi.Application.Abstractions.Services;
using BDFleVi.Application.Abstractions.Storage;
using BDFleVi.Application.Abstractions.Validation;
using BDFleVi.Application.Contracts.Datasets;
using BDFleVi.Application.Mapping;
using BDFleVi.Domain.Datasets;

namespace BDFleVi.Application.Services;

public sealed class DatasetUploadService : IDatasetUploadService, IUploadStrategy
{
    private const int RecordInsertBatchSize = 1_000;

    private readonly IDatasetValidator validator;
    private readonly IDatasetParserFactory parserFactory;
    private readonly IDatasetRepository repository;
    private readonly IDatasetStorage storage;

    public DatasetUploadService(
        IDatasetValidator validator,
        IDatasetParserFactory parserFactory,
        IDatasetRepository repository,
        IDatasetStorage storage)
    {
        this.validator = validator;
        this.parserFactory = parserFactory;
        this.repository = repository;
        this.storage = storage;
    }

    public async Task<DatasetUploadResult> UploadAsync(DatasetUploadRequest request, CancellationToken cancellationToken)
    {
        await validator.ValidateUploadAsync(request, cancellationToken);

        var parser = parserFactory.Create(request.Format);
        var datasetId = Guid.NewGuid().ToString("N");
        string? storageKey = null;

        try
        {
            storageKey = await storage.SaveAsync(datasetId, request.FileName, request.Content, cancellationToken);

            await using var inspectionStream = await storage.OpenReadAsync(storageKey, cancellationToken);
            var inspection = await parser.InspectAsync(inspectionStream, cancellationToken);

            var metadata = new DatasetMetadata(
                datasetId,
                request.OwnerId,
                request.FileName,
                request.Format,
                storageKey,
                inspectionStream.CanSeek ? inspectionStream.Length : 0,
                inspection.RecordCount,
                inspection.Columns,
                DatasetProcessingStatus.Ready,
                DateTimeOffset.UtcNow);

            await repository.AddMetadataAsync(metadata, cancellationToken);

            await using var recordsStream = await storage.OpenReadAsync(storageKey, cancellationToken);
            await PersistRecordsAsync(parser, datasetId, recordsStream, cancellationToken);

            return new DatasetUploadResult(
                datasetId,
                metadata.FileName,
                metadata.RecordCount,
                metadata.Columns.Select(column => column.ToDto()).ToArray());
        }
        catch
        {
            await repository.DeleteAsync(datasetId, CancellationToken.None);

            if (storageKey is not null)
            {
                await storage.DeleteAsync(storageKey, CancellationToken.None);
            }

            throw;
        }
    }

    private async Task PersistRecordsAsync(
        IDatasetParser parser,
        string datasetId,
        Stream recordsStream,
        CancellationToken cancellationToken)
    {
        var batch = new List<DatasetRecord>(RecordInsertBatchSize);

        await foreach (var record in parser.ReadRecordsAsync(datasetId, recordsStream, cancellationToken))
        {
            batch.Add(record);

            if (batch.Count == RecordInsertBatchSize)
            {
                await repository.AddRecordsAsync(datasetId, batch, cancellationToken);
                batch.Clear();
            }
        }

        if (batch.Count > 0)
        {
            await repository.AddRecordsAsync(datasetId, batch, cancellationToken);
        }
    }
}
```

## А.4 Backend/BDFleVi/BDFleVi/Application/Validation/DatasetValidator.cs

Центральна валідація dataset-файлів, preprocessing options, колонок, фільтрів, chart type та streaming strategy.

```csharp
using BDFleVi.Application.Abstractions.Validation;
using BDFleVi.Application.Contracts.Datasets;
using BDFleVi.Application.Contracts.Preprocessing;
using BDFleVi.Application.Errors;
using BDFleVi.Application.Preprocessing;
using BDFleVi.Domain.Datasets;
using BDFleVi.Domain.Preprocessing;

namespace BDFleVi.Application.Validation;

public sealed class DatasetValidator : IDatasetValidator
{
    private const long MaxUploadSizeBytes = 100 * 1024 * 1024;
    private const int MaxFileNameLength = 255;
    private const int ContentSniffBytes = 512;
    private static readonly HashSet<string> CsvContentTypes = new(StringComparer.OrdinalIgnoreCase)
    {
        "text/csv",
        "application/csv",
        "application/vnd.ms-excel"
    };

    private static readonly HashSet<string> JsonContentTypes = new(StringComparer.OrdinalIgnoreCase)
    {
        "application/json",
        "text/json"
    };

    private static readonly HashSet<string> EqualityOperators = new(StringComparer.OrdinalIgnoreCase)
    {
        "eq",
        "=",
        "==",
        "ne",
        "!="
    };

    private static readonly HashSet<string> NumericOperators = new(StringComparer.OrdinalIgnoreCase)
    {
        "gt",
        ">",
        "gte",
        ">=",
        "lt",
        "<",
        "lte",
        "<="
    };

    private static readonly HashSet<string> ChartTypes = new(StringComparer.OrdinalIgnoreCase)
    {
        "line",
        "bar",
        "scatter"
    };

    private static readonly HashSet<string> StreamingStrategies = new(StringComparer.OrdinalIgnoreCase)
    {
        Contracts.Preprocessing.StreamingStrategies.OverviewFirst,
        Contracts.Preprocessing.StreamingStrategies.Chronological
    };

    public async Task ValidateUploadAsync(DatasetUploadRequest request, CancellationToken cancellationToken)
    {
        if (string.IsNullOrWhiteSpace(request.OwnerId))
        {
            throw ApiException.Validation("Dataset owner is required.");
        }

        if (string.IsNullOrWhiteSpace(request.FileName))
        {
            throw ApiException.Validation("Dataset file name is required.");
        }

        var fileName = request.FileName.Trim();
        if (fileName.Length > MaxFileNameLength)
        {
            throw ApiException.Validation("Dataset file name is too long.");
        }

        if (fileName.Contains('/') ||
            fileName.Contains('\\') ||
            !string.Equals(Path.GetFileName(fileName), fileName, StringComparison.Ordinal))
        {
            throw ApiException.Validation("Dataset file name must not contain path segments.");
        }

        if (fileName.IndexOfAny(Path.GetInvalidFileNameChars()) >= 0)
        {
            throw ApiException.Validation("Dataset file name contains invalid characters.");
        }

        if (request.Content is null || !request.Content.CanRead)
        {
            throw ApiException.Validation("Dataset content must be readable.");
        }

        if (request.ContentLength > MaxUploadSizeBytes ||
            request.Content.CanSeek && request.Content.Length > MaxUploadSizeBytes)
        {
            throw ApiException.Validation("Dataset file is too large for the MVP upload limit.");
        }

        if (!Enum.IsDefined(request.Format))
        {
            throw ApiException.Validation($"Dataset file format '{request.Format}' is not supported.");
        }

        var extension = Path.GetExtension(fileName);
        if (request.Format == DatasetFileFormat.Csv &&
            !string.Equals(extension, ".csv", StringComparison.OrdinalIgnoreCase))
        {
            throw ApiException.Validation("CSV uploads must use the .csv file extension.");
        }

        if (request.Format == DatasetFileFormat.Json &&
            !string.Equals(extension, ".json", StringComparison.OrdinalIgnoreCase))
        {
            throw ApiException.Validation("JSON uploads must use the .json file extension.");
        }

        if (!IsAllowedContentType(request.ContentType, request.Format))
        {
            throw ApiException.Validation("Dataset content type is not allowed for the selected file format.");
        }

        await ValidateContentPrefixAsync(request.Content, request.Format, cancellationToken);
    }

    public Task ValidatePreprocessingAsync(
        PreprocessingOptionsDto options,
        IReadOnlyCollection<DatasetColumn> columns,
        CancellationToken cancellationToken)
    {
        if (options is null)
        {
            throw ApiException.Validation("Preprocessing options are required.");
        }

        if (!Enum.IsDefined(options.NullHandlingMode))
        {
            throw ApiException.Validation($"Null handling mode '{options.NullHandlingMode}' is not supported.");
        }

        if (!Enum.IsDefined(options.NormalizationMode))
        {
            throw ApiException.Validation($"Normalization mode '{options.NormalizationMode}' is not supported.");
        }

        if (!Enum.IsDefined(options.AggregationMethod))
        {
            throw ApiException.Validation($"Aggregation method '{options.AggregationMethod}' is not supported.");
        }

        if (!ChartTypes.Contains(options.ChartType))
        {
            throw ApiException.Validation($"Chart type '{options.ChartType}' is not supported.");
        }

        if (!StreamingStrategies.Contains(options.StreamingStrategy))
        {
            throw ApiException.Validation($"Streaming strategy '{options.StreamingStrategy}' is not supported.");
        }

        if (options.BinSize <= 0)
        {
            throw ApiException.Validation("Aggregation bin size must be greater than zero.");
        }

        if (string.IsNullOrWhiteSpace(options.XAxisColumn))
        {
            throw ApiException.Validation("X-axis column is required.");
        }

        if (string.IsNullOrWhiteSpace(options.YAxisColumn))
        {
            throw ApiException.Validation("Y-axis column is required.");
        }

        if (columns is null || columns.Count == 0)
        {
            throw ApiException.Validation("Dataset must contain at least one column.");
        }

        var columnsByName = BuildColumnLookup(columns);

        var xAxisColumn = FindColumn(columnsByName, options.XAxisColumn, "X-axis");
        var yAxisColumns = GetYAxisColumns(options);

        if (xAxisColumn.Type == DatasetColumnType.Unknown)
        {
            throw ApiException.Validation($"X-axis column '{xAxisColumn.Name}' has an unknown type.");
        }

        foreach (var yAxisColumnName in yAxisColumns)
        {
            var yAxisColumn = FindColumn(columnsByName, yAxisColumnName, "Y-axis");
            if (yAxisColumn.Type != DatasetColumnType.Number)
            {
                throw ApiException.Validation($"Y-axis column '{yAxisColumn.Name}' must be numeric.");
            }
        }

        if (!string.IsNullOrWhiteSpace(options.CategoryColumn))
        {
            var categoryColumn = FindColumn(columnsByName, options.CategoryColumn, "Category");
            if (categoryColumn.Type == DatasetColumnType.Unknown)
            {
                throw ApiException.Validation($"Category column '{categoryColumn.Name}' has an unknown type.");
            }
        }

        var filters = options.Filters ?? throw ApiException.Validation("Filters collection is required.");
        foreach (var filter in filters)
        {
            if (filter is null)
            {
                throw ApiException.Validation("Filter rule is required.");
            }

            ValidateFilter(filter, columnsByName);
        }

        return Task.CompletedTask;
    }

    private static IReadOnlyCollection<string> GetYAxisColumns(PreprocessingOptionsDto options)
    {
        var configuredColumns = options.YAxisColumns
            .Where(column => !string.IsNullOrWhiteSpace(column))
            .Select(column => column.Trim())
            .Distinct(StringComparer.OrdinalIgnoreCase)
            .ToArray();

        if (configuredColumns.Length > 0)
        {
            return configuredColumns;
        }

        if (string.IsNullOrWhiteSpace(options.YAxisColumn))
        {
            throw ApiException.Validation("Y-axis column is required.");
        }

        return [options.YAxisColumn.Trim()];
    }

    private static IReadOnlyDictionary<string, DatasetColumn> BuildColumnLookup(IReadOnlyCollection<DatasetColumn> columns)
    {
        var columnsByName = new Dictionary<string, DatasetColumn>(StringComparer.OrdinalIgnoreCase);

        foreach (var column in columns)
        {
            if (string.IsNullOrWhiteSpace(column.Name))
            {
                throw ApiException.Validation("Dataset contains a column without a name.");
            }

            if (!columnsByName.TryAdd(column.Name.Trim(), column))
            {
                throw ApiException.Validation($"Dataset contains duplicate column '{column.Name}'.");
            }
        }

        return columnsByName;
    }

    private static DatasetColumn FindColumn(
        IReadOnlyDictionary<string, DatasetColumn> columnsByName,
        string columnName,
        string role)
    {
        if (columnsByName.TryGetValue(columnName.Trim(), out var column))
        {
            return column;
        }

        throw ApiException.Validation($"{role} column '{columnName}' does not exist in the dataset.");
    }

    private static void ValidateFilter(
        FilterRuleDto filter,
        IReadOnlyDictionary<string, DatasetColumn> columnsByName)
    {
        if (string.IsNullOrWhiteSpace(filter.Column))
        {
            throw ApiException.Validation("Filter column is required.");
        }

        if (string.IsNullOrWhiteSpace(filter.Operator))
        {
            throw ApiException.Validation($"Filter operator for column '{filter.Column}' is required.");
        }

        if (string.IsNullOrWhiteSpace(filter.Value))
        {
            throw ApiException.Validation($"Filter value for column '{filter.Column}' is required.");
        }

        var column = FindColumn(columnsByName, filter.Column, "Filter");
        var operation = filter.Operator.Trim();

        if (EqualityOperators.Contains(operation))
        {
            return;
        }

        if (NumericOperators.Contains(operation))
        {
            if (column.Type != DatasetColumnType.Number)
            {
                throw ApiException.Validation(
                    $"Filter operator '{operation}' requires numeric column '{column.Name}'.");
            }

            if (!DatasetValue.TryGetNumber(filter.Value, out _))
            {
                throw ApiException.Validation(
                    $"Filter value for numeric column '{column.Name}' must be a number.");
            }

            return;
        }

        if (string.Equals(operation, "contains", StringComparison.OrdinalIgnoreCase))
        {
            if (column.Type != DatasetColumnType.Text)
            {
                throw ApiException.Validation(
                    $"Filter operator 'contains' requires text column '{column.Name}'.");
            }

            return;
        }

        throw ApiException.Validation($"Filter operator '{operation}' is not supported.");
    }

    private static bool IsAllowedContentType(string contentType, DatasetFileFormat format)
    {
        if (string.IsNullOrWhiteSpace(contentType))
        {
            return false;
        }

        var normalized = contentType.Split(';', 2)[0].Trim();
        return format switch
        {
            DatasetFileFormat.Csv => CsvContentTypes.Contains(normalized),
            DatasetFileFormat.Json => JsonContentTypes.Contains(normalized) ||
                                      normalized.EndsWith("+json", StringComparison.OrdinalIgnoreCase),
            _ => false
        };
    }

    private static async Task ValidateContentPrefixAsync(
        Stream content,
        DatasetFileFormat format,
        CancellationToken cancellationToken)
    {
        if (!content.CanSeek)
        {
            return;
        }

        var originalPosition = content.Position;
        var buffer = new byte[ContentSniffBytes];

        try
        {
            content.Position = 0;
            var bytesRead = await content.ReadAsync(buffer.AsMemory(0, buffer.Length), cancellationToken);
            var firstByte = FindFirstMeaningfulByte(buffer.AsSpan(0, bytesRead));

            if (format == DatasetFileFormat.Json &&
                firstByte != (byte)'{' &&
                firstByte != (byte)'[')
            {
                throw ApiException.Validation("JSON uploads must start with an object or array.");
            }

            if (format == DatasetFileFormat.Csv &&
                (firstByte == (byte)'{' || firstByte == (byte)'['))
            {
                throw ApiException.Validation("CSV uploads must not contain JSON content.");
            }
        }
        finally
        {
            content.Position = originalPosition;
        }
    }

    private static byte? FindFirstMeaningfulByte(ReadOnlySpan<byte> bytes)
    {
        var index = HasUtf8ByteOrderMark(bytes) ? 3 : 0;
        for (; index < bytes.Length; index++)
        {
            var value = bytes[index];
            if (value is (byte)' ' or (byte)'\t' or (byte)'\r' or (byte)'\n')
            {
                continue;
            }

            return value;
        }

        return null;
    }

    private static bool HasUtf8ByteOrderMark(ReadOnlySpan<byte> bytes)
    {
        return bytes.Length >= 3 && bytes[0] == 0xEF && bytes[1] == 0xBB && bytes[2] == 0xBF;
    }
}
```

## А.5 Backend/BDFleVi/BDFleVi/Application/Services/PersistentVisualizationJobService.cs

Сервіс життєвого циклу visualization job: створення job, запуск background processing, persistence stream events, replay та cancel.

```csharp
using System.Collections.Concurrent;
using BDFleVi.Application.Abstractions.Repositories;
using BDFleVi.Application.Abstractions.Services;
using BDFleVi.Application.Abstractions.Validation;
using BDFleVi.Application.Abstractions.Visualization;
using BDFleVi.Application.Contracts.Visualization;
using BDFleVi.Application.Errors;
using BDFleVi.Options;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;

namespace BDFleVi.Application.Services;

public sealed class PersistentVisualizationJobService : IVisualizationJobService
{
    private static readonly TimeSpan StreamPollingInterval = TimeSpan.FromMilliseconds(250);

    private readonly ConcurrentDictionary<string, ActiveVisualizationJob> activeJobs = new(StringComparer.Ordinal);
    private readonly IServiceScopeFactory scopeFactory;
    private readonly ILogger<PersistentVisualizationJobService> logger;
    private readonly IOptions<VisualizationJobOptions> options;

    public PersistentVisualizationJobService(
        IServiceScopeFactory scopeFactory,
        ILogger<PersistentVisualizationJobService> logger,
        IOptions<VisualizationJobOptions> options)
    {
        this.scopeFactory = scopeFactory;
        this.logger = logger;
        this.options = options;
    }

    public async Task<VisualizationJobSnapshot> GetAsync(
        string jobId,
        string ownerId,
        CancellationToken cancellationToken)
    {
        await using var scope = scopeFactory.CreateAsyncScope();
        var jobRepository = scope.ServiceProvider.GetRequiredService<IVisualizationJobRepository>();
        var snapshot = await jobRepository.GetAsync(jobId, cancellationToken);

        if (snapshot is null)
        {
            throw ApiException.NotFound("Visualization job was not found.");
        }

        if (!string.Equals(snapshot.OwnerId, ownerId, StringComparison.Ordinal))
        {
            throw ApiException.Forbidden("Visualization job belongs to another user.");
        }

        return snapshot;
    }

    public async Task<VisualizationJobCreatedDto> CreateAsync(
        string ownerId,
        CreateVisualizationJobRequest request,
        CancellationToken cancellationToken)
    {
        if (request is null)
        {
            throw ApiException.Validation("Visualization job request body is required.");
        }

        if (string.IsNullOrWhiteSpace(request.DatasetId))
        {
            throw ApiException.Validation("Dataset id is required.");
        }

        if (request.Options is null)
        {
            throw ApiException.Validation("Visualization options are required.");
        }

        await using var validationScope = scopeFactory.CreateAsyncScope();
        var datasetRepository = validationScope.ServiceProvider.GetRequiredService<IDatasetRepository>();
        var jobRepository = validationScope.ServiceProvider.GetRequiredService<IVisualizationJobRepository>();
        var validator = validationScope.ServiceProvider.GetRequiredService<IDatasetValidator>();
        await DeleteExpiredJobsAsync(jobRepository, cancellationToken);

        var activeJobCount = await jobRepository.CountActiveByOwnerAsync(ownerId, cancellationToken);
        var activeJobLimit = Math.Max(1, options.Value.MaxActiveJobsPerUser);
        if (activeJobCount >= activeJobLimit)
        {
            throw ApiException.Conflict(
                $"Active visualization job limit exceeded. Maximum active jobs per user is {activeJobLimit}.");
        }

        var metadata = await datasetRepository.GetMetadataAsync(request.DatasetId, cancellationToken);
        if (metadata is null)
        {
            throw ApiException.NotFound("Dataset was not found.");
        }

        if (!string.Equals(metadata.OwnerId, ownerId, StringComparison.Ordinal))
        {
            throw ApiException.Forbidden("Dataset belongs to another user.");
        }

        await validator.ValidatePreprocessingAsync(request.Options, metadata.Columns, cancellationToken);

        var jobId = Guid.NewGuid().ToString("N");
        var job = new VisualizationJobSnapshot(
            jobId,
            ownerId,
            request.DatasetId,
            VisualizationJobStatuses.Queued,
            VisualizationJobStages.Queued,
            0,
            0,
            metadata.RecordCount,
            null,
            DateTimeOffset.UtcNow,
            null);

        await jobRepository.AddAsync(job, cancellationToken);

        var activeJob = new ActiveVisualizationJob(jobId, ownerId, request.DatasetId);

        if (!activeJobs.TryAdd(jobId, activeJob))
        {
            throw new InvalidOperationException("Could not create visualization job.");
        }

        await PersistAndPublishAsync(
            jobRepository,
            activeJob,
            new VisualizationStreamEventDto(
                VisualizationStreamEventTypes.Created,
                jobId,
                VisualizationJobStatuses.Queued,
                VisualizationJobStages.Queued,
                0,
                0,
                metadata.RecordCount,
                null,
                null,
                null),
            cancellationToken);

        _ = Task.Run(() => RunJobAsync(activeJob, request), CancellationToken.None);

        return new VisualizationJobCreatedDto(
            jobId,
            VisualizationJobStatuses.Queued,
            $"/api/v1/visualizations/{jobId}/stream");
    }

    public async Task<VisualizationJobSnapshot> CancelAsync(
        string jobId,
        string ownerId,
        CancellationToken cancellationToken)
    {
        await using var scope = scopeFactory.CreateAsyncScope();
        var jobRepository = scope.ServiceProvider.GetRequiredService<IVisualizationJobRepository>();
        var snapshot = await jobRepository.GetAsync(jobId, cancellationToken);

        if (snapshot is null)
        {
            throw ApiException.NotFound("Visualization job was not found.");
        }

        if (!string.Equals(snapshot.OwnerId, ownerId, StringComparison.Ordinal))
        {
            throw ApiException.Forbidden("Visualization job belongs to another user.");
        }

        if (IsTerminal(snapshot.Status))
        {
            return snapshot;
        }

        var canceledEvent = new VisualizationStreamEventDto(
            VisualizationStreamEventTypes.Canceled,
            jobId,
            VisualizationJobStatuses.Canceled,
            VisualizationJobStages.Canceled,
            snapshot.ProgressPercent,
            snapshot.ProcessedRecords,
            snapshot.TotalRecords,
            null,
            null,
            null);

        if (activeJobs.TryGetValue(jobId, out var activeJob))
        {
            activeJob.Cancel();
            await PersistAndPublishAsync(jobRepository, activeJob, canceledEvent, cancellationToken);
        }
        else
        {
            var sequence = await jobRepository.GetLastSequenceAsync(jobId, cancellationToken) + 1;
            await jobRepository.AppendEventAsync(jobId, sequence, canceledEvent, cancellationToken);
            await jobRepository.UpdateFromEventAsync(jobId, canceledEvent, cancellationToken);
        }

        var canceledSnapshot = await jobRepository.GetAsync(jobId, cancellationToken);
        return canceledSnapshot ?? snapshot with
        {
            Status = VisualizationJobStatuses.Canceled,
            Stage = VisualizationJobStages.Canceled,
            CompletedAt = DateTimeOffset.UtcNow
        };
    }

    public async IAsyncEnumerable<VisualizationStreamEventDto> StreamAsync(
        string jobId,
        string ownerId,
        [System.Runtime.CompilerServices.EnumeratorCancellation] CancellationToken cancellationToken)
    {
        await using var scope = scopeFactory.CreateAsyncScope();
        var jobRepository = scope.ServiceProvider.GetRequiredService<IVisualizationJobRepository>();
        var snapshot = await jobRepository.GetAsync(jobId, cancellationToken);

        if (snapshot is null)
        {
            throw ApiException.NotFound("Visualization job was not found.");
        }

        if (!string.Equals(snapshot.OwnerId, ownerId, StringComparison.Ordinal))
        {
            throw ApiException.Forbidden("Visualization job belongs to another user.");
        }

        if (IsTerminal(snapshot.Status))
        {
            await foreach (var storedEvent in jobRepository.StreamEventsAsync(jobId, 0, cancellationToken))
            {
                yield return storedEvent.Event;
            }

            yield break;
        }

        var lastSequence = 0L;
        while (true)
        {
            await foreach (var storedEvent in jobRepository.StreamEventsAsync(jobId, lastSequence, cancellationToken))
            {
                lastSequence = storedEvent.Sequence;
                yield return storedEvent.Event;
            }

            snapshot = await jobRepository.GetAsync(jobId, cancellationToken);
            if (snapshot is null || IsTerminal(snapshot.Status))
            {
                await foreach (var storedEvent in jobRepository.StreamEventsAsync(jobId, lastSequence, cancellationToken))
                {
                    lastSequence = storedEvent.Sequence;
                    yield return storedEvent.Event;
                }

                yield break;
            }

            if (!activeJobs.ContainsKey(jobId))
            {
                var interruptedEvent = new VisualizationStreamEventDto(
                    VisualizationStreamEventTypes.Error,
                    jobId,
                    VisualizationJobStatuses.Failed,
                    VisualizationJobStages.Interrupted,
                    snapshot.ProgressPercent,
                    snapshot.ProcessedRecords,
                    snapshot.TotalRecords,
                    null,
                    null,
                    "Visualization job was interrupted before completion.");
                lastSequence++;
                await jobRepository.AppendEventAsync(jobId, lastSequence, interruptedEvent, cancellationToken);
                await jobRepository.UpdateFromEventAsync(jobId, interruptedEvent, cancellationToken);
                yield return interruptedEvent;
                yield break;
            }

            await Task.Delay(StreamPollingInterval, cancellationToken);
        }
    }

    private async Task RunJobAsync(
        ActiveVisualizationJob activeJob,
        CreateVisualizationJobRequest request)
    {
        try
        {
            await using var scope = scopeFactory.CreateAsyncScope();
            var datasetRepository = scope.ServiceProvider.GetRequiredService<IDatasetRepository>();
            var jobRepository = scope.ServiceProvider.GetRequiredService<IVisualizationJobRepository>();
            var streamProcessor = scope.ServiceProvider.GetRequiredService<IVisualizationStreamProcessor>();

            var metadata = await datasetRepository.GetMetadataAsync(request.DatasetId, activeJob.CancellationToken);
            if (metadata is null)
            {
                throw ApiException.NotFound("Dataset was not found.");
            }

            await foreach (var streamEvent in streamProcessor.StreamAsync(
                activeJob.JobId,
                request.DatasetId,
                metadata.RecordCount,
                token => datasetRepository.StreamRecordsAsync(request.DatasetId, token),
                request.Options,
                activeJob.CancellationToken))
            {
                if (activeJob.IsCancellationRequested)
                {
                    break;
                }

                await PersistAndPublishAsync(jobRepository, activeJob, streamEvent, activeJob.CancellationToken);
            }
        }
        catch (OperationCanceledException) when (activeJob.IsCancellationRequested)
        {
            logger.LogInformation("Visualization job {JobId} was canceled.", activeJob.JobId);
        }
        catch (Exception exception)
        {
            logger.LogError(exception, "Visualization job {JobId} failed.", activeJob.JobId);

            await using var scope = scopeFactory.CreateAsyncScope();
            var jobRepository = scope.ServiceProvider.GetRequiredService<IVisualizationJobRepository>();

            await PersistAndPublishAsync(
                jobRepository,
                activeJob,
                new VisualizationStreamEventDto(
                    VisualizationStreamEventTypes.Error,
                    activeJob.JobId,
                    VisualizationJobStatuses.Failed,
                    VisualizationJobStages.Failed,
                    null,
                    0,
                    null,
                    null,
                    null,
                    GetSafeErrorMessage(exception)),
                CancellationToken.None);
        }
        finally
        {
            activeJobs.TryRemove(activeJob.JobId, out _);
        }
    }

    private static async Task PersistAndPublishAsync(
        IVisualizationJobRepository jobRepository,
        ActiveVisualizationJob activeJob,
        VisualizationStreamEventDto streamEvent,
        CancellationToken cancellationToken)
    {
        var sequence = activeJob.NextSequence();
        await jobRepository.AppendEventAsync(activeJob.JobId, sequence, streamEvent, cancellationToken);
        await jobRepository.UpdateFromEventAsync(activeJob.JobId, streamEvent, cancellationToken);
    }

    private static bool IsTerminal(string status)
    {
        return string.Equals(status, VisualizationJobStatuses.Completed, StringComparison.OrdinalIgnoreCase) ||
            string.Equals(status, VisualizationJobStatuses.Failed, StringComparison.OrdinalIgnoreCase) ||
            string.Equals(status, VisualizationJobStatuses.Canceled, StringComparison.OrdinalIgnoreCase);
    }

    private static string GetSafeErrorMessage(Exception exception)
    {
        return exception is ApiException ? exception.Message : "Visualization job failed unexpectedly.";
    }

    private async Task DeleteExpiredJobsAsync(
        IVisualizationJobRepository jobRepository,
        CancellationToken cancellationToken)
    {
        if (options.Value.RetentionDays <= 0)
        {
            return;
        }

        var cutoff = DateTimeOffset.UtcNow.AddDays(-options.Value.RetentionDays);
        await jobRepository.DeleteTerminalJobsOlderThanAsync(
            cutoff,
            Math.Max(1, options.Value.CleanupBatchSize),
            cancellationToken);
    }

    private sealed class ActiveVisualizationJob
    {
        private readonly CancellationTokenSource cancellationTokenSource = new();
        private long sequence;

        public ActiveVisualizationJob(
            string jobId,
            string ownerId,
            string datasetId)
        {
            JobId = jobId;
            OwnerId = ownerId;
            DatasetId = datasetId;
        }

        public string JobId { get; }

        public string OwnerId { get; }

        public string DatasetId { get; }

        public CancellationToken CancellationToken => cancellationTokenSource.Token;

        public bool IsCancellationRequested => cancellationTokenSource.IsCancellationRequested;

        public void Cancel()
        {
            cancellationTokenSource.Cancel();
        }

        public long NextSequence()
        {
            return Interlocked.Increment(ref sequence);
        }
    }
}
```

## А.6 Backend/BDFleVi/BDFleVi/Application/Visualization/VisualizationStreamProcessor.cs

Основний streaming processor: виконує preprocessing passes, binned aggregation, normalization, category series та генерує NDJSON stream events.

```csharp
using System.Runtime.CompilerServices;
using BDFleVi.Application.Abstractions.Visualization;
using BDFleVi.Application.Contracts.Preprocessing;
using BDFleVi.Application.Contracts.Visualization;
using BDFleVi.Application.Preprocessing;
using BDFleVi.Domain.Datasets;
using BDFleVi.Domain.Preprocessing;

namespace BDFleVi.Application.Visualization;

public sealed class VisualizationStreamProcessor : IVisualizationStreamProcessor
{
    public async Task<VisualizationPayloadDto> BuildPayloadAsync(
        string datasetId,
        int sourceRecordCount,
        Func<CancellationToken, IAsyncEnumerable<DatasetRecord>> sourceFactory,
        PreprocessingOptionsDto options,
        CancellationToken cancellationToken)
    {
        var seriesData = new Dictionary<string, List<double?>>(StringComparer.OrdinalIgnoreCase);
        var xAxis = new List<string>();
        VisualizationMetadataDto? metadata = null;
        var payloadOptions = options with { StreamingStrategy = StreamingStrategies.Chronological };

        await foreach (var streamEvent in StreamAsync(
            "sync",
            datasetId,
            sourceRecordCount,
            sourceFactory,
            payloadOptions,
            cancellationToken))
        {
            if (streamEvent.Point is not null)
            {
                xAxis.Add(streamEvent.Point.X);
                foreach (var seriesValue in streamEvent.Point.SeriesValues)
                {
                    if (!seriesData.TryGetValue(seriesValue.Key, out var values))
                    {
                        values = Enumerable.Repeat<double?>(null, Math.Max(0, xAxis.Count - 1)).ToList();
                        seriesData[seriesValue.Key] = values;
                    }

                    values.Add(seriesValue.Value);
                }

                foreach (var values in seriesData.Values.Where(values => values.Count < xAxis.Count))
                {
                    values.Add(null);
                }
            }

            if (streamEvent.Metadata is not null)
            {
                metadata = streamEvent.Metadata;
            }
        }

        return new VisualizationPayloadDto(
            datasetId,
            xAxis,
            seriesData.Count == 0
                ? []
                : seriesData.Select(series => new ChartSeriesDto(series.Key, options.ChartType, series.Value)).ToArray(),
            metadata ?? new VisualizationMetadataDto(sourceRecordCount, xAxis.Count, Math.Max(1, options.BinSize), DateTimeOffset.UtcNow));
    }

    public async IAsyncEnumerable<VisualizationStreamEventDto> StreamAsync(
        string jobId,
        string datasetId,
        int sourceRecordCount,
        Func<CancellationToken, IAsyncEnumerable<DatasetRecord>> sourceFactory,
        PreprocessingOptionsDto options,
        [EnumeratorCancellation] CancellationToken cancellationToken)
    {
        var progressPlan = ProgressPlan.Create(options);
        yield return Progress(jobId, VisualizationJobStages.Preparing, 0, 0, sourceRecordCount);

        var meanValues = new Dictionary<string, double>(StringComparer.OrdinalIgnoreCase);
        if (options.NullHandlingMode == NullHandlingMode.FillWithMean)
        {
            var pass = progressPlan.NextPass(VisualizationJobStages.ComputingMean);
            await foreach (var update in RunMeanPassAsync(jobId, sourceRecordCount, sourceFactory, options, pass, cancellationToken))
            {
                if (update.Event is not null)
                {
                    yield return update.Event;
                }

                if (update.MeanValues is not null)
                {
                    meanValues = update.MeanValues;
                }
            }
        }

        IReadOnlyDictionary<string, NormalizationStats> normalizationStats =
            new Dictionary<string, NormalizationStats>(StringComparer.OrdinalIgnoreCase);
        if (options.NormalizationMode != NormalizationMode.None)
        {
            var pass = progressPlan.NextPass(VisualizationJobStages.ComputingNormalizationStats);
            await foreach (var update in RunNormalizationPassAsync(
                jobId,
                sourceRecordCount,
                sourceFactory,
                options,
                meanValues,
                pass,
                cancellationToken))
            {
                if (update.Event is not null)
                {
                    yield return update.Event;
                }

                if (update.IsResult)
                {
                    normalizationStats = update.Stats ?? normalizationStats;
                }
            }
        }

        var renderedPointCount = 0;
        var streamingPass = progressPlan.NextPass(VisualizationJobStages.StreamingPoints);
        await foreach (var streamEvent in RunStreamingPassAsync(
            jobId,
            sourceRecordCount,
            sourceFactory,
            options,
            meanValues,
            normalizationStats,
            streamingPass,
            cancellationToken))
        {
            if (streamEvent.Type == VisualizationStreamEventTypes.Point)
            {
                renderedPointCount++;
            }

            yield return streamEvent;
        }

        var metadata = new VisualizationMetadataDto(
            sourceRecordCount,
            renderedPointCount,
            Math.Max(1, options.BinSize),
            DateTimeOffset.UtcNow);

        yield return new VisualizationStreamEventDto(
            VisualizationStreamEventTypes.Completed,
            jobId,
            VisualizationJobStatuses.Completed,
            VisualizationJobStages.Completed,
            100,
            sourceRecordCount,
            sourceRecordCount,
            null,
            metadata,
                null);
    }

    private static async IAsyncEnumerable<MeanPassUpdate> RunMeanPassAsync(
        string jobId,
        int sourceRecordCount,
        Func<CancellationToken, IAsyncEnumerable<DatasetRecord>> sourceFactory,
        PreprocessingOptionsDto options,
        ProgressPass pass,
        [EnumeratorCancellation] CancellationToken cancellationToken)
    {
        yield return MeanPassUpdate.FromEvent(pass.Start(jobId, sourceRecordCount));

        var scannedRecords = 0;
        var stats = new Dictionary<string, NumericAccumulator>(StringComparer.OrdinalIgnoreCase);

        await foreach (var record in sourceFactory(cancellationToken).WithCancellation(cancellationToken))
        {
            scannedRecords++;

            if (MatchesAllFilters(record, options.Filters))
            {
                foreach (var value in record.Values)
                {
                    if (!DatasetValue.TryGetNumber(value.Value, out var number))
                    {
                        continue;
                    }

                    if (!stats.TryGetValue(value.Key, out var accumulator))
                    {
                        accumulator = new NumericAccumulator();
                        stats[value.Key] = accumulator;
                    }

                    accumulator.Add(number);
                }
            }

            var progress = pass.TryProgress(jobId, scannedRecords, sourceRecordCount);
            if (progress is not null)
            {
                yield return MeanPassUpdate.FromEvent(progress);
            }
        }

        var completedProgress = pass.Complete(jobId, scannedRecords, sourceRecordCount);
        if (completedProgress is not null)
        {
            yield return MeanPassUpdate.FromEvent(completedProgress);
        }

        yield return MeanPassUpdate.FromResult(stats
            .Where(stat => stat.Value.Count > 0)
            .ToDictionary(stat => stat.Key, stat => stat.Value.Mean, StringComparer.OrdinalIgnoreCase));
    }

    private static async IAsyncEnumerable<NormalizationPassUpdate> RunNormalizationPassAsync(
        string jobId,
        int sourceRecordCount,
        Func<CancellationToken, IAsyncEnumerable<DatasetRecord>> sourceFactory,
        PreprocessingOptionsDto options,
        IReadOnlyDictionary<string, double> meanValues,
        ProgressPass pass,
        [EnumeratorCancellation] CancellationToken cancellationToken)
    {
        yield return NormalizationPassUpdate.FromEvent(pass.Start(jobId, sourceRecordCount));

        var scannedRecords = 0;
        var accumulator = new NumericAccumulatorSet();
        var interpolationState = new Dictionary<string, object?>(StringComparer.OrdinalIgnoreCase);

        await foreach (var sourceRecord in sourceFactory(cancellationToken).WithCancellation(cancellationToken))
        {
            scannedRecords++;

            if (MatchesAllFilters(sourceRecord, options.Filters) &&
                TryApplyNullHandling(sourceRecord, options, meanValues, interpolationState, out var record))
            {
                foreach (var yAxisColumn in GetYAxisColumns(options))
                {
                    if (DatasetValue.TryGetNumber(record.Values.GetValueOrDefault(yAxisColumn), out var number))
                    {
                        accumulator.GetOrAdd(yAxisColumn).Add(number);
                    }
                }
            }

            var progress = pass.TryProgress(jobId, scannedRecords, sourceRecordCount);
            if (progress is not null)
            {
                yield return NormalizationPassUpdate.FromEvent(progress);
            }
        }

        var completedProgress = pass.Complete(jobId, scannedRecords, sourceRecordCount);
        if (completedProgress is not null)
        {
            yield return NormalizationPassUpdate.FromEvent(completedProgress);
        }

        yield return NormalizationPassUpdate.FromResult(accumulator
            .Where(item => item.Value.Count > 0)
            .ToDictionary(
                item => item.Key,
                item => new NormalizationStats(item.Value.Min, item.Value.Max, item.Value.Mean, item.Value.StandardDeviation),
                StringComparer.OrdinalIgnoreCase));
    }

    private static async IAsyncEnumerable<VisualizationStreamEventDto> RunStreamingPassAsync(
        string jobId,
        int sourceRecordCount,
        Func<CancellationToken, IAsyncEnumerable<DatasetRecord>> sourceFactory,
        PreprocessingOptionsDto options,
        IReadOnlyDictionary<string, double> meanValues,
        IReadOnlyDictionary<string, NormalizationStats> normalizationStats,
        ProgressPass pass,
        [EnumeratorCancellation] CancellationToken cancellationToken)
    {
        yield return pass.Start(jobId, sourceRecordCount);

        var scannedRecords = 0;
        var emitOverviewFirst = string.Equals(
            options.StreamingStrategy,
            StreamingStrategies.OverviewFirst,
            StringComparison.OrdinalIgnoreCase);
        List<VisualizationPointDto>? bufferedPoints = emitOverviewFirst ? [] : null;
        HashSet<string>? emittedOverviewPointKeys = emitOverviewFirst ? new HashSet<string>(StringComparer.Ordinal) : null;
        var aggregator = new BinnedPointAggregator(options);
        var interpolationState = new Dictionary<string, object?>(StringComparer.OrdinalIgnoreCase);

        await foreach (var sourceRecord in sourceFactory(cancellationToken).WithCancellation(cancellationToken))
        {
            scannedRecords++;
            VisualizationPointDto? point = null;

            if (MatchesAllFilters(sourceRecord, options.Filters) &&
                TryApplyNullHandling(sourceRecord, options, meanValues, interpolationState, out var nullHandledRecord))
            {
                var record = ApplyNormalization(nullHandledRecord, options, normalizationStats);
                var xAxisValue = nullHandledRecord.Values.GetValueOrDefault(options.XAxisColumn);
                point = aggregator.Add(record, xAxisValue);
            }

            var progressPercent = pass.EstimatePercent(scannedRecords, sourceRecordCount);
            var progress = pass.TryProgress(jobId, scannedRecords, sourceRecordCount);
            if (progress is not null)
            {
                yield return progress;
            }

            if (point is not null)
            {
                if (emitOverviewFirst)
                {
                    bufferedPoints!.Add(point);

                    if (progress is not null || bufferedPoints.Count <= 2)
                    {
                        foreach (var overviewPoint in TakeNewOverviewPoints(bufferedPoints, emittedOverviewPointKeys!))
                        {
                            yield return Point(jobId, progressPercent, scannedRecords, sourceRecordCount, overviewPoint);
                        }
                    }
                }
                else
                {
                    yield return Point(jobId, progressPercent, scannedRecords, sourceRecordCount, point);
                }
            }
        }

        var finalPoint = aggregator.Flush();
        if (finalPoint is not null)
        {
            var progressPercent = pass.EstimatePercent(scannedRecords, sourceRecordCount);
            var progress = pass.TryProgress(jobId, scannedRecords, sourceRecordCount);
            if (progress is not null)
            {
                yield return progress;
            }

            if (emitOverviewFirst)
            {
                bufferedPoints!.Add(finalPoint);

                foreach (var overviewPoint in TakeNewOverviewPoints(bufferedPoints, emittedOverviewPointKeys!))
                {
                    yield return Point(jobId, progressPercent, scannedRecords, sourceRecordCount, overviewPoint);
                }
            }
            else
            {
                yield return Point(jobId, progressPercent, scannedRecords, sourceRecordCount, finalPoint);
            }
        }

        if (emitOverviewFirst)
        {
            foreach (var point in TakeNewOverviewPoints(bufferedPoints!, emittedOverviewPointKeys!))
            {
                cancellationToken.ThrowIfCancellationRequested();
                yield return Point(jobId, pass.EndPercent, scannedRecords, sourceRecordCount, point);
            }
        }

        var completedProgress = pass.Complete(jobId, scannedRecords, sourceRecordCount);
        if (completedProgress is not null)
        {
            yield return completedProgress;
        }
    }

    private static IEnumerable<VisualizationPointDto> TakeNewOverviewPoints(
        IReadOnlyList<VisualizationPointDto> points,
        HashSet<string> emittedPointKeys)
    {
        foreach (var point in OrderOverviewFirst(points))
        {
            if (emittedPointKeys.Add(GetPointKey(point)))
            {
                yield return point;
            }
        }
    }

    private static string GetPointKey(VisualizationPointDto point)
    {
        var seriesValues = string.Join(
            "|",
            point.SeriesValues
                .OrderBy(series => series.Key, StringComparer.Ordinal)
                .Select(series => $"{series.Key}:{series.Value}"));

        return $"{point.X}\u001f{point.Y}\u001f{seriesValues}";
    }

    private static IEnumerable<VisualizationPointDto> OrderOverviewFirst(IReadOnlyList<VisualizationPointDto> points)
    {
        if (points.Count <= 2)
        {
            return points;
        }

        return EnumerateOverviewFirstIndexes(points.Count).Select(index => points[index]);
    }

    private static IEnumerable<int> EnumerateOverviewFirstIndexes(int pointCount)
    {
        var emitted = new bool[pointCount];
        var segments = new Queue<(int Start, int End)>();

        yield return 0;
        emitted[0] = true;

        yield return pointCount - 1;
        emitted[pointCount - 1] = true;

        segments.Enqueue((0, pointCount - 1));
        while (segments.Count > 0)
        {
            var (start, end) = segments.Dequeue();
            if (end - start <= 1)
            {
                continue;
            }

            var middle = start + ((end - start) / 2);
            if (!emitted[middle])
            {
                emitted[middle] = true;
                yield return middle;
            }

            segments.Enqueue((start, middle));
            segments.Enqueue((middle, end));
        }
    }

    private static bool TryApplyNullHandling(
        DatasetRecord record,
        PreprocessingOptionsDto options,
        IReadOnlyDictionary<string, double> meanValues,
        Dictionary<string, object?> interpolationState,
        out DatasetRecord result)
    {
        if (options.NullHandlingMode == NullHandlingMode.Interpolate)
        {
            var values = new Dictionary<string, object?>(record.Values, StringComparer.OrdinalIgnoreCase);

            foreach (var value in values.Where(value => value.Value is not null).ToArray())
            {
                interpolationState[value.Key] = value.Value;
            }

            foreach (var value in interpolationState)
            {
                if (!values.TryGetValue(value.Key, out var currentValue) || currentValue is null)
                {
                    values[value.Key] = value.Value;
                }
            }

            result = new DatasetRecord(record.DatasetId, values);
            return true;
        }

        if (options.NullHandlingMode == NullHandlingMode.Drop && record.Values.Values.Any(value => value is null))
        {
            result = record;
            return false;
        }

        if (options.NullHandlingMode != NullHandlingMode.FillWithMean)
        {
            result = record;
            return true;
        }

        var filledValues = new Dictionary<string, object?>(record.Values, StringComparer.OrdinalIgnoreCase);
        foreach (var mean in meanValues)
        {
            if (!filledValues.TryGetValue(mean.Key, out var currentValue) || currentValue is null)
            {
                filledValues[mean.Key] = mean.Value;
            }
        }

        result = new DatasetRecord(record.DatasetId, filledValues);
        return true;
    }

    private static DatasetRecord ApplyNormalization(
        DatasetRecord record,
        PreprocessingOptionsDto options,
        IReadOnlyDictionary<string, NormalizationStats> stats)
    {
        if (options.NormalizationMode == NormalizationMode.None || stats.Count == 0)
        {
            return record;
        }

        var values = new Dictionary<string, object?>(record.Values, StringComparer.OrdinalIgnoreCase);
        foreach (var yAxisColumn in GetYAxisColumns(options))
        {
            if (!stats.TryGetValue(yAxisColumn, out var columnStats) ||
                !DatasetValue.TryGetNumber(values.GetValueOrDefault(yAxisColumn), out var number))
            {
                continue;
            }

            values[yAxisColumn] = options.NormalizationMode switch
            {
                NormalizationMode.MinMax => columnStats.Max.Equals(columnStats.Min) ? 0 : (number - columnStats.Min) / (columnStats.Max - columnStats.Min),
                NormalizationMode.ZScore => columnStats.StandardDeviation.Equals(0) ? 0 : (number - columnStats.Mean) / columnStats.StandardDeviation,
                _ => number
            };
        }

        return new DatasetRecord(record.DatasetId, values);
    }

    private static IReadOnlyCollection<string> GetYAxisColumns(PreprocessingOptionsDto options)
    {
        var configuredColumns = options.YAxisColumns
            .Where(column => !string.IsNullOrWhiteSpace(column))
            .Select(column => column.Trim())
            .Distinct(StringComparer.OrdinalIgnoreCase)
            .ToArray();

        return configuredColumns.Length == 0 ? [options.YAxisColumn] : configuredColumns;
    }

    private static string GetSeriesName(string yAxisColumn, object? categoryValue)
    {
        return categoryValue is null
            ? yAxisColumn
            : $"{categoryValue} · {yAxisColumn}";
    }

    private static double? AggregateValues(IReadOnlyCollection<double> values, AggregationMethod method)
    {
        if (method == AggregationMethod.Count)
        {
            return values.Count;
        }

        if (values.Count == 0)
        {
            return null;
        }

        return method switch
        {
            AggregationMethod.Sum => values.Sum(),
            AggregationMethod.Min => values.Min(),
            AggregationMethod.Max => values.Max(),
            AggregationMethod.Median => CalculateMedian(values),
            _ => values.Average()
        };
    }

    private static double CalculateMedian(IReadOnlyCollection<double> values)
    {
        var sorted = values.OrderBy(value => value).ToArray();
        var middle = sorted.Length / 2;

        // Median: odd count returns the middle value; even count averages the two central values.
        return sorted.Length % 2 == 1
            ? sorted[middle]
            : (sorted[middle - 1] + sorted[middle]) / 2;
    }

    private static bool MatchesAllFilters(DatasetRecord record, IReadOnlyCollection<FilterRuleDto> filters)
    {
        return filters.Count == 0 || filters.All(filter => Matches(record, filter));
    }

    private static VisualizationPointDto CreatePoint(
        object? xAxisValue,
        IReadOnlyDictionary<string, double?> seriesValues)
    {
        var firstValue = seriesValues.Count == 0 ? null : seriesValues.First().Value;
        return new VisualizationPointDto(
            xAxisValue?.ToString() ?? string.Empty,
            firstValue)
        {
            SeriesValues = seriesValues
        };
    }

    private static bool Matches(DatasetRecord record, FilterRuleDto filter)
    {
        if (!record.Values.TryGetValue(filter.Column, out var currentValue))
        {
            return false;
        }

        var currentText = currentValue?.ToString() ?? string.Empty;
        var expected = filter.Value ?? string.Empty;
        var operation = filter.Operator.Trim().ToLowerInvariant();

        if (DatasetValue.TryGetNumber(currentValue, out var currentNumber) &&
            DatasetValue.TryGetNumber(expected, out var expectedNumber))
        {
            return operation switch
            {
                "eq" or "=" or "==" => currentNumber.Equals(expectedNumber),
                "ne" or "!=" => !currentNumber.Equals(expectedNumber),
                "gt" or ">" => currentNumber > expectedNumber,
                "gte" or ">=" => currentNumber >= expectedNumber,
                "lt" or "<" => currentNumber < expectedNumber,
                "lte" or "<=" => currentNumber <= expectedNumber,
                _ => true
            };
        }

        return operation switch
        {
            "eq" or "=" or "==" => string.Equals(currentText, expected, StringComparison.OrdinalIgnoreCase),
            "ne" or "!=" => !string.Equals(currentText, expected, StringComparison.OrdinalIgnoreCase),
            "contains" => currentText.Contains(expected, StringComparison.OrdinalIgnoreCase),
            _ => true
        };
    }

    private static VisualizationStreamEventDto Progress(
        string jobId,
        string stage,
        int progressPercent,
        int processedRecords,
        int totalRecords)
    {
        return new VisualizationStreamEventDto(
            VisualizationStreamEventTypes.Progress,
            jobId,
            VisualizationJobStatuses.Running,
            stage,
            progressPercent,
            processedRecords,
            totalRecords,
            null,
            null,
            null);
    }

    private static VisualizationStreamEventDto Point(
        string jobId,
        int progressPercent,
        int processedRecords,
        int totalRecords,
        VisualizationPointDto point)
    {
        return new VisualizationStreamEventDto(
            VisualizationStreamEventTypes.Point,
            jobId,
            VisualizationJobStatuses.Running,
            VisualizationJobStages.StreamingPoints,
            progressPercent,
            processedRecords,
            totalRecords,
            point,
            null,
            null);
    }

    private sealed class ProgressPlan
    {
        private const int StartPercent = 1;
        private const int EndPercent = 99;
        private int currentPassIndex;

        private ProgressPlan(int passCount)
        {
            PassCount = passCount;
        }

        public int PassCount { get; }

        public static ProgressPlan Create(PreprocessingOptionsDto options)
        {
            var passCount = 1;
            if (options.NullHandlingMode == NullHandlingMode.FillWithMean)
            {
                passCount++;
            }

            if (options.NormalizationMode != NormalizationMode.None)
            {
                passCount++;
            }

            return new ProgressPlan(passCount);
        }

        public ProgressPass NextPass(string stage)
        {
            var passStart = StartPercent + ((EndPercent - StartPercent) * currentPassIndex / PassCount);
            currentPassIndex++;
            var passEnd = StartPercent + ((EndPercent - StartPercent) * currentPassIndex / PassCount);
            return new ProgressPass(stage, passStart, passEnd);
        }
    }

    private sealed class ProgressPass
    {
        private int lastReportedPercent;

        public ProgressPass(string stage, int startPercent, int endPercent)
        {
            Stage = stage;
            StartPercent = startPercent;
            EndPercent = endPercent;
            lastReportedPercent = startPercent - 1;
        }

        public string Stage { get; }

        public int StartPercent { get; }

        public int EndPercent { get; }

        public VisualizationStreamEventDto Start(string jobId, int totalRecords)
        {
            lastReportedPercent = StartPercent;
            return Progress(jobId, Stage, StartPercent, 0, totalRecords);
        }

        public int EstimatePercent(int processedRecords, int totalRecords)
        {
            if (totalRecords <= 0)
            {
                return EndPercent;
            }

            var ratio = Math.Clamp((double)processedRecords / totalRecords, 0, 1);
            var percent = StartPercent + (int)Math.Round((EndPercent - StartPercent) * ratio, MidpointRounding.AwayFromZero);
            return Math.Clamp(percent, StartPercent, EndPercent);
        }

        public VisualizationStreamEventDto? TryProgress(
            string jobId,
            int processedRecords,
            int totalRecords)
        {
            var percent = EstimatePercent(processedRecords, totalRecords);
            if (percent <= lastReportedPercent)
            {
                return null;
            }

            lastReportedPercent = percent;
            return Progress(jobId, Stage, percent, processedRecords, totalRecords);
        }

        public VisualizationStreamEventDto? Complete(
            string jobId,
            int processedRecords,
            int totalRecords)
        {
            if (EndPercent <= lastReportedPercent)
            {
                return null;
            }

            lastReportedPercent = EndPercent;
            return Progress(jobId, Stage, EndPercent, processedRecords, totalRecords);
        }

    }

    private sealed class BinnedPointAggregator
    {
        private readonly PreprocessingOptionsDto options;
        private readonly int binSize;
        private readonly IReadOnlyCollection<string> yAxisColumns;
        private int currentBinIndex;
        private int currentBinCount;
        private object? firstXAxisValue;
        private Dictionary<string, List<double>> seriesValues = new(StringComparer.OrdinalIgnoreCase);

        public BinnedPointAggregator(PreprocessingOptionsDto options)
        {
            this.options = options;
            binSize = Math.Max(1, options.BinSize);
            yAxisColumns = GetYAxisColumns(options);
        }

        public VisualizationPointDto? Add(DatasetRecord record, object? xAxisValue)
        {
            if (currentBinCount == 0)
            {
                firstXAxisValue = xAxisValue ?? $"Bin {currentBinIndex + 1}";
            }

            var categoryValue = string.IsNullOrWhiteSpace(options.CategoryColumn)
                ? null
                : record.Values.GetValueOrDefault(options.CategoryColumn);

            foreach (var yAxisColumn in yAxisColumns)
            {
                if (!DatasetValue.TryGetNumber(record.Values.GetValueOrDefault(yAxisColumn), out var number))
                {
                    continue;
                }

                var seriesName = GetSeriesName(yAxisColumn, categoryValue);
                if (!seriesValues.TryGetValue(seriesName, out var values))
                {
                    values = [];
                    seriesValues[seriesName] = values;
                }

                values.Add(number);
            }

            currentBinCount++;
            if (currentBinCount != binSize)
            {
                return null;
            }

            return FlushCompletedBin();
        }

        public VisualizationPointDto? Flush()
        {
            return currentBinCount == 0
                ? null
                : FlushCompletedBin();
        }

        private VisualizationPointDto FlushCompletedBin()
        {
            var aggregatedValues = seriesValues.ToDictionary(
                series => series.Key,
                series => AggregateValues(series.Value, options.AggregationMethod),
                StringComparer.OrdinalIgnoreCase);
            var point = CreatePoint(firstXAxisValue ?? $"Bin {currentBinIndex + 1}", aggregatedValues);

            currentBinIndex++;
            currentBinCount = 0;
            firstXAxisValue = null;
            seriesValues = new Dictionary<string, List<double>>(StringComparer.OrdinalIgnoreCase);

            return point;
        }
    }

    private sealed record MeanPassUpdate(
        VisualizationStreamEventDto? Event,
        Dictionary<string, double>? MeanValues)
    {
        public static MeanPassUpdate FromEvent(VisualizationStreamEventDto streamEvent)
        {
            return new MeanPassUpdate(streamEvent, null);
        }

        public static MeanPassUpdate FromResult(Dictionary<string, double> meanValues)
        {
            return new MeanPassUpdate(null, meanValues);
        }
    }

    private sealed record NormalizationPassUpdate(
        VisualizationStreamEventDto? Event,
        IReadOnlyDictionary<string, NormalizationStats>? Stats,
        bool IsResult)
    {
        public static NormalizationPassUpdate FromEvent(VisualizationStreamEventDto streamEvent)
        {
            return new NormalizationPassUpdate(streamEvent, null, false);
        }

        public static NormalizationPassUpdate FromResult(IReadOnlyDictionary<string, NormalizationStats> stats)
        {
            return new NormalizationPassUpdate(null, stats, true);
        }
    }

    private sealed class NumericAccumulatorSet : Dictionary<string, NumericAccumulator>
    {
        public NumericAccumulatorSet()
            : base(StringComparer.OrdinalIgnoreCase)
        {
        }

        public NumericAccumulator GetOrAdd(string key)
        {
            if (TryGetValue(key, out var accumulator))
            {
                return accumulator;
            }

            accumulator = new NumericAccumulator();
            this[key] = accumulator;
            return accumulator;
        }
    }

    private sealed class NumericAccumulator
    {
        private double sumOfSquares;

        public int Count { get; private set; }

        public double Sum { get; private set; }

        public double Min { get; private set; } = double.PositiveInfinity;

        public double Max { get; private set; } = double.NegativeInfinity;

        public double Mean => Count == 0 ? 0 : Sum / Count;

        public double StandardDeviation
        {
            get
            {
                if (Count == 0)
                {
                    return 0;
                }

                var mean = Mean;
                var variance = (sumOfSquares / Count) - (mean * mean);
                return Math.Sqrt(Math.Max(0, variance));
            }
        }

        public void Add(double value)
        {
            Count++;
            Sum += value;
            sumOfSquares += value * value;
            Min = Math.Min(Min, value);
            Max = Math.Max(Max, value);
        }
    }

    private sealed record NormalizationStats(
        double Min,
        double Max,
        double Mean,
        double StandardDeviation);
}
```

## А.7 Backend/BDFleVi/BDFleVi/Infrastructure/Persistence/MongoDatasetRepository.cs

MongoDB repository для dataset metadata і parsed records; відповідає за збереження, вибірку, ownership checks і видалення dataset.

```csharp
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
```

## А.8 Backend/BDFleVi/BDFleVi/Infrastructure/Persistence/MongoVisualizationJobRepository.cs

MongoDB repository для visualization jobs та persisted stream events; підтримує append/replay events, cancel і cleanup terminal jobs.

```csharp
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

    public async Task<int> CountActiveByOwnerAsync(string ownerId, CancellationToken cancellationToken)
    {
        var activeStatuses = new[]
        {
            VisualizationJobStatuses.Queued,
            VisualizationJobStatuses.Running
        };
        var filter = Builders<VisualizationJobDocument>.Filter.Eq(job => job.OwnerId, ownerId) &
            Builders<VisualizationJobDocument>.Filter.In(job => job.Status, activeStatuses);
        var count = await jobsCollection.CountDocumentsAsync(filter, cancellationToken: cancellationToken);

        return count > int.MaxValue ? int.MaxValue : (int)count;
    }

    public async Task<long> GetLastSequenceAsync(string jobId, CancellationToken cancellationToken)
    {
        var document = await eventsCollection
            .Find(streamEvent => streamEvent.JobId == jobId)
            .SortByDescending(streamEvent => streamEvent.Sequence)
            .FirstOrDefaultAsync(cancellationToken);

        return document?.Sequence ?? 0;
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

        if (streamEvent.Type is
            VisualizationStreamEventTypes.Completed or
            VisualizationStreamEventTypes.Error or
            VisualizationStreamEventTypes.Canceled)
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

    public async Task<long> DeleteTerminalJobsOlderThanAsync(
        DateTimeOffset cutoff,
        int maxJobs,
        CancellationToken cancellationToken)
    {
        var terminalStatuses = new[]
        {
            VisualizationJobStatuses.Completed,
            VisualizationJobStatuses.Failed,
            VisualizationJobStatuses.Canceled
        };
        var filter = Builders<VisualizationJobDocument>.Filter.In(job => job.Status, terminalStatuses) &
            Builders<VisualizationJobDocument>.Filter.Lt(job => job.CompletedAt, cutoff);
        var expiredJobIds = await jobsCollection
            .Find(filter)
            .SortBy(job => job.CompletedAt)
            .Limit(Math.Max(1, maxJobs))
            .Project(job => job.Id)
            .ToListAsync(cancellationToken);

        if (expiredJobIds.Count == 0)
        {
            return 0;
        }

        var deletedJobs = await jobsCollection.DeleteManyAsync(
            job => expiredJobIds.Contains(job.Id),
            cancellationToken);
        await eventsCollection.DeleteManyAsync(
            streamEvent => expiredJobIds.Contains(streamEvent.JobId),
            cancellationToken);

        return deletedJobs.DeletedCount;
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
```

## А.9 Backend/BDFleVi/BDFleVi/Infrastructure/Persistence/MongoDbInitializer.cs

Ініціалізація MongoDB collections та indexes, необхідних для users, datasets, records, visualization jobs і stream events.

```csharp
using MongoDB.Bson;
using MongoDB.Driver;

namespace BDFleVi.Infrastructure.Persistence;

public sealed class MongoDbInitializer : IMongoDbInitializer
{
    private readonly IMongoDatabase database;

    public MongoDbInitializer(IMongoDatabase database)
    {
        this.database = database;
    }

    public async Task InitializeAsync(CancellationToken cancellationToken)
    {
        await CreateMetadataIndexesAsync(cancellationToken);
        await CreateRecordIndexesAsync(cancellationToken);
        await CreateUserIndexesAsync(cancellationToken);
        await CreateVisualizationJobIndexesAsync(cancellationToken);
        await CreateVisualizationJobEventIndexesAsync(cancellationToken);
    }

    public static IReadOnlyCollection<CreateIndexModel<BsonDocument>> BuildMetadataIndexes()
    {
        return
        [
            new CreateIndexModel<BsonDocument>(
                Builders<BsonDocument>.IndexKeys
                    .Ascending("OwnerId")
                    .Descending("CreatedAt"),
                new CreateIndexOptions { Name = "ix_dataset_metadata_owner_created" })
        ];
    }

    public static IReadOnlyCollection<CreateIndexModel<BsonDocument>> BuildRecordIndexes()
    {
        return
        [
            new CreateIndexModel<BsonDocument>(
                Builders<BsonDocument>.IndexKeys.Ascending("DatasetId"),
                new CreateIndexOptions { Name = "ix_dataset_records_dataset_id" })
        ];
    }

    public static IReadOnlyCollection<CreateIndexModel<BsonDocument>> BuildUserIndexes()
    {
        return
        [
            new CreateIndexModel<BsonDocument>(
                Builders<BsonDocument>.IndexKeys.Ascending("NormalizedEmail"),
                new CreateIndexOptions { Unique = true, Name = "ux_users_normalized_email" })
        ];
    }

    public static IReadOnlyCollection<CreateIndexModel<BsonDocument>> BuildVisualizationJobIndexes()
    {
        return
        [
            new CreateIndexModel<BsonDocument>(
                Builders<BsonDocument>.IndexKeys
                    .Ascending("OwnerId")
                    .Descending("CreatedAt"),
                new CreateIndexOptions { Name = "ix_visualization_jobs_owner_created" }),
            new CreateIndexModel<BsonDocument>(
                Builders<BsonDocument>.IndexKeys
                    .Ascending("OwnerId")
                    .Ascending("Status"),
                new CreateIndexOptions { Name = "ix_visualization_jobs_owner_status" }),
            new CreateIndexModel<BsonDocument>(
                Builders<BsonDocument>.IndexKeys
                    .Ascending("Status")
                    .Ascending("CompletedAt"),
                new CreateIndexOptions { Name = "ix_visualization_jobs_status_completed" }),
            new CreateIndexModel<BsonDocument>(
                Builders<BsonDocument>.IndexKeys.Ascending("DatasetId"),
                new CreateIndexOptions { Name = "ix_visualization_jobs_dataset" })
        ];
    }

    public static IReadOnlyCollection<CreateIndexModel<BsonDocument>> BuildVisualizationJobEventIndexes()
    {
        return
        [
            new CreateIndexModel<BsonDocument>(
                Builders<BsonDocument>.IndexKeys
                    .Ascending("JobId")
                    .Ascending("Sequence"),
                new CreateIndexOptions { Unique = true, Name = "ux_visualization_job_events_job_sequence" })
        ];
    }

    private async Task CreateMetadataIndexesAsync(CancellationToken cancellationToken)
    {
        var collection = database.GetCollection<BsonDocument>(MongoDatasetRepository.MetadataCollectionName);
        await DropLegacyIdIndexAsync(collection, cancellationToken);
        await collection.Indexes.CreateManyAsync(BuildMetadataIndexes(), cancellationToken);
    }

    private async Task CreateRecordIndexesAsync(CancellationToken cancellationToken)
    {
        var collection = database.GetCollection<BsonDocument>(MongoDatasetRepository.RecordsCollectionName);
        await collection.Indexes.CreateManyAsync(BuildRecordIndexes(), cancellationToken);
    }

    private async Task CreateUserIndexesAsync(CancellationToken cancellationToken)
    {
        var collection = database.GetCollection<BsonDocument>(MongoUserRepository.UsersCollectionName);
        await collection.Indexes.CreateManyAsync(BuildUserIndexes(), cancellationToken);
    }

    private async Task CreateVisualizationJobIndexesAsync(CancellationToken cancellationToken)
    {
        var collection = database.GetCollection<BsonDocument>(MongoVisualizationJobRepository.JobsCollectionName);
        await collection.Indexes.CreateManyAsync(BuildVisualizationJobIndexes(), cancellationToken);
    }

    private async Task CreateVisualizationJobEventIndexesAsync(CancellationToken cancellationToken)
    {
        var collection = database.GetCollection<BsonDocument>(MongoVisualizationJobRepository.EventsCollectionName);
        await collection.Indexes.CreateManyAsync(BuildVisualizationJobEventIndexes(), cancellationToken);
    }

    private static async Task DropLegacyIdIndexAsync(
        IMongoCollection<BsonDocument> collection,
        CancellationToken cancellationToken)
    {
        try
        {
            await collection.Indexes.DropOneAsync("ux_dataset_metadata_id", cancellationToken);
        }
        catch (MongoCommandException exception) when (exception.Code == 27 || exception.CodeName == "IndexNotFound")
        {
            // The bad index existed only in early MVP builds. Fresh databases will not have it.
        }
    }
}
```

## А.10 Backend/BDFleVi/BDFleVi/Controllers/VisualizationsController.cs

API controller для створення visualization jobs, читання NDJSON stream, отримання snapshot і cancel operation.

```csharp
using System.Security.Claims;
using System.Text.Json;
using System.Text.Json.Serialization;
using BDFleVi.Application.Abstractions.Services;
using BDFleVi.Application.Contracts.Visualization;
using BDFleVi.Application.Errors;
using BDFleVi.Application.Security;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.RateLimiting;

namespace BDFleVi.Controllers;

[ApiController]
[Authorize]
[Route(ApiRoutes.V1 + "/visualizations")]
public sealed class VisualizationsController : ControllerBase
{
    private static readonly TimeSpan StreamFlushInterval = TimeSpan.FromSeconds(1);
    private static readonly JsonSerializerOptions StreamJsonOptions = new(JsonSerializerDefaults.Web)
    {
        Converters = { new JsonStringEnumConverter() }
    };

    private readonly IVisualizationJobService visualizationJobService;
    private readonly ILogger<VisualizationsController> logger;

    public VisualizationsController(
        IVisualizationJobService visualizationJobService,
        ILogger<VisualizationsController> logger)
    {
        this.visualizationJobService = visualizationJobService;
        this.logger = logger;
    }

    [HttpPost]
    [EnableRateLimiting(RateLimitPolicyNames.VisualizationJobs)]
    public async Task<ActionResult<VisualizationJobCreatedDto>> Create(
        [FromBody] CreateVisualizationJobRequest? request,
        CancellationToken cancellationToken)
    {
        if (request is null)
        {
            throw ApiException.Validation("Visualization job request body is required.");
        }

        var result = await visualizationJobService.CreateAsync(GetOwnerId(), request, cancellationToken);
        return Accepted(result.StreamUrl, result);
    }

    [HttpGet("{jobId}")]
    public async Task<ActionResult<VisualizationJobSnapshot>> Get(
        string jobId,
        CancellationToken cancellationToken)
    {
        var result = await visualizationJobService.GetAsync(jobId, GetOwnerId(), cancellationToken);
        return Ok(result);
    }

    [HttpPost("{jobId}/cancel")]
    public async Task<ActionResult<VisualizationJobSnapshot>> Cancel(
        string jobId,
        CancellationToken cancellationToken)
    {
        var result = await visualizationJobService.CancelAsync(jobId, GetOwnerId(), cancellationToken);
        return Ok(result);
    }

    [HttpGet("{jobId}/stream")]
    public async Task Stream(string jobId, CancellationToken cancellationToken)
    {
        Response.ContentType = "application/x-ndjson";
        Response.Headers.CacheControl = "no-cache";
        Response.Headers.XContentTypeOptions = "nosniff";

        try
        {
            var lastFlushAt = DateTimeOffset.UtcNow - StreamFlushInterval;
            var pendingEventCount = 0;
            var pendingPointCount = 0;

            await foreach (var streamEvent in visualizationJobService.StreamAsync(jobId, GetOwnerId(), cancellationToken))
            {
                await JsonSerializer.SerializeAsync(Response.Body, streamEvent, StreamJsonOptions, cancellationToken);
                await Response.WriteAsync("\n", cancellationToken);

                pendingEventCount++;
                if (streamEvent.Point is not null)
                {
                    pendingPointCount++;
                }

                var shouldFlush = IsTerminalStreamEvent(streamEvent) ||
                    DateTimeOffset.UtcNow - lastFlushAt >= StreamFlushInterval;
                if (!shouldFlush)
                {
                    continue;
                }

                await Response.Body.FlushAsync(cancellationToken);
                lastFlushAt = DateTimeOffset.UtcNow;

                logger.LogInformation(
                    "Visualization stream flushed: jobId={JobId}, events={EventCount}, points={PointCount}, lastType={EventType}, status={Status}, stage={Stage}, progress={ProgressPercent}%, records={ProcessedRecords}/{TotalRecords}",
                    streamEvent.JobId,
                    pendingEventCount,
                    pendingPointCount,
                    streamEvent.Type,
                    streamEvent.Status,
                    streamEvent.Stage,
                    streamEvent.ProgressPercent,
                    streamEvent.ProcessedRecords,
                    streamEvent.TotalRecords);

                pendingEventCount = 0;
                pendingPointCount = 0;
            }
        }
        catch (OperationCanceledException) when (cancellationToken.IsCancellationRequested)
        {
            // Client disconnected or canceled the stream. The job state is handled separately by the job service.
        }
    }

    private static bool IsTerminalStreamEvent(VisualizationStreamEventDto streamEvent)
    {
        return string.Equals(streamEvent.Type, VisualizationStreamEventTypes.Completed, StringComparison.OrdinalIgnoreCase) ||
            string.Equals(streamEvent.Type, VisualizationStreamEventTypes.Error, StringComparison.OrdinalIgnoreCase) ||
            string.Equals(streamEvent.Type, VisualizationStreamEventTypes.Canceled, StringComparison.OrdinalIgnoreCase);
    }

    private string GetOwnerId()
    {
        var userId = User.FindFirstValue(ClaimTypes.NameIdentifier);
        if (string.IsNullOrWhiteSpace(userId))
        {
            throw ApiException.Forbidden("Authenticated user id claim is missing.");
        }

        return userId;
    }
}
```

