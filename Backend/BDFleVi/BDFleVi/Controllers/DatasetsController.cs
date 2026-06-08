using System.ComponentModel.DataAnnotations;
using System.Security.Claims;
using BDFleVi.Application.Abstractions.Repositories;
using BDFleVi.Application.Abstractions.Services;
using BDFleVi.Application.Contracts.Datasets;
using BDFleVi.Application.Contracts.Preprocessing;
using BDFleVi.Application.Errors;
using BDFleVi.Application.Security;
using BDFleVi.Domain.Datasets;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.RateLimiting;

namespace BDFleVi.Controllers;

[ApiController]
[Authorize]
[Route(ApiRoutes.V1 + "/datasets")]
public sealed class DatasetsController : ControllerBase
{
    private readonly IDatasetUploadService uploadService;
    private readonly IDatasetQueryService queryService;
    private readonly IVisualizationService visualizationService;
    private readonly IDatasetDeletionService deletionService;
    private readonly IDatasetRepository datasetRepository;

    public DatasetsController(
        IDatasetUploadService uploadService,
        IDatasetQueryService queryService,
        IVisualizationService visualizationService,
        IDatasetDeletionService deletionService,
        IDatasetRepository datasetRepository)
    {
        this.uploadService = uploadService;
        this.queryService = queryService;
        this.visualizationService = visualizationService;
        this.deletionService = deletionService;
        this.datasetRepository = datasetRepository;
    }

    [HttpPost]
    [Consumes("multipart/form-data")]
    [EnableRateLimiting(RateLimitPolicyNames.Upload)]
    public async Task<ActionResult<DatasetUploadResult>> Upload(
        [FromForm] DatasetUploadForm? form,
        CancellationToken cancellationToken)
    {
        if (form is null)
        {
            throw ApiException.Validation("Dataset upload form is required.");
        }

        if (form.File is null || form.File.Length == 0)
        {
            throw ApiException.Validation("Dataset file is required.");
        }

        var ownerId = GetOwnerId();
        var format = form.Format ?? DetectFormat(form.File.FileName);

        await using var stream = form.File.OpenReadStream();
        var result = await uploadService.UploadAsync(
            new DatasetUploadRequest(
                ownerId,
                form.File.FileName,
                form.File.ContentType,
                format,
                stream,
                form.File.Length),
            cancellationToken);

        return CreatedAtAction(nameof(GetById), new { datasetId = result.DatasetId }, result);
    }

    [HttpGet]
    public async Task<ActionResult<IReadOnlyCollection<DatasetSummaryDto>>> List(CancellationToken cancellationToken)
    {
        var result = await queryService.ListByOwnerAsync(GetOwnerId(), cancellationToken);
        return Ok(result);
    }

    [HttpGet("{datasetId}")]
    public async Task<ActionResult<DatasetSummaryDto>> GetById(
        string datasetId,
        CancellationToken cancellationToken)
    {
        var metadata = await datasetRepository.GetMetadataAsync(datasetId, cancellationToken);
        if (metadata is null)
        {
            throw ApiException.NotFound("Dataset was not found.");
        }

        if (!IsOwnedByCurrentUser(metadata))
        {
            throw ApiException.Forbidden("Dataset belongs to another user.");
        }

        var result = await queryService.GetAsync(datasetId, cancellationToken);
        return result is null ? NotFound() : Ok(result);
    }

    [HttpPost("{datasetId}/visualize")]
    public async Task<IActionResult> Visualize(
        string datasetId,
        [FromBody] PreprocessingOptionsDto? options,
        CancellationToken cancellationToken)
    {
        if (options is null)
        {
            throw ApiException.Validation("Visualization request body is required.");
        }

        var metadata = await datasetRepository.GetMetadataAsync(datasetId, cancellationToken);
        if (metadata is null)
        {
            throw ApiException.NotFound("Dataset was not found.");
        }

        if (!IsOwnedByCurrentUser(metadata))
        {
            throw ApiException.Forbidden("Dataset belongs to another user.");
        }

        var payload = await visualizationService.BuildPayloadAsync(datasetId, options, cancellationToken);
        return Ok(payload);
    }

    [HttpDelete("{datasetId}")]
    public async Task<IActionResult> Delete(string datasetId, CancellationToken cancellationToken)
    {
        await deletionService.DeleteAsync(datasetId, GetOwnerId(), cancellationToken);
        return NoContent();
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

    private bool IsOwnedByCurrentUser(DatasetMetadata metadata)
    {
        return string.Equals(metadata.OwnerId, GetOwnerId(), StringComparison.Ordinal);
    }

    private static DatasetFileFormat DetectFormat(string fileName)
    {
        var extension = Path.GetExtension(fileName);
        return extension.ToLowerInvariant() switch
        {
            ".csv" => DatasetFileFormat.Csv,
            ".json" => DatasetFileFormat.Json,
            _ => throw ApiException.UnsupportedFormat("Only CSV and JSON datasets are supported.")
        };
    }

    public sealed class DatasetUploadForm
    {
        [Required]
        public IFormFile? File { get; set; }

        public DatasetFileFormat? Format { get; set; }
    }
}
