using BDFleVi.Application.Contracts.Auth;
using BDFleVi.Domain.Users;

namespace BDFleVi.Application.Abstractions.Services;

public interface IJwtTokenService
{
    AuthResponse CreateToken(ApplicationUser user);
}
