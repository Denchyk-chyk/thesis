using System.IdentityModel.Tokens.Jwt;
using System.Security.Claims;
using BDFleVi.Application.Services;
using BDFleVi.Domain.Users;
using BDFleVi.Options;
using Microsoft.Extensions.Options;

namespace BDFleVi.Tests.Auth;

public sealed class JwtTokenServiceTests
{
    [Fact]
    public void CreateToken_IncludesUserClaimsAndRoles()
    {
        var service = new JwtTokenService(Microsoft.Extensions.Options.Options.Create(new JwtOptions
        {
            Issuer = "BDFleVi.Api",
            Audience = "BDFleVi.Client",
            SigningKey = "BDFleVi-test-signing-key-with-enough-length-2026",
            ExpiresInMinutes = 30
        }));
        var user = new ApplicationUser(
            "user-1",
            "user@example.com",
            "USER@EXAMPLE.COM",
            "Test User",
            "hash",
            ["User"],
            DateTimeOffset.UtcNow);

        var response = service.CreateToken(user);
        var token = new JwtSecurityTokenHandler().ReadJwtToken(response.AccessToken);

        Assert.Equal("Bearer", response.TokenType);
        Assert.Equal(1800, response.ExpiresInSeconds);
        Assert.Equal("BDFleVi.Api", token.Issuer);
        Assert.Contains(token.Audiences, audience => audience == "BDFleVi.Client");
        Assert.Contains(token.Claims, claim => claim.Type == ClaimTypes.NameIdentifier && claim.Value == "user-1");
        Assert.Contains(token.Claims, claim => claim.Type == ClaimTypes.Role && claim.Value == "User");
    }
}
