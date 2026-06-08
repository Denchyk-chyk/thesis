using BDFleVi.Application.Abstractions.Services;
using BDFleVi.Application.Contracts.Auth;
using BDFleVi.Application.Errors;
using BDFleVi.Application.Security;
using System.Security.Claims;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.RateLimiting;

namespace BDFleVi.Controllers;

[ApiController]
[Route(ApiRoutes.V1 + "/auth")]
public sealed class AuthController : ControllerBase
{
    private readonly IAuthService authService;

    public AuthController(IAuthService authService)
    {
        this.authService = authService;
    }

    [AllowAnonymous]
    [HttpPost("register")]
    [EnableRateLimiting(RateLimitPolicyNames.Auth)]
    public async Task<ActionResult<AuthResponse>> Register(
        [FromBody] RegisterRequest? request,
        CancellationToken cancellationToken)
    {
        if (request is null)
        {
            throw ApiException.Validation("Registration request body is required.");
        }

        var result = await authService.RegisterAsync(request, cancellationToken);
        return Ok(result);
    }

    [AllowAnonymous]
    [HttpPost("login")]
    [EnableRateLimiting(RateLimitPolicyNames.Auth)]
    public async Task<ActionResult<AuthResponse>> Login(
        [FromBody] LoginRequest? request,
        CancellationToken cancellationToken)
    {
        if (request is null)
        {
            throw ApiException.Validation("Login request body is required.");
        }

        var result = await authService.LoginAsync(request, cancellationToken);
        return Ok(result);
    }

    [Authorize]
    [HttpPost("refresh")]
    [EnableRateLimiting(RateLimitPolicyNames.Auth)]
    public async Task<ActionResult<AuthResponse>> Refresh(CancellationToken cancellationToken)
    {
        var userId = User.FindFirstValue(ClaimTypes.NameIdentifier);
        var result = await authService.RefreshAsync(userId ?? string.Empty, cancellationToken);
        return Ok(result);
    }
}
