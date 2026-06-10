using System.Net;
using System.Net.Http.Headers;
using System.Net.Http.Json;
using System.Text;
using System.Text.Json;
using Microsoft.AspNetCore.Mvc.Testing;
using MongoDB.Bson;
using MongoDB.Driver;

namespace BDFleVi.Tests.Integration;

[Collection("API integration tests")]
public sealed class ApiIntegrationTests
{
    private static readonly JsonSerializerOptions JsonOptions = new(JsonSerializerDefaults.Web);
    private readonly IntegrationTestWebApplicationFactory factory;

    public ApiIntegrationTests(IntegrationTestWebApplicationFactory factory)
    {
        this.factory = factory;
    }

    [Fact]
    public async Task HealthEndpoint_ReturnsHealthy_WhenApiAndMongoAreAvailable()
    {
        using var client = CreateApiClient();

        var response = await client.GetAsync("/health");
        var payload = await response.Content.ReadFromJsonAsync<JsonElement>(JsonOptions);

        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        Assert.Equal("Healthy", payload.GetProperty("status").GetString());
        Assert.Equal("BDFleVi.Api", payload.GetProperty("service").GetString());
    }

    [Fact]
    public async Task AuthFlow_RegisterLoginRefresh_ReturnsUsableJwtTokens()
    {
        using var client = CreateApiClient();
        var email = UniqueEmail();

        var register = await RegisterAsync(client, email);
        Assert.False(string.IsNullOrWhiteSpace(register.AccessToken));
        Assert.Equal(email, register.User.GetProperty("email").GetString());

        var loginResponse = await client.PostAsJsonAsync("/api/v1/auth/login", new
        {
            email,
            password = "Password123!"
        });
        var login = await ReadJsonAsync<AuthResponsePayload>(loginResponse);

        Assert.Equal(HttpStatusCode.OK, loginResponse.StatusCode);
        Assert.False(string.IsNullOrWhiteSpace(login.AccessToken));

        client.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer", login.AccessToken);
        var refreshResponse = await client.PostAsync("/api/v1/auth/refresh", content: null);
        var refresh = await ReadJsonAsync<AuthResponsePayload>(refreshResponse);

        Assert.Equal(HttpStatusCode.OK, refreshResponse.StatusCode);
        Assert.False(string.IsNullOrWhiteSpace(refresh.AccessToken));
        Assert.Equal(email, refresh.User.GetProperty("email").GetString());
    }

    [Fact]
    public async Task DatasetFlow_UploadListAndDelete_PersistsRecordsInMongoAndScopesToUser()
    {
        using var client = CreateApiClient();
        var auth = await RegisterAsync(client, UniqueEmail());
        client.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer", auth.AccessToken);

        var upload = await UploadCsvAsync(client, "integration-sales.csv", """
            timestamp,revenue,cost,region
            2026-06-01,100,40,North
            2026-06-02,120,45,South
            2026-06-03,130,50,North
            """);

        Assert.Equal("integration-sales.csv", upload.FileName);
        Assert.Equal(3, upload.RecordCount);

        var database = factory.GetDatabase();
        var recordsFilter = Builders<BsonDocument>.Filter.Eq("DatasetId", upload.DatasetId);
        var recordsCount = await database
            .GetCollection<BsonDocument>("dataset_records")
            .CountDocumentsAsync(recordsFilter);
        Assert.Equal(3, recordsCount);

        var listResponse = await client.GetAsync("/api/v1/datasets");
        var datasets = await ReadJsonAsync<JsonElement[]>(listResponse);

        Assert.Single(datasets);
        Assert.Equal(upload.DatasetId, datasets[0].GetProperty("id").GetString());
        Assert.Equal(3, datasets[0].GetProperty("recordCount").GetInt32());

        var deleteResponse = await client.DeleteAsync($"/api/v1/datasets/{upload.DatasetId}");
        Assert.Equal(HttpStatusCode.NoContent, deleteResponse.StatusCode);

        var afterDeleteResponse = await client.GetAsync("/api/v1/datasets");
        var afterDelete = await ReadJsonAsync<JsonElement[]>(afterDeleteResponse);

        Assert.Empty(afterDelete);

        recordsCount = await database
            .GetCollection<BsonDocument>("dataset_records")
            .CountDocumentsAsync(recordsFilter);
        Assert.Equal(0, recordsCount);
    }

    [Fact]
    public async Task DatasetFlow_OtherUserCannotReadOrDeleteDataset()
    {
        using var ownerClient = CreateApiClient();
        var ownerAuth = await RegisterAsync(ownerClient, UniqueEmail());
        ownerClient.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer", ownerAuth.AccessToken);
        var upload = await UploadCsvAsync(ownerClient, "private.csv", """
            timestamp,value
            2026-06-01,10
            """);

        using var otherClient = CreateApiClient();
        var otherAuth = await RegisterAsync(otherClient, UniqueEmail());
        otherClient.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer", otherAuth.AccessToken);

        var readResponse = await otherClient.GetAsync($"/api/v1/datasets/{upload.DatasetId}");
        var deleteResponse = await otherClient.DeleteAsync($"/api/v1/datasets/{upload.DatasetId}");

        Assert.Equal(HttpStatusCode.Forbidden, readResponse.StatusCode);
        Assert.Equal(HttpStatusCode.Forbidden, deleteResponse.StatusCode);
    }

