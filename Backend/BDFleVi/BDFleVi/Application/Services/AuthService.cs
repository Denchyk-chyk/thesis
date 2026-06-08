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
