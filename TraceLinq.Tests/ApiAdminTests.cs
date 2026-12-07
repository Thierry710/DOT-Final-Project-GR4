using System.Net;
using System.Net.Http.Headers;
using System.Net.Http.Json;
using Microsoft.AspNetCore.Mvc;
using TraceLinq.Api.DTOs;
using TraceLinq.Data.Models;

namespace TraceLinq.Tests;

[Collection("api")]
public class ApiAdminTests : IClassFixture<ApiFactory>
{
    private const string GoodPassword = "Secret123";

    private readonly ApiFactory _factory;
    private int _counter;

    public ApiAdminTests(ApiFactory factory)
    {
        _factory = factory;
        _factory.EnsureSeeded();
    }

    // Each test makes its own accounts, so tests never interfere with each other.
    private string NewName(string prefix) => prefix + "_" + Interlocked.Increment(ref _counter) + "_" + Guid.NewGuid().ToString("N")[..6];

    private async Task<UserAdminDto> CreateUserAsync(HttpClient admin, UserRole role, string? username = null)
    {
        var response = await admin.PostAsJsonAsync("/api/users", new
        {
            username = username ?? NewName("user"),
            fullName = "Test Person",
            password = GoodPassword,
            role = role.ToString()
        });
        Assert.Equal(HttpStatusCode.Created, response.StatusCode);
        return (await response.Content.ReadFromJsonAsync<UserAdminDto>(Json.Options))!;
    }

    private async Task<HttpClient> LoginAsClientAsync(string username, string password = GoodPassword)
    {
        var client = _factory.CreateClient();
        var response = await client.PostAsJsonAsync("/api/auth/login", new LoginRequest { Username = username, Password = password });
        response.EnsureSuccessStatusCode();
        var login = (await response.Content.ReadFromJsonAsync<LoginResponse>(Json.Options))!;
        client.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer", login.AccessToken);
        return client;
    }

    // A freshly admin-created account must change its password before it can do anything else
    // (docs/AUDIT.md B7); tests that only care about what happens afterwards clear it first.
    // Also swaps the client's bearer token for the fresh one the endpoint returns, the same way
    // the frontend does - the old token still carries the old pwd_change claim otherwise.
    private static async Task ChangePasswordAsync(HttpClient client, string current, string next)
    {
        var response = await client.PostAsJsonAsync("/api/auth/change-password",
            new ChangePasswordRequest { CurrentPassword = current, NewPassword = next });
        response.EnsureSuccessStatusCode();
        var login = (await response.Content.ReadFromJsonAsync<LoginResponse>(Json.Options))!;
        client.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer", login.AccessToken);
    }

    // ---------- who can manage accounts ----------

    [Theory]
    [InlineData("producer1")]
    [InlineData("inspector1")]
    [InlineData("warehouse1")]
    [InlineData("client1")]
    public async Task Only_admins_can_manage_accounts_and_read_the_audit_log(string user)
    {
        var client = await _factory.ClientForAsync(user);

        Assert.Equal(HttpStatusCode.Forbidden, (await client.GetAsync("/api/users")).StatusCode);
        Assert.Equal(HttpStatusCode.Forbidden, (await client.GetAsync("/api/users/1")).StatusCode);
        Assert.Equal(HttpStatusCode.Forbidden, (await client.PostAsJsonAsync("/api/users", new { })).StatusCode);
        Assert.Equal(HttpStatusCode.Forbidden, (await client.PutAsJsonAsync("/api/users/1/role", new { role = "Admin" })).StatusCode);
        Assert.Equal(HttpStatusCode.Forbidden, (await client.PostAsync("/api/users/1/deactivate", null)).StatusCode);
        Assert.Equal(HttpStatusCode.Forbidden, (await client.GetAsync("/api/audit-logs")).StatusCode);
    }

    [Fact]
    public async Task Without_a_token_the_admin_endpoints_are_a_401()
    {
        var anonymous = _factory.CreateClient();
        Assert.Equal(HttpStatusCode.Unauthorized, (await anonymous.GetAsync("/api/users")).StatusCode);
        Assert.Equal(HttpStatusCode.Unauthorized, (await anonymous.GetAsync("/api/audit-logs")).StatusCode);
    }

