using BDFleVi.Domain.Users;

namespace BDFleVi.Application.Abstractions.Repositories;

public interface IUserRepository
{
    Task<ApplicationUser?> GetByIdAsync(string userId, CancellationToken cancellationToken);

    Task<ApplicationUser?> GetByNormalizedEmailAsync(string normalizedEmail, CancellationToken cancellationToken);

    Task AddAsync(ApplicationUser user, CancellationToken cancellationToken);

    Task<long> DeleteSmokeTestUsersAsync(CancellationToken cancellationToken);
}
