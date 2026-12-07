namespace TraceLinq.Api.Options;

/// <summary>Bound from the "RateLimit" configuration section. Limits are per client IP address.</summary>
public class RateLimitOptions
{
    public const string SectionName = "RateLimit";

    /// <summary>Login attempts allowed per window.</summary>
    public int LoginPermitLimit { get; set; } = 5;

    /// <summary>Public trace lookups allowed per window.</summary>
    public int TracePermitLimit { get; set; } = 30;

    /// <summary>Token refreshes allowed per window.</summary>
    public int RefreshPermitLimit { get; set; } = 20;

    /// <summary>Password changes allowed per window. Low on purpose: each try guesses the current password.</summary>
    public int ChangePasswordPermitLimit { get; set; } = 5;

    public int WindowSeconds { get; set; } = 60;
}

public static class RateLimitPolicies
{
    public const string Login = "login";
    public const string PublicTrace = "public-trace";
    public const string Refresh = "refresh";
    public const string ChangePassword = "change-password";
}