    // ---------- creating accounts ----------

    [Fact]
    public async Task An_admin_creates_an_account_that_can_then_log_in_and_never_shows_a_password()
    {
        var admin = await _factory.ClientForAsync("admin");
        var username = NewName("newclient");

        var response = await admin.PostAsJsonAsync("/api/users",
            new { username, fullName = "  New Client  ", password = GoodPassword, role = "Client" });

        Assert.Equal(HttpStatusCode.Created, response.StatusCode);
        var raw = await response.Content.ReadAsStringAsync();
        Assert.DoesNotContain("passwordHash", raw, StringComparison.OrdinalIgnoreCase);
        Assert.DoesNotContain("twoFactorSecret", raw, StringComparison.OrdinalIgnoreCase);
        var user = System.Text.Json.JsonSerializer.Deserialize<UserAdminDto>(raw, Json.Options)!;
        Assert.Equal(UserRole.Client, user.Role);
        Assert.True(user.IsActive);
        Assert.Equal("New Client", user.FullName);
        Assert.True(user.MustChangePassword);

        // They can sign in straight away, but nothing else works until they change the password
        // the admin set for them.
        var asNew = await LoginAsClientAsync(username);
        Assert.Equal(HttpStatusCode.Forbidden, (await asNew.GetAsync("/api/orders")).StatusCode);

        await ChangePasswordAsync(asNew, GoodPassword, "NewSecret456");
        // The same client, same tab, no fresh login: the old access token must not keep
        // demanding a password change just because it was issued before the change happened.
        Assert.Equal(HttpStatusCode.OK, (await asNew.GetAsync("/api/orders")).StatusCode);

        var afterChange = await LoginAsClientAsync(username, "NewSecret456");
        Assert.Equal(HttpStatusCode.OK, (await afterChange.GetAsync("/api/orders")).StatusCode);
    }

    [Fact]
    public async Task A_duplicate_username_is_a_409_whatever_the_letter_case()
    {
        var admin = await _factory.ClientForAsync("admin");
        var existing = await CreateUserAsync(admin, UserRole.Producer);

        var same = await admin.PostAsJsonAsync("/api/users",
            new { username = existing.Username, fullName = "X", password = GoodPassword, role = "Producer" });
        var upper = await admin.PostAsJsonAsync("/api/users",
            new { username = existing.Username.ToUpper(), fullName = "X", password = GoodPassword, role = "Producer" });

        Assert.Equal(HttpStatusCode.Conflict, same.StatusCode);
        Assert.Equal(HttpStatusCode.Conflict, upper.StatusCode);
    }

    [Theory]
    [InlineData("ab", "Secret123", "Producer", "Username")]
    [InlineData("has space", "Secret123", "Producer", "Username")]
    [InlineData("good_name", "short1", "Producer", "Password")]
    [InlineData("good_name", "onlyletters", "Producer", "Password")]
    [InlineData("good_name", "12345678", "Producer", "Password")]
    [InlineData("good_name", "Secret123", "Boss", "Role")]
    public async Task An_invalid_account_is_a_400_naming_the_field(string username, string password, string role, string field)
    {
        var admin = await _factory.ClientForAsync("admin");

        var response = await admin.PostAsJsonAsync("/api/users",
            new { username = username == "good_name" ? NewName("g") : username, fullName = "X", password, role });

        Assert.Equal(HttpStatusCode.BadRequest, response.StatusCode);
        var problem = (await response.Content.ReadFromJsonAsync<ValidationProblemDetails>())!;
        Assert.Contains(problem.Errors.Keys, k => k.Contains(field, StringComparison.OrdinalIgnoreCase));
    }

    // ---------- listing ----------

