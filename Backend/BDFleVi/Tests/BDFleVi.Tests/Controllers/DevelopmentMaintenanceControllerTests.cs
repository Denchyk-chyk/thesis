using BDFleVi.Application.Abstractions.Repositories;
using BDFleVi.Application.Errors;
using BDFleVi.Controllers;
using BDFleVi.Domain.Users;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Mvc;
using Microsoft.Extensions.FileProviders;
using Microsoft.Extensions.Hosting;

namespace BDFleVi.Tests.Controllers;

public sealed class DevelopmentMaintenanceControllerTests
{
    [Fact]
    public async Task DeleteSmokeUsers_DeletesSmokeUsersInDevelopment()
    {
        var repository = new FakeUserRepository { DeletedCount = 2 };
        var controller = new DevelopmentMaintenanceController(
            repository,
            new FakeEnvironment { EnvironmentName = Environments.Development });

        var result = await controller.DeleteSmokeUsers(CancellationToken.None);

        var okResult = Assert.IsType<OkObjectResult>(result.Result);
        var payload = Assert.IsType<DevelopmentCleanupResult>(okResult.Value);
        Assert.Equal(2, payload.DeletedCount);
        Assert.True(repository.DeleteWasCalled);
    }

    [Fact]
    public async Task DeleteSmokeUsers_IsUnavailableOutsideDevelopment()
    {
        var controller = new DevelopmentMaintenanceController(
            new FakeUserRepository(),
            new FakeEnvironment { EnvironmentName = Environments.Production });

        var exception = await Assert.ThrowsAsync<ApiException>(() =>
            controller.DeleteSmokeUsers(CancellationToken.None));

        Assert.Equal(ApiErrorCode.NotFound, exception.Code);
        Assert.Equal(404, exception.StatusCode);
        Assert.Equal("Development maintenance endpoint is not available.", exception.Message);
    }

    private sealed class FakeUserRepository : IUserRepository
    {
        public long DeletedCount { get; init; }

        public bool DeleteWasCalled { get; private set; }

        public Task<ApplicationUser?> GetByIdAsync(string userId, CancellationToken cancellationToken)
        {
            return Task.FromResult<ApplicationUser?>(null);
        }

        public Task<ApplicationUser?> GetByNormalizedEmailAsync(
            string normalizedEmail,
            CancellationToken cancellationToken)
        {
            return Task.FromResult<ApplicationUser?>(null);
        }

        public Task AddAsync(ApplicationUser user, CancellationToken cancellationToken)
        {
            return Task.CompletedTask;
        }

        public Task<long> DeleteSmokeTestUsersAsync(CancellationToken cancellationToken)
        {
            DeleteWasCalled = true;
            return Task.FromResult(DeletedCount);
        }
    }

    private sealed class FakeEnvironment : IWebHostEnvironment
    {
        public string EnvironmentName { get; set; } = Environments.Development;

        public string ApplicationName { get; set; } = "BDFleVi.Tests";

        public string WebRootPath { get; set; } = string.Empty;

        public IFileProvider WebRootFileProvider { get; set; } = new NullFileProvider();

        public string ContentRootPath { get; set; } = string.Empty;

        public IFileProvider ContentRootFileProvider { get; set; } = new NullFileProvider();
    }
}
