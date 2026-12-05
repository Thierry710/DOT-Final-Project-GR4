using Microsoft.Extensions.DependencyInjection;
using Microsoft.OpenApi;
using Microsoft.OpenApi.Extensions;
using System.Runtime.CompilerServices;
using Swashbuckle.AspNetCore.Swagger;

namespace TraceLinq.Tests;

/// <summary>
/// Keeps <c>docs/openapi.json</c> (the file frontend developers import into a Swagger viewer, Postman or
/// Insomnia) identical to what the code produces. After changing an endpoint, DTO or XML comment, regenerate it:
/// <c>UPDATE_OPENAPI=1 dotnet test --filter OpenApiTests</c> (PowerShell: <c>$env:UPDATE_OPENAPI=1</c>).
/// </summary>
[Collection("api")]
public class OpenApiTests : IClassFixture<ApiFactory>
{
    private readonly ApiFactory _factory;

    public OpenApiTests(ApiFactory factory)
    {
        _factory = factory;
        _factory.EnsureSeeded(); // builds the host
    }

    private static string RepoFile(string relative, [CallerFilePath] string thisFile = "")
    {
        // Start from this source file, so it works wherever the build output goes.
        var dir = new DirectoryInfo(Path.GetDirectoryName(thisFile)!);
        while (dir != null && !File.Exists(Path.Combine(dir.FullName, "TraceLinq.sln")))
            dir = dir.Parent;
        Assert.NotNull(dir);
        return Path.Combine(dir!.FullName, relative);
    }

    private string Generate()
    {
        var provider = _factory.Services.GetRequiredService<ISwaggerProvider>();
        var document = provider.GetSwagger("v1");
        return Normalize(document.SerializeAsJson(OpenApiSpecVersion.OpenApi3_0));
    }

    // Line endings differ between Windows checkouts and CI, so compare with plain \n and one final newline.
    private static string Normalize(string text) => text.Replace("\r\n", "\n").TrimEnd() + "\n";

    [Fact]
    public void The_generated_document_describes_the_api_with_its_comments_and_login_scheme()
    {
        var json = Generate();

        // The XML comments were picked up (otherwise the file would be missing every description).
        Assert.Contains("Registers a new batch with status Harvested", json);
        // The main routes are there.
        foreach (var path in new[]
        {
            "/api/auth/login", "/api/auth/refresh", "/api/orders", "/api/batches", "/api/batches/{id}/deliver",
            "/api/users", "/api/audit-logs", "/api/trace/{batchId}"
        })
            Assert.Contains($"\"{path}\"", json);
        // Clients are told how to authenticate.
        Assert.Contains("\"bearer\"", json);
        // Nothing sensitive is described by accident.
        Assert.DoesNotContain("passwordHash", json, StringComparison.OrdinalIgnoreCase);
        Assert.DoesNotContain("twoFactorSecret", json, StringComparison.OrdinalIgnoreCase);
    }

    [Fact]
    public void The_committed_openapi_file_matches_the_code()
    {
        var generated = Generate();
        var path = RepoFile(Path.Combine("docs", "openapi.json"));

        if (Environment.GetEnvironmentVariable("UPDATE_OPENAPI") == "1")
        {
            File.WriteAllText(path, generated, new System.Text.UTF8Encoding(false));
            return;
        }

        Assert.True(File.Exists(path),
            "docs/openapi.json is missing. Create it with: UPDATE_OPENAPI=1 dotnet test --filter OpenApiTests");
        var committed = Normalize(File.ReadAllText(path));
        Assert.True(committed == generated,
            "docs/openapi.json is out of date with the API code. Regenerate and commit it: " +
            "UPDATE_OPENAPI=1 dotnet test --filter OpenApiTests");
    }
}