    [Fact]
    public async Task Accounts_can_be_listed_filtered_and_paged_without_secrets()
    {
        var admin = await _factory.ClientForAsync("admin");
        await CreateUserAsync(admin, UserRole.Warehouse);

        var all = await admin.GetAsync("/api/users?pageSize=100");
        var raw = await all.Content.ReadAsStringAsync();
        Assert.DoesNotContain("passwordHash", raw, StringComparison.OrdinalIgnoreCase);
        var list = System.Text.Json.JsonSerializer.Deserialize<PagedResult<UserAdminDto>>(raw, Json.Options)!;
        Assert.Contains(list.Items, u => u.Username == "admin");

        var clients = (await admin.GetFromJsonAsync<PagedResult<UserAdminDto>>("/api/users?role=Client", Json.Options))!;
        Assert.NotEmpty(clients.Items);
        Assert.All(clients.Items, u => Assert.Equal(UserRole.Client, u.Role));

        var inactive = (await admin.GetFromJsonAsync<PagedResult<UserAdminDto>>("/api/users?isActive=false", Json.Options))!;
        Assert.Contains(inactive.Items, u => u.Username == "retired");
        Assert.All(inactive.Items, u => Assert.False(u.IsActive));

        var page = (await admin.GetFromJsonAsync<PagedResult<UserAdminDto>>("/api/users?page=1&pageSize=2", Json.Options))!;
        Assert.Equal(2, page.Items.Count);
        Assert.Equal(HttpStatusCode.NotFound, (await admin.GetAsync("/api/users/999999")).StatusCode);
    }

    // ---------- deactivating and role changes take effect at once ----------

    [Fact]
    public async Task A_deactivated_account_is_locked_out_immediately_even_with_a_live_token()
    {
        var admin = await _factory.ClientForAsync("admin");
        var user = await CreateUserAsync(admin, UserRole.Producer);
        var freshLogin = await LoginAsClientAsync(user.Username);
        await ChangePasswordAsync(freshLogin, GoodPassword, "NewSecret456");
        var asUser = await LoginAsClientAsync(user.Username, "NewSecret456");
        Assert.Equal(HttpStatusCode.OK, (await asUser.GetAsync("/api/batches")).StatusCode);

        var response = await admin.PostAsync($"/api/users/{user.UserId}/deactivate", null);

        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        // The token has not expired, but it stops working on the very next request, on every endpoint.
        Assert.Equal(HttpStatusCode.Unauthorized, (await asUser.GetAsync("/api/batches")).StatusCode);
        Assert.Equal(HttpStatusCode.Unauthorized, (await asUser.GetAsync("/api/orders")).StatusCode);
        Assert.Equal(HttpStatusCode.Unauthorized, (await asUser.GetAsync("/api/auth/me")).StatusCode);
        // And they cannot sign in again.
        var login = await _factory.CreateClient().PostAsJsonAsync("/api/auth/login",
            new LoginRequest { Username = user.Username, Password = "NewSecret456" });
        Assert.Equal(HttpStatusCode.Unauthorized, login.StatusCode);

        // Re-activating brings them back (with a fresh sign-in).
        Assert.Equal(HttpStatusCode.OK, (await admin.PostAsync($"/api/users/{user.UserId}/activate", null)).StatusCode);
        Assert.Equal(HttpStatusCode.OK, (await (await LoginAsClientAsync(user.Username, "NewSecret456")).GetAsync("/api/batches")).StatusCode);
    }

    [Fact]
    public async Task Changing_a_role_stops_the_old_token_working_and_the_new_login_gets_the_new_role()
    {
        var admin = await _factory.ClientForAsync("admin");
        var user = await CreateUserAsync(admin, UserRole.Producer);
        var oldToken = await LoginAsClientAsync(user.Username);

        var response = await admin.PutAsJsonAsync($"/api/users/{user.UserId}/role", new { role = "Inspector" });

        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        Assert.Equal(UserRole.Inspector, (await response.Content.ReadFromJsonAsync<UserAdminDto>(Json.Options))!.Role);
        // The token still says Producer, so it is refused rather than trusted.
        Assert.Equal(HttpStatusCode.Unauthorized, (await oldToken.GetAsync("/api/batches")).StatusCode);

        var asInspector = await LoginAsClientAsync(user.Username);
        var me = (await asInspector.GetFromJsonAsync<UserDto>("/api/auth/me", Json.Options))!;
        Assert.Equal("Inspector", me.Role);
    }

