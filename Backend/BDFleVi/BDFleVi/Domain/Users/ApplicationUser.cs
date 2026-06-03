namespace BDFleVi.Domain.Users;

public sealed record ApplicationUser(
    string Id,
    string Email,
    string NormalizedEmail,
    string DisplayName,
    string PasswordHash,
    IReadOnlyCollection<string> Roles,
    DateTimeOffset CreatedAt);
