namespace BDFleVi.Application.Contracts.Auth;

public sealed record AuthUserDto(
    string Id,
    string Email,
    string DisplayName,
    IReadOnlyCollection<string> Roles);