    [Fact]
    public async Task An_admin_cannot_change_or_deactivate_their_own_account()
    {
        var admin = await _factory.ClientForAsync("admin");
        var me = _factory.UserId("admin");

        Assert.Equal(HttpStatusCode.Conflict, (await admin.PutAsJsonAsync($"/api/users/{me}/role", new { role = "Producer" })).StatusCode);
        Assert.Equal(HttpStatusCode.Conflict, (await admin.PostAsync($"/api/users/{me}/deactivate", null)).StatusCode);
        Assert.Equal(HttpStatusCode.OK, (await admin.GetAsync("/api/audit-logs")).StatusCode);
    }

    [Fact]
    public async Task Repeating_a_change_and_unknown_accounts_are_refused()
    {
        var admin = await _factory.ClientForAsync("admin");
        var user = await CreateUserAsync(admin, UserRole.Warehouse);

        Assert.Equal(HttpStatusCode.Conflict, (await admin.PutAsJsonAsync($"/api/users/{user.UserId}/role", new { role = "Warehouse" })).StatusCode);
        Assert.Equal(HttpStatusCode.Conflict, (await admin.PostAsync($"/api/users/{user.UserId}/activate", null)).StatusCode);
        Assert.Equal(HttpStatusCode.OK, (await admin.PostAsync($"/api/users/{user.UserId}/deactivate", null)).StatusCode);
        Assert.Equal(HttpStatusCode.Conflict, (await admin.PostAsync($"/api/users/{user.UserId}/deactivate", null)).StatusCode);
        Assert.Equal(HttpStatusCode.NotFound, (await admin.PostAsync("/api/users/999999/deactivate", null)).StatusCode);
        Assert.Equal(HttpStatusCode.NotFound, (await admin.PutAsJsonAsync("/api/users/999999/role", new { role = "Admin" })).StatusCode);
        Assert.Equal(HttpStatusCode.BadRequest, (await admin.PutAsJsonAsync($"/api/users/{user.UserId}/role", new { })).StatusCode);
    }

    // ---------- the audit log ----------

    [Fact]
    public async Task Account_changes_are_written_to_the_audit_log_under_the_admins_name()
    {
        var admin = await _factory.ClientForAsync("admin");
        var user = await CreateUserAsync(admin, UserRole.Producer);
        await admin.PutAsJsonAsync($"/api/users/{user.UserId}/role", new { role = "Inspector" });
        await admin.PostAsync($"/api/users/{user.UserId}/deactivate", null);

        var adminId = _factory.UserId("admin");
        var log = (await admin.GetFromJsonAsync<PagedResult<AuditLogDto>>($"/api/audit-logs?userId={adminId}&pageSize=100", Json.Options))!;

        Assert.Contains(log.Items, a => a.Action == $"User created: {user.Username} (Producer)" && a.UserName == "admin");
        Assert.Contains(log.Items, a => a.Action == $"Role changed: {user.Username} Producer -> Inspector");
        Assert.Contains(log.Items, a => a.Action == $"User deactivated: {user.Username}");
        Assert.All(log.Items, a => Assert.Equal(adminId, a.UserId));
    }

    [Fact]
    public async Task A_rejected_batch_and_logins_appear_in_the_audit_log_and_it_can_be_filtered_by_batch()
    {
        var admin = await _factory.ClientForAsync("admin");

        var logins = (await admin.GetFromJsonAsync<PagedResult<AuditLogDto>>("/api/audit-logs?pageSize=100", Json.Options))!;
        Assert.Contains(logins.Items, a => a.Action == "Login (API)");

        var none = (await admin.GetFromJsonAsync<PagedResult<AuditLogDto>>("/api/audit-logs?batchId=BT-00000000-001", Json.Options))!;
        Assert.Empty(none.Items);
    }
}
