using System.IdentityModel.Tokens.Jwt;
using System.Security.Claims;
using System.Security.Cryptography;
using Microsoft.Extensions.Options;
using Microsoft.IdentityModel.Tokens;
using TraceLinq.Api.Options;
using TraceLinq.Data.Models;

namespace TraceLinq.Api.Services;

public interface ITokenService
{
    /// <summary>Creates a signed access token for the user.</summary>
    (string Token, DateTime ExpiresAt) CreateAccessToken(User user);
}

/// <summary>
/// Issues RS256 tokens. The private key signs; validation only needs the public half,
/// so a service that only validates never has to hold a signing secret.
/// </summary>
public class TokenService : ITokenService
{
    private readonly JwtOptions _options;
    private readonly SigningCredentials _credentials;

    public TokenService(IOptions<JwtOptions> options, SigningKeys keys)
    {
        _options = options.Value;
        _credentials = new SigningCredentials(keys.Key, SecurityAlgorithms.RsaSha256);
    }

    public (string Token, DateTime ExpiresAt) CreateAccessToken(User user)
    {
        var now = DateTime.UtcNow;
        var expires = now.AddMinutes(_options.AccessTokenMinutes);

        var claims = new List<Claim>
        {
            new(JwtRegisteredClaimNames.Sub, user.UserId.ToString()),
            new(JwtRegisteredClaimNames.Jti, Guid.NewGuid().ToString()),
            new("role", user.Role.ToString())
        };
        // Absent means "no", so every existing token (issued before this claim existed) still reads as "no".
        if (user.MustChangePassword)
            claims.Add(new Claim("pwd_change", "1"));

        var jwt = new JwtSecurityToken(
            issuer: _options.Issuer,
            audience: _options.Audience,
            claims: claims,
            notBefore: now,
            expires: expires,
            signingCredentials: _credentials);

        return (new JwtSecurityTokenHandler().WriteToken(jwt), expires);
    }
}

/// <summary>Holds the RSA key used to sign and validate tokens. Registered as a singleton.</summary>
public class SigningKeys
{
    public RsaSecurityKey Key { get; }

    public SigningKeys(RsaSecurityKey key) => Key = key;

    /// <summary>
    /// Loads the key from <see cref="JwtOptions.PrivateKeyPem"/>. With no key configured, a
    /// temporary one is generated in Development (tokens stop working after a restart);
    /// in any other environment a missing key is a startup error.
    /// </summary>
    public static SigningKeys Create(JwtOptions options, bool isDevelopment)
    {
        RSA rsa;
        if (!string.IsNullOrWhiteSpace(options.PrivateKeyPem))
        {
            rsa = RSA.Create();
            rsa.ImportFromPem(options.PrivateKeyPem);
        }
        else if (isDevelopment)
        {
            rsa = RSA.Create(2048);
        }
        else
        {
            throw new InvalidOperationException(
                "Jwt:PrivateKeyPem is not configured. Provide an RSA private key (PEM) through secrets or environment variables.");
        }

        return new SigningKeys(new RsaSecurityKey(rsa) { KeyId = "tracelinq-1" });
    }
}
