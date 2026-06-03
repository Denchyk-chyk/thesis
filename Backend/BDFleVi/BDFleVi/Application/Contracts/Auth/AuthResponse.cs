namespace BDFleVi.Application.Contracts.Auth;

public sealed record AuthResponse(
    string AccessToken,
    string TokenType,
    int ExpiresInSeconds,
    AuthUserDto User);
