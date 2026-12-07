using TraceLinq.Data.Security;

namespace TraceLinq.Tests;

public class TotpTests
{
    // Mirrors RFC 6238's HMAC-SHA1 appendix test vector for T=59s: secret "12345678901234567890"
    // Base32-encoded, which must yield the code "94287082" truncated to 6 digits: "287082".
    private const string RfcSecret = "GEZDGNBVGY3TQOJQGEZDGNBVGY3TQOJQ";

    [Fact]
    public void Matches_the_RFC_6238_test_vector()
    {
        var at59Seconds = DateTimeOffset.FromUnixTimeSeconds(59);
        Assert.True(Totp.Verify(RfcSecret, "287082", at59Seconds));
    }

    [Fact]
    public void A_freshly_generated_secret_validates_the_code_for_right_now()
    {
        var secret = Totp.GenerateSecret();
        var now = DateTimeOffset.UtcNow;
        var code = CurrentCode(secret, now);

        Assert.True(Totp.Verify(secret, code, now));
    }

    [Fact]
    public void The_previous_steps_code_still_validates_for_ordinary_clock_drift()
    {
        var secret = Totp.GenerateSecret();
        var stepStart = DateTimeOffset.FromUnixTimeSeconds(DateTimeOffset.UtcNow.ToUnixTimeSeconds() / 30 * 30);
        var code = CurrentCode(secret, stepStart);

        Assert.True(Totp.Verify(secret, code, stepStart.AddSeconds(29)));
        Assert.True(Totp.Verify(secret, code, stepStart.AddSeconds(31))); // next step: still within the +-1 window
    }

    [Fact]
    public void A_code_two_steps_away_is_rejected()
    {
        var secret = Totp.GenerateSecret();
        var now = DateTimeOffset.UtcNow;
        var code = CurrentCode(secret, now);

        Assert.False(Totp.Verify(secret, code, now.AddSeconds(61)));
    }

    [Fact]
    public void A_wrong_code_is_rejected()
    {
        var secret = Totp.GenerateSecret();
        var now = DateTimeOffset.UtcNow;
        var right = CurrentCode(secret, now);
        var wrong = right == "000000" ? "111111" : "000000";

        Assert.False(Totp.Verify(secret, wrong, now));
    }

    [Theory]
    [InlineData("12345")]   // too short
    [InlineData("1234567")] // too long
    [InlineData("12345a")]  // not digits
    [InlineData("")]
    [InlineData(null)]
    public void A_malformed_code_is_rejected_without_throwing(string? code)
    {
        var secret = Totp.GenerateSecret();
        Assert.False(Totp.Verify(secret, code, DateTimeOffset.UtcNow));
    }

    [Fact]
    public void The_otpauth_uri_names_the_issuer_and_account_and_carries_the_secret()
    {
        var uri = Totp.BuildUri("TraceLinq", "pat", "ABCDEFGHIJKLMNOP");

        Assert.StartsWith("otpauth://totp/TraceLinq:pat?", uri);
        Assert.Contains("secret=ABCDEFGHIJKLMNOP", uri);
        Assert.Contains("issuer=TraceLinq", uri);
    }

    // Finds the 6-digit code for `at` by brute force, since Totp does not expose its own generator.
    private static string CurrentCode(string secret, DateTimeOffset at)
    {
        for (var i = 0; i <= 999_999; i++)
        {
            var candidate = i.ToString("D6");
            if (Totp.Verify(secret, candidate, at))
                return candidate;
        }
        throw new InvalidOperationException("No code matched - Totp.Verify is broken.");
    }
}
