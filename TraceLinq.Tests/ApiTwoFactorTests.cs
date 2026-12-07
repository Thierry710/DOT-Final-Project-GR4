using System.Net;
using System.Net.Http.Headers;
using System.Net.Http.Json;
using TraceLinq.Api.DTOs;
using TraceLinq.Data.Security;

namespace TraceLinq.Tests;

[Collection("api")]
public class ApiTwoFactorTests : IClassFixture<ApiFactory>
{
    private readonly ApiFactory _factory;

    public ApiTwoFactorTests(ApiFactory factory)
    {
        _factory = factory;
        _factory.EnsureSeeded();
    }

    private async Task<HttpClient> SignedInClientAsync(string username)
    {
        var client = _factory.CreateClient();
        var response = await client.PostAsJsonAsync("/api/auth/login",
            new LoginRequest { Username = username, Password = ApiFactory.Password });
        response.EnsureSuccessStatusCode();
        var login = (await response.Content.ReadFromJsonAsync<LoginResponse>(Json.Options))!;
        client.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer", login.AccessToken);
        return client;
    }

    // Finds the current 6-digit code for a secret by brute force - the test only has the public
    // otpauth secret the setup endpoint returned, same as an authenticator app would.
    private static string CurrentCode(string secret)
    {
        var now = DateTimeOffset.UtcNow;
        for (var i = 0; i <= 999_999; i++)
        {
            var candidate = i.ToString("D6");
            if (Totp.Verify(secret, candidate, now))
                return candidate;
        }
        throw new InvalidOperationException("No code matched - Totp.Verify is broken.");
    }

    [Fact]
    public async Task Setup_then_enable_turns_two_factor_on_and_logging_in_then_needs_a_code()
    {
        var client = await SignedInClientAsync("client2");

        var setup = (await (await client.PostAsync("/api/auth/2fa/setup", null))
            .Content.ReadFromJsonAsync<TwoFactorSetupDto>(Json.Options))!;
        Assert.StartsWith("otpauth://totp/", setup.OtpAuthUri);
        Assert.Contains(setup.Secret, setup.OtpAuthUri);

        var code = CurrentCode(setup.Secret);
        var enable = await client.PostAsJsonAsync("/api/auth/2fa/enable", new TwoFactorCodeRequest { Code = code });
        Assert.Equal(HttpStatusCode.NoContent, enable.StatusCode);

        // A plain password is no longer enough: the login response carries a ticket, not tokens.
        var login = await _factory.CreateClient().PostAsJsonAsync("/api/auth/login",
            new LoginRequest { Username = "client2", Password = ApiFactory.Password });
        var body = (await login.Content.ReadFromJsonAsync<LoginResponse>(Json.Options))!;
        Assert.True(body.RequiresTwoFactor);
        Assert.Null(body.AccessToken);
        Assert.NotNull(body.MfaToken);

        // Reuse the code computed above rather than brute-forcing again: a second independent
        // brute-force search can land in a different 30-second step than the first one did.
        var finish = await _factory.CreateClient().PostAsJsonAsync("/api/auth/login/2fa",
            new TwoFactorLoginRequest { MfaToken = body.MfaToken, Code = code });
        Assert.Equal(HttpStatusCode.OK, finish.StatusCode);
        var tokens = (await finish.Content.ReadFromJsonAsync<LoginResponse>(Json.Options))!;
        Assert.False(tokens.RequiresTwoFactor);
        Assert.NotNull(tokens.AccessToken);
    }

    [Fact]
    public async Task Enabling_with_the_wrong_code_fails_and_two_factor_stays_off()
    {
        var client = await SignedInClientAsync("warehouse1");
        var setup = (await (await client.PostAsync("/api/auth/2fa/setup", null))
            .Content.ReadFromJsonAsync<TwoFactorSetupDto>(Json.Options))!;
        var right = CurrentCode(setup.Secret);
        var wrong = right == "000000" ? "111111" : "000000";

        var response = await client.PostAsJsonAsync("/api/auth/2fa/enable", new TwoFactorCodeRequest { Code = wrong });
        Assert.Equal(HttpStatusCode.BadRequest, response.StatusCode);

        var login = await _factory.CreateClient().PostAsJsonAsync("/api/auth/login",
            new LoginRequest { Username = "warehouse1", Password = ApiFactory.Password });
        var body = (await login.Content.ReadFromJsonAsync<LoginResponse>(Json.Options))!;
        Assert.False(body.RequiresTwoFactor);
    }

    [Fact]
    public async Task A_wrong_code_at_the_second_step_of_login_is_a_401()
    {
        var client = await SignedInClientAsync("inspector1");
        var setup = (await (await client.PostAsync("/api/auth/2fa/setup", null))
            .Content.ReadFromJsonAsync<TwoFactorSetupDto>(Json.Options))!;
        await client.PostAsJsonAsync("/api/auth/2fa/enable", new TwoFactorCodeRequest { Code = CurrentCode(setup.Secret) });

        var login = await _factory.CreateClient().PostAsJsonAsync("/api/auth/login",
            new LoginRequest { Username = "inspector1", Password = ApiFactory.Password });
        var body = (await login.Content.ReadFromJsonAsync<LoginResponse>(Json.Options))!;

        var finish = await _factory.CreateClient().PostAsJsonAsync("/api/auth/login/2fa",
            new TwoFactorLoginRequest { MfaToken = body.MfaToken, Code = "000000" });
        Assert.Equal(HttpStatusCode.Unauthorized, finish.StatusCode);
    }

    [Fact]
    public async Task Disabling_needs_the_password_not_a_code_and_turns_it_back_off()
    {
        var client = await SignedInClientAsync("producer2");
        var setup = (await (await client.PostAsync("/api/auth/2fa/setup", null))
            .Content.ReadFromJsonAsync<TwoFactorSetupDto>(Json.Options))!;
        await client.PostAsJsonAsync("/api/auth/2fa/enable", new TwoFactorCodeRequest { Code = CurrentCode(setup.Secret) });

        var wrongPassword = await client.PostAsJsonAsync("/api/auth/2fa/disable", new TwoFactorDisableRequest { Password = "not-it" });
        Assert.Equal(HttpStatusCode.BadRequest, wrongPassword.StatusCode);

        var disable = await client.PostAsJsonAsync("/api/auth/2fa/disable", new TwoFactorDisableRequest { Password = ApiFactory.Password });
        Assert.Equal(HttpStatusCode.NoContent, disable.StatusCode);

        var login = await _factory.CreateClient().PostAsJsonAsync("/api/auth/login",
            new LoginRequest { Username = "producer2", Password = ApiFactory.Password });
        var body = (await login.Content.ReadFromJsonAsync<LoginResponse>(Json.Options))!;
        Assert.False(body.RequiresTwoFactor);
        Assert.NotNull(body.AccessToken);
    }
}