    [Fact]
    public async Task VisualizationFlow_CreateAndStreamJob_ReturnsNdjsonEventsFromRealDataset()
    {
        using var client = CreateApiClient();
        var auth = await RegisterAsync(client, UniqueEmail());
        client.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer", auth.AccessToken);
        var upload = await UploadCsvAsync(client, "visualization.csv", """
            timestamp,revenue,cost,region
            2026-06-01,100,40,North
            2026-06-02,120,45,South
            2026-06-03,140,55,North
            2026-06-04,160,60,South
            """);

        var createResponse = await client.PostAsJsonAsync("/api/v1/visualizations", new
        {
            datasetId = upload.DatasetId,
            options = new
            {
                nullHandlingMode = "Drop",
                normalizationMode = "None",
                aggregationMethod = "Average",
                binSize = 2,
                xAxisColumn = "timestamp",
                yAxisColumn = "revenue",
                yAxisColumns = new[] { "revenue", "cost" },
                categoryColumn = "region",
                chartType = "line",
                streamingStrategy = "OverviewFirst",
                filters = Array.Empty<object>()
            }
        });
        var created = await ReadJsonAsync<JsonElement>(createResponse);

        Assert.Equal(HttpStatusCode.Accepted, createResponse.StatusCode);
        var jobId = created.GetProperty("jobId").GetString();
        var streamUrl = created.GetProperty("streamUrl").GetString();
        Assert.False(string.IsNullOrWhiteSpace(jobId));
        Assert.False(string.IsNullOrWhiteSpace(streamUrl));

        using var streamResponse = await client.GetAsync(streamUrl);
        var ndjson = await streamResponse.Content.ReadAsStringAsync();
        var events = ndjson
            .Split('\n', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries)
            .Select(line => JsonSerializer.Deserialize<JsonElement>(line, JsonOptions))
            .ToArray();

        Assert.Equal(HttpStatusCode.OK, streamResponse.StatusCode);
        Assert.Contains(events, streamEvent => streamEvent.GetProperty("type").GetString() == "created");
        Assert.Contains(events, streamEvent => streamEvent.GetProperty("type").GetString() == "point");
        Assert.Contains(events, streamEvent => streamEvent.GetProperty("type").GetString() == "completed");

        var completed = events.Last(streamEvent => streamEvent.GetProperty("type").GetString() == "completed");
        Assert.Equal("Completed", completed.GetProperty("status").GetString());
        Assert.Equal(100, completed.GetProperty("progressPercent").GetInt32());

        var snapshotResponse = await client.GetAsync($"/api/v1/visualizations/{jobId}");
        var snapshot = await ReadJsonAsync<JsonElement>(snapshotResponse);

        Assert.Equal(HttpStatusCode.OK, snapshotResponse.StatusCode);
        Assert.Equal("Completed", snapshot.GetProperty("status").GetString());
    }

    private static async Task<AuthResponsePayload> RegisterAsync(HttpClient client, string email)
    {
        var response = await client.PostAsJsonAsync("/api/v1/auth/register", new
        {
            email,
            password = "Password123!",
            displayName = "Integration Analyst"
        });

        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        return await ReadJsonAsync<AuthResponsePayload>(response);
    }

    private static async Task<DatasetUploadPayload> UploadCsvAsync(
        HttpClient client,
        string fileName,
        string content)
    {
        using var multipart = new MultipartFormDataContent();
        using var file = new ByteArrayContent(Encoding.UTF8.GetBytes(content));
        file.Headers.ContentType = new MediaTypeHeaderValue("text/csv");
        multipart.Add(file, "file", fileName);

        var response = await client.PostAsync("/api/v1/datasets", multipart);
        var upload = await ReadJsonAsync<DatasetUploadPayload>(response);

        Assert.Equal(HttpStatusCode.Created, response.StatusCode);
        Assert.False(string.IsNullOrWhiteSpace(upload.DatasetId));
        return upload;
    }

    private static async Task<T> ReadJsonAsync<T>(HttpResponseMessage response)
    {
        var content = await response.Content.ReadAsStringAsync();
        Assert.False(
            string.IsNullOrWhiteSpace(content),
            $"Expected a JSON response body, but received an empty body. Status: {(int)response.StatusCode} {response.StatusCode}.");

        var payload = JsonSerializer.Deserialize<T>(content, JsonOptions);
        Assert.NotNull(payload);
        return payload;
    }

    private static string UniqueEmail()
    {
        return $"integration-{Guid.NewGuid():N}@bdflevi.local";
    }

    private HttpClient CreateApiClient()
    {
        return factory.CreateClient(new WebApplicationFactoryClientOptions
        {
            BaseAddress = new Uri("https://localhost")
        });
    }

    private sealed record AuthResponsePayload(
        string AccessToken,
        string TokenType,
        int ExpiresInSeconds,
        JsonElement User);

    private sealed record DatasetUploadPayload(
        string DatasetId,
        string FileName,
        string Format,
        int RecordCount);
}

[CollectionDefinition("API integration tests", DisableParallelization = true)]
public sealed class ApiIntegrationTestCollection : ICollectionFixture<IntegrationTestWebApplicationFactory>;
