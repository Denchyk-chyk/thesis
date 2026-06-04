using BDFleVi.Application.Abstractions.Repositories;
using BDFleVi.Application.Abstractions.Services;
using BDFleVi.Application.Contracts.Auth;
using BDFleVi.Application.Errors;
using BDFleVi.Application.Services;
using BDFleVi.Domain.Users;
using Microsoft.AspNetCore.Identity;

namespace BDFleVi.Tests.Auth;

public sealed class AuthServiceTests
{
    [Fact]
    public async Task RegisterAsync_HashesPasswordPersistsUserAndReturnsToken()
    {
        var repository = new FakeUserRepository();
        var service = new AuthService(
            repository,
            new PasswordHasher<ApplicationUser>(),
            new FakeJwtTokenService());

        var response = await service.RegisterAsync(
            new RegisterRequest("user@example.com", "Password123!", "Test User"),
            CancellationToken.None);

        Assert.NotNull(repository.CreatedUser);
        Assert.Equal("USER@EXAMPLE.COM", repository.CreatedUser.NormalizedEmail);
        Assert.NotEqual("Password123!", repository.CreatedUser.PasswordHash);
        Assert.Equal("fake-token", response.AccessToken);
        Assert.Equal(repository.CreatedUser.Id, response.User.Id);
    }

    [Fact]
    public async Task RegisterAsync_RejectsDuplicateEmail()
    {
        var repository = new FakeUserRepository();
        repository.Seed(new ApplicationUser(
            "user-1",
            "user@example.com",
            "USER@EXAMPLE.COM",
            "Existing User",
            "hash",
            ["User"],
            DateTimeOffset.UtcNow));
        var service = new AuthService(
            repository,
            new PasswordHasher<ApplicationUser>(),
            new FakeJwtTokenService());

        var exception = await Assert.ThrowsAsync<ApiException>(() => service.RegisterAsync(
            new RegisterRequest("USER@example.com", "Password123!", "Test User"),
            CancellationToken.None));

        Assert.Equal(ApiErrorCode.Conflict, exception.Code);
        Assert.Equal(409, exception.StatusCode);
    }

    [Fact]
    public async Task RegisterAsync_RejectsNullRequest()
    {
        var service = new AuthService(
            new FakeUserRepository(),
            new PasswordHasher<ApplicationUser>(),
            new FakeJwtTokenService());

        var exception = await Assert.ThrowsAsync<ApiException>(() =>
            service.RegisterAsync(null!, CancellationToken.None));

        Assert.Equal(ApiErrorCode.ValidationFailed, exception.Code);
        Assert.Equal(400, exception.StatusCode);
        Assert.Equal("Registration request body is required.", exception.Message);
    }

    [Fact]
    public async Task LoginAsync_RejectsInvalidPassword()
    {
        var repository = new FakeUserRepository();
        var hasher = new PasswordHasher<ApplicationUser>();
        var userWithoutPassword = new ApplicationUser(
            "user-1",
            "user@example.com",
            "USER@EXAMPLE.COM",
            "Existing User",
            string.Empty,
            ["User"],
            DateTimeOffset.UtcNow);
        repository.Seed(userWithoutPassword with
        {
            PasswordHash = hasher.HashPassword(userWithoutPassword, "Password123!")
        });
        var service = new AuthService(repository, hasher, new FakeJwtTokenService());

        var exception = await Assert.ThrowsAsync<ApiException>(() => service.LoginAsync(
            new LoginRequest("user@example.com", "WrongPassword123!"),
            CancellationToken.None));

        Assert.Equal(ApiErrorCode.ValidationFailed, exception.Code);
        Assert.Equal(400, exception.StatusCode);
    }

    [Fact]
    public async Task LoginAsync_RejectsNullRequest()
    {
        var service = new AuthService(
            new FakeUserRepository(),
            new PasswordHasher<ApplicationUser>(),
            new FakeJwtTokenService());

        var exception = await Assert.ThrowsAsync<ApiException>(() =>
            service.LoginAsync(null!, CancellationToken.None));

        Assert.Equal(ApiErrorCode.ValidationFailed, exception.Code);
        Assert.Equal(400, exception.StatusCode);
        Assert.Equal("Login request body is required.", exception.Message);
    }

    [Fact]
    public async Task LoginAsync_ReturnsTokenForValidPassword()
    {
        var repository = new FakeUserRepository();
        var hasher = new PasswordHasher<ApplicationUser>();
        var userWithoutPassword = new ApplicationUser(
            "user-1",
            "user@example.com",
            "USER@EXAMPLE.COM",
            "Existing User",
            string.Empty,
            ["User"],
            DateTimeOffset.UtcNow);
        repository.Seed(userWithoutPassword with
        {
            PasswordHash = hasher.HashPassword(userWithoutPassword, "Password123!")
        });
        var service = new AuthService(repository, hasher, new FakeJwtTokenService());

        var response = await service.LoginAsync(
            new LoginRequest("user@example.com", "Password123!"),
            CancellationToken.None);

        Assert.Equal("fake-token", response.AccessToken);
        Assert.Equal("user-1", response.User.Id);
    }

    private sealed class FakeUserRepository : IUserRepository
    {
        private readonly Dictionary<string, ApplicationUser> usersByEmail = new(StringComparer.Ordinal);

        public ApplicationUser? CreatedUser { get; private set; }

        public void Seed(ApplicationUser user)
        {
            usersByEmail[user.NormalizedEmail] = user;
        }

        public Task<ApplicationUser?> GetByIdAsync(string userId, CancellationToken cancellationToken)
        {
            return Task.FromResult(usersByEmail.Values.FirstOrDefault(user => user.Id == userId));
        }

        public Task<ApplicationUser?> GetByNormalizedEmailAsync(
            string normalizedEmail,
            CancellationToken cancellationToken)
        {
            usersByEmail.TryGetValue(normalizedEmail, out var user);
            return Task.FromResult(user);
        }

        public Task AddAsync(ApplicationUser user, CancellationToken cancellationToken)
        {
            CreatedUser = user;
            usersByEmail[user.NormalizedEmail] = user;
            return Task.CompletedTask;
        }
    }

    private sealed class FakeJwtTokenService : IJwtTokenService
    {
        public AuthResponse CreateToken(ApplicationUser user)
        {
            return new AuthResponse(
                "fake-token",
                "Bearer",
                3600,
                new AuthUserDto(user.Id, user.Email, user.DisplayName, user.Roles));
        }
    }
}
