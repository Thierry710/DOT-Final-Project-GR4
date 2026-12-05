namespace TraceLinq.Api.Options;

/// <summary>Bound from the "Jwt" configuration section.</summary>
public class JwtOptions
{
    public const string SectionName = "Jwt";

    public string Issuer { get; set; } = "TraceLinq.Api";
    public string Audience { get; set; } = "TraceLinq.Client";

    /// <summary>Access token lifetime. The audit plan calls for about 15 minutes.</summary>
    public int AccessTokenMinutes { get; set; } = 15;

    /// <summary>Refresh token lifetime. It lives in an httpOnly cookie and is swapped for a new one on every use.</summary>
    public int RefreshTokenDays { get; set; } = 7;

    /// <summary>
    /// RSA private key in PEM format (PKCS#8 or PKCS#1). Set it through user-secrets or the
    /// Jwt__PrivateKeyPem environment variable, never in a committed file. When empty, the API
    /// generates a temporary key at startup, but only in Development.
    /// </summary>
    public string? PrivateKeyPem { get; set; }
}
