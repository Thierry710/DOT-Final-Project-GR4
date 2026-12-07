using System.Net.Http.Headers;
using System.Net.Http.Json;
using System.Security.Cryptography;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.DependencyInjection.Extensions;
using TraceLinq.Api.DTOs;
using TraceLinq.Data;
using TraceLinq.Data.Models;
using TraceLinq.Data.Security;

namespace TraceLinq.Tests;

/// <summary>
/// Runs the real API in memory with an in-memory database and its own signing key.
/// Test classes that use it share one xUnit collection so they never run at the same time:
/// the key and limits are passed through environment variables, which are process-wide.
/// </summary>
public class ApiFactory : WebApplicationFactory<Program>
{
    public const string Password = "Pass@123";

    public RSA Rsa { get; } = RSA.Create(2048);
    public int LoginLimit { get; init; } = 10_000;
    public int TraceLimit { get; init; } = 10_000;
    public int ChangePasswordLimit { get; init; } = 10_000;

    private readonly string _dbName = Guid.NewGuid().ToString();
    private bool _seeded;

    /// <summary>The id of the one order every test batch is registered against.</summary>
    public int OrderId { get; private set; }

    protected override void ConfigureWebHost(IWebHostBuilder builder)
    {
        builder.UseEnvironment("Testing");

        // Program.cs reads these while it builds, before test configuration would apply.
        Environment.SetEnvironmentVariable("Jwt__PrivateKeyPem", Rsa.ExportPkcs8PrivateKeyPem());
        Environment.SetEnvironmentVariable("RateLimit__LoginPermitLimit", LoginLimit.ToString());
        Environment.SetEnvironmentVariable("RateLimit__TracePermitLimit", TraceLimit.ToString());
        Environment.SetEnvironmentVariable("RateLimit__ChangePasswordPermitLimit", ChangePasswordLimit.ToString());

        builder.ConfigureServices(services =>
        {
            services.RemoveAll<DbContextOptions<AppDbContext>>();
            // EF 9+ also registers the provider setup as IDbContextOptionsConfiguration<AppDbContext>.
            foreach (var d in services.Where(d => d.ServiceType.IsGenericType
                         && d.ServiceType.Name.StartsWith("IDbContextOptionsConfiguration")
                         && d.ServiceType.GenericTypeArguments[0] == typeof(AppDbContext)).ToList())
                services.Remove(d);
            services.AddDbContext<AppDbContext>(o => o.UseInMemoryDatabase(_dbName));
        });
    }

    /// <summary>Adds one user per role (and a second producer) plus a storage location, once.</summary>
    public void EnsureSeeded()
    {
        if (_seeded) return;
        _ = Server; // builds the host

        using var scope = Services.CreateScope();
        var db = scope.ServiceProvider.GetRequiredService<AppDbContext>();
        var hash = PasswordHasher.Hash(Password);

        db.Users.AddRange(
            new User { Username = "admin", FullName = "Test Admin", PasswordHash = hash, Role = UserRole.Admin },
            new User { Username = "producer1", FullName = "Pat Producer", PasswordHash = hash, Role = UserRole.Producer },
            new User { Username = "producer2", FullName = "Other Producer", PasswordHash = hash, Role = UserRole.Producer },
            new User { Username = "inspector1", FullName = "Ines Inspector", PasswordHash = hash, Role = UserRole.Inspector },
            new User { Username = "warehouse1", FullName = "Will Warehouse", PasswordHash = hash, Role = UserRole.Warehouse },
            new User { Username = "client1", FullName = "Cleo Client", PasswordHash = hash, Role = UserRole.Client },
            new User { Username = "client2", FullName = "Carl Client", PasswordHash = hash, Role = UserRole.Client },
            new User { Username = "retired", FullName = "Gone Away", PasswordHash = hash, Role = UserRole.Producer, IsActive = false });
        db.Locations.Add(new Location { LocationName = "Cold Room A" });
        db.SaveChanges();

        var order = new Order
        {
            ClientId = db.Users.Single(u => u.Username == "client1").UserId,
            Variety = CoffeeVariety.Arabica,
            Quantity = 5000,
            Unit = "kg",
            RequestedDate = new DateOnly(2027, 1, 31)
        };
        db.Orders.Add(order);
        db.SaveChanges();
        OrderId = order.OrderId;
        _seeded = true;
    }

    /// <summary>A client already signed in as the given user.</summary>
    public async Task<HttpClient> ClientForAsync(string username)
    {
        EnsureSeeded();
        var client = CreateClient();
        var response = await client.PostAsJsonAsync("/api/auth/login",
            new LoginRequest { Username = username, Password = Password });
        response.EnsureSuccessStatusCode();
        var login = (await response.Content.ReadFromJsonAsync<LoginResponse>(Json.Options))!;
        client.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer", login.AccessToken);
        return client;
    }

    public void Deactivate(string username)
    {
        using var scope = Services.CreateScope();
        var db = scope.ServiceProvider.GetRequiredService<AppDbContext>();
        db.Users.Single(u => u.Username == username).IsActive = false;
        db.SaveChanges();
    }

    /// <summary>Runs a read or write against the test database.</summary>
    public T WithDb<T>(Func<AppDbContext, T> action)
    {
        using var scope = Services.CreateScope();
        var db = scope.ServiceProvider.GetRequiredService<AppDbContext>();
        return action(db);
    }

    public int UserId(string username)
    {
        using var scope = Services.CreateScope();
        return scope.ServiceProvider.GetRequiredService<AppDbContext>()
            .Users.Single(u => u.Username == username).UserId;
    }
}

public static class Json
{
    public static readonly System.Text.Json.JsonSerializerOptions Options = new(System.Text.Json.JsonSerializerDefaults.Web)
    {
        Converters = { new System.Text.Json.Serialization.JsonStringEnumConverter() }
    };
}

[CollectionDefinition("api")]
public class ApiCollection { }
