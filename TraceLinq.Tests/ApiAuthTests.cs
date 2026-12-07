using System.IdentityModel.Tokens.Jwt;
using System.Net;
using System.Net.Http.Headers;
using System.Net.Http.Json;
using Microsoft.IdentityModel.Tokens;
using TraceLinq.Api.DTOs;

namespace TraceLinq.Tests;

[Collection("api")]
public class ApiAuthTests : IClassFixture<ApiFactory>
{
    private readonly ApiFactory _factory;

    public ApiAuthTests(ApiFactory factory)
    {
        _factory = factory;
        _factory.EnsureSeeded();
    }

    private Task<HttpResponseMessage> LoginAsync(string username, string password) =>
        _factory.CreateClient().PostAsJsonAsync("/api/auth/login",
            new LoginRequest { Username = username, Password = password });

    /// <summary>Builds a token the way the API does, with knobs for the things we want to break.</summary>
    private string MakeToken(
        DateTime? expires = null, string issuer = "TraceLinq.Api", string audience = "TraceLinq.Client",
        RsaSecurityKey? key = null, string role = "Producer", int userId = 2)
    {
        var signing = key ?? new RsaSecurityKey(_factory.Rsa);
        var now = DateTime.UtcNow;
        var jwt = new JwtSecurityToken(
            issuer, audience,
            new[] { new System.Security.Claims.Claim("sub", userId.ToString()), new System.Security.Claims.Claim("role", role) },
            notBefore: now.AddHours(-2),
            expires: expires ?? now.AddMinutes(15),
            signingCredentials: new SigningCredentials(signing, SecurityAlgorithms.RsaSha256));
        return new JwtSecurityTokenHandler().WriteToken(jwt);
    }

    private async Task<HttpStatusCode> MeStatusAsync(string? token)
    {
        var client = _factory.CreateClient();
        if (token != null) client.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer", token);
        return (await client.GetAsync("/api/auth/me")).StatusCode;
    }

    // ---------- login ----------

    [Fact]
    public async Task Login_with_valid_credentials_returns_token_and_user()
    {
        var response = await LoginAsync("producer1", ApiFactory.Password);

        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        var body = (await response.Content.ReadFromJsonAsync<LoginResponse>(Json.Options))!;
        Assert.False(string.IsNullOrEmpty(body.AccessToken));
        Assert.Equal("Producer", body.User!.Role);
        Assert.True(body.ExpiresAt > DateTime.UtcNow);
    }

    [Theory]
    [InlineData("producer1", "wrong-password")]
    [InlineData("nobody", "Pass@123")]
    [InlineData("retired", "Pass@123")] // deactivated account
    public async Task Login_with_bad_credentials_returns_401(string username, string password)
    {
        var response = await LoginAsync(username, password);
        Assert.Equal(HttpStatusCode.Unauthorized, response.StatusCode);
    }

    [Fact]
    public async Task Login_with_missing_fields_returns_400()
    {
        var response = await _factory.CreateClient().PostAsJsonAsync("/api/auth/login", new { });
        Assert.Equal(HttpStatusCode.BadRequest, response.StatusCode);
    }

    // ---------- token validation ----------

    [Fact]
    public async Task Me_without_a_token_is_401()
    {
        Assert.Equal(HttpStatusCode.Unauthorized, await MeStatusAsync(null));
    }

    [Fact]
    public async Task Me_with_a_valid_token_is_200()
    {
        Assert.Equal(HttpStatusCode.OK, await MeStatusAsync(MakeToken(userId: _factory.UserId("producer1"))));
    }

    [Fact]
    public async Task Expired_token_is_rejected()
    {
        var token = MakeToken(expires: DateTime.UtcNow.AddMinutes(-5), userId: _factory.UserId("producer1"));
        Assert.Equal(HttpStatusCode.Unauthorized, await MeStatusAsync(token));
    }

    [Fact]
    public async Task Token_signed_with_a_different_key_is_rejected()
    {
        var other = new RsaSecurityKey(System.Security.Cryptography.RSA.Create(2048));
        var token = MakeToken(key: other, userId: _factory.UserId("producer1"));
        Assert.Equal(HttpStatusCode.Unauthorized, await MeStatusAsync(token));
    }

    [Theory]
    [InlineData("someone-else", "TraceLinq.Client")]
    [InlineData("TraceLinq.Api", "another-app")]
    public async Task Token_with_wrong_issuer_or_audience_is_rejected(string issuer, string audience)
    {
        var token = MakeToken(issuer: issuer, audience: audience, userId: _factory.UserId("producer1"));
        Assert.Equal(HttpStatusCode.Unauthorized, await MeStatusAsync(token));
    }

    [Fact]
    public async Task Tampered_token_is_rejected()
    {
        var token = MakeToken(userId: _factory.UserId("producer1"));
        var parts = token.Split('.');
        // Swap the payload for one claiming a different role; the signature no longer matches.
        var forged = System.Text.Encoding.UTF8.GetBytes("{\"sub\":\"1\",\"role\":\"Admin\",\"iss\":\"TraceLinq.Api\",\"aud\":\"TraceLinq.Client\",\"exp\":9999999999}");
        parts[1] = Base64UrlEncoder.Encode(forged);
        Assert.Equal(HttpStatusCode.Unauthorized, await MeStatusAsync(string.Join('.', parts)));
    }

    [Fact]
    public async Task Token_of_a_deactivated_user_stops_working()
    {
        var client = await _factory.ClientForAsync("producer2");
        Assert.Equal(HttpStatusCode.OK, (await client.GetAsync("/api/auth/me")).StatusCode);

        _factory.Deactivate("producer2");

        Assert.Equal(HttpStatusCode.Unauthorized, (await client.GetAsync("/api/auth/me")).StatusCode);
    }

    // ---------- role checks ----------

    [Fact]
    public async Task Protected_endpoints_need_a_token()
    {
        var client = _factory.CreateClient();
        Assert.Equal(HttpStatusCode.Unauthorized, (await client.GetAsync("/api/batches")).StatusCode);
        Assert.Equal(HttpStatusCode.Unauthorized, (await client.GetAsync("/api/locations")).StatusCode);
        Assert.Equal(HttpStatusCode.Unauthorized,
            (await client.PostAsJsonAsync("/api/batches", new { })).StatusCode);
    }

    [Theory]
    [InlineData("inspector1", "POST", "/api/batches")]
    [InlineData("warehouse1", "POST", "/api/batches")]
    [InlineData("admin", "POST", "/api/batches")]
    [InlineData("producer1", "POST", "/api/batches/BT-1/inspection")]
    [InlineData("warehouse1", "POST", "/api/batches/BT-1/inspection")]
    [InlineData("producer1", "POST", "/api/batches/BT-1/receive")]
    [InlineData("inspector1", "POST", "/api/batches/BT-1/receive")]
    [InlineData("producer1", "POST", "/api/batches/BT-1/export")]
    [InlineData("inspector1", "POST", "/api/batches/BT-1/export")]
    public async Task Wrong_role_is_forbidden(string username, string method, string url)
    {
        var client = await _factory.ClientForAsync(username);
        var response = await client.SendAsync(new HttpRequestMessage(new HttpMethod(method), url)
        {
            Content = JsonContent.Create(new { })
        });
        Assert.Equal(HttpStatusCode.Forbidden, response.StatusCode);
    }
}
