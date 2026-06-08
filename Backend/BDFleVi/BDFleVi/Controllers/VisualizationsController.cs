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
