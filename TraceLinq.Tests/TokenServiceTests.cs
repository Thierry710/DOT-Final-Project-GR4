using System.IdentityModel.Tokens.Jwt;
using Microsoft.Extensions.Options;
using Microsoft.IdentityModel.Tokens;
using TraceLinq.Api.Options;
using TraceLinq.Api.Services;
using TraceLinq.Data.Models;

namespace TraceLinq.Tests;

public class TokenServiceTests
{
    private static readonly JwtOptions Options = new() { AccessTokenMinutes = 15 };

    private static (TokenService Service, SigningKeys Keys) Create(JwtOptions? options = null)
    {
        options ??= Options;
        var keys = SigningKeys.Create(options, isDevelopment: true);
        return (new TokenService(Microsoft.Extensions.Options.Options.Create(options), keys), keys);
    }

    private static readonly User Producer = new() { UserId = 7, Username = "p", Role = UserRole.Producer };

    private static TokenValidationParameters Validation(SigningKeys keys) => new()
    {
        ValidIssuer = Options.Issuer,
        ValidAudience = Options.Audience,
        IssuerSigningKey = keys.Key,
        ValidAlgorithms = new[] { SecurityAlgorithms.RsaSha256 }
    };

    [Fact]
    public void Token_contains_user_id_and_role_and_validates()
    {
        var (service, keys) = Create();
        var (token, _) = service.CreateAccessToken(Producer);

        var handler = new JwtSecurityTokenHandler { MapInboundClaims = false };
        var principal = handler.ValidateToken(token, Validation(keys), out _);

        Assert.Equal("7", principal.FindFirst("sub")!.Value);
        Assert.Equal("Producer", principal.FindFirst("role")!.Value);
    }

    [Fact]
    public void Token_is_signed_with_RS256_and_expires_after_configured_minutes()
    {
        var (service, _) = Create();
        var before = DateTime.UtcNow;
        var (token, expires) = service.CreateAccessToken(Producer);

        var jwt = new JwtSecurityTokenHandler().ReadJwtToken(token);
        Assert.Equal("RS256", jwt.Header.Alg);
        Assert.InRange(expires, before.AddMinutes(14.9), before.AddMinutes(15.1));
    }

    [Fact]
    public void Token_signed_with_another_key_is_rejected()
    {
        var (service, _) = Create();
        var (_, otherKeys) = Create();
        var (token, _) = service.CreateAccessToken(Producer);

        var handler = new JwtSecurityTokenHandler { MapInboundClaims = false };
        Assert.Throws<SecurityTokenInvalidSignatureException>(() =>
            handler.ValidateToken(token, Validation(otherKeys), out _));
    }

    [Fact]
    public void Missing_key_outside_development_is_an_error()
    {
        Assert.Throws<InvalidOperationException>(() => SigningKeys.Create(new JwtOptions(), isDevelopment: false));
    }
}
