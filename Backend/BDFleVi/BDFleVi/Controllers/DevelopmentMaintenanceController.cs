using BDFleVi.Application.Abstractions.Repositories;
using BDFleVi.Application.Errors;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;

namespace BDFleVi.Controllers;

[ApiController]
[ApiExplorerSettings(IgnoreApi = true)]
[AllowAnonymous]
[Route(ApiRoutes.V1 + "/development/maintenance")]
public sealed class DevelopmentMaintenanceController : ControllerBase
{
    private readonly IUserRepository userRepository;
    private readonly IWebHostEnvironment environment;

    public DevelopmentMaintenanceController(
        IUserRepository userRepository,
        IWebHostEnvironment environment)
    {
        this.userRepository = userRepository;
        this.environment = environment;
    }

    [HttpDelete("smoke-users")]
    public async Task<ActionResult<DevelopmentCleanupResult>> DeleteSmokeUsers(CancellationToken cancellationToken)
    {
        if (!environment.IsDevelopment())
        {
            throw ApiException.NotFound("Development maintenance endpoint is not available.");
        }

        var deletedCount = await userRepository.DeleteSmokeTestUsersAsync(cancellationToken);
        return Ok(new DevelopmentCleanupResult(deletedCount));
    }
}

public sealed record DevelopmentCleanupResult(long DeletedCount);
