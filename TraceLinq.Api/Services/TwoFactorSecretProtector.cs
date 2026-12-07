using Microsoft.AspNetCore.DataProtection;

namespace TraceLinq.Api.Services;

/// <summary>
/// Encrypts a TOTP secret before it goes into <c>User.TwoFactorSecret</c>, and decrypts it back.
/// A database copy alone is then not enough to generate someone's codes.
/// </summary>
public interface ITwoFactorSecretProtector
{
    string Protect(string secret);
    string Unprotect(string protectedSecret);
}

public class TwoFactorSecretProtector : ITwoFactorSecretProtector
{
    private readonly IDataProtector _protector;

    public TwoFactorSecretProtector(IDataProtectionProvider provider) =>
        _protector = provider.CreateProtector("TraceLinq.TwoFactorSecret");

    public string Protect(string secret) => _protector.Protect(secret);
    public string Unprotect(string protectedSecret) => _protector.Unprotect(protectedSecret);
}
