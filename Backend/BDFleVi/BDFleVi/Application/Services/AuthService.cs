using BDFleVi.Application.Abstractions.Repositories;
using BDFleVi.Application.Abstractions.Services;
using BDFleVi.Application.Contracts.Auth;
using BDFleVi.Application.Errors;
using BDFleVi.Domain.Users;
using Microsoft.AspNetCore.Identity;

namespace BDFleVi.Application.Services;

public sealed class AuthService : IAuthService
{
    private static readonly string[] DefaultRoles = ["User"];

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
    }

    private static string NormalizeEmail(string email)
    {
        return email.Trim().ToUpperInvariant();
    }
}
