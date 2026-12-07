using System.Text.Json.Serialization;
using System.Threading.RateLimiting;
using Microsoft.AspNetCore.Authentication.JwtBearer;
using Microsoft.AspNetCore.HttpOverrides;
using Microsoft.EntityFrameworkCore;
using Microsoft.IdentityModel.Tokens;
using Microsoft.OpenApi.Models;
using TraceLinq.Api.Json;
using TraceLinq.Api.Options;
using TraceLinq.Api.Services;
using TraceLinq.Data;

var builder = WebApplication.CreateBuilder(args);

builder.Services.AddControllers(o => o.Filters.Add<MustChangePasswordFilter>())
    // Enums travel as names ("Passed", "InStorage"), not numbers.
    .AddJsonOptions(o =>
    {
        o.JsonSerializerOptions.Converters.Add(new JsonStringEnumConverter());
        // Timestamps are UTC; always send them with the Z so a browser converts them correctly.
        o.JsonSerializerOptions.Converters.Add(new UtcDateTimeConverter());
    });
builder.Services.AddEndpointsApiExplorer();
builder.Services.AddSwaggerGen(o =>
{
    o.SwaggerDoc("v1", new OpenApiInfo
    {
        Title = "TraceLinq API",
        Version = "v1",
        Description = "Coffee export traceability: orders, batches and their lifecycle, accounts and the audit log. "
            + "Sign in with POST /api/auth/login, then send the access token as 'Authorization: Bearer <token>'. "
            + "Each refresh token (httpOnly cookie) works once. Enums are sent as names. "
            + "A fuller walkthrough is in docs/API.md."
    });

    var xml = Path.Combine(AppContext.BaseDirectory, "TraceLinq.Api.xml");
    if (File.Exists(xml)) o.IncludeXmlComments(xml);

    o.AddSecurityDefinition("Bearer", new OpenApiSecurityScheme
    {
        Type = SecuritySchemeType.Http,
        Scheme = "bearer",
        BearerFormat = "JWT",
        Description = "Paste the accessToken from POST /api/auth/login."
    });
    o.AddSecurityRequirement(new OpenApiSecurityRequirement
    {
        [new OpenApiSecurityScheme { Reference = new OpenApiReference { Type = ReferenceType.SecurityScheme, Id = "Bearer" } }] = Array.Empty<string>()
    });
});

builder.Services.AddDbContext<AppDbContext>(options =>
    options.UseSqlServer(builder.Configuration.GetConnectionString("DefaultConnection")));

// Keys the TOTP secret (User.TwoFactorSecret) is encrypted with before it is persisted.
builder.Services.AddDataProtection();
builder.Services.AddSingleton<ITwoFactorSecretProtector, TwoFactorSecretProtector>();
builder.Services.AddScoped<ITwoFactorService, TwoFactorService>();

// ---- JWT (RS256) ----
var jwtSection = builder.Configuration.GetSection(JwtOptions.SectionName);
var jwt = jwtSection.Get<JwtOptions>() ?? new JwtOptions();
builder.Services.Configure<JwtOptions>(jwtSection);

var signingKeys = SigningKeys.Create(jwt, builder.Environment.IsDevelopment());
builder.Services.AddSingleton(signingKeys);
builder.Services.AddScoped<ITokenService, TokenService>();
builder.Services.AddScoped<IAuthService, AuthService>();
builder.Services.AddScoped<IBatchService, BatchService>();
builder.Services.AddScoped<IOrderService, OrderService>();
builder.Services.AddScoped<IUserService, UserService>();
builder.Services.AddSingleton(TimeProvider.System);

// ---- Rate limiting (per client IP) ----
var rateLimit = builder.Configuration.GetSection(RateLimitOptions.SectionName).Get<RateLimitOptions>()
    ?? new RateLimitOptions();
builder.Services.AddRateLimiter(o =>
{
    o.RejectionStatusCode = StatusCodes.Status429TooManyRequests;
    o.OnRejected = (context, _) =>
    {
        if (context.Lease.TryGetMetadata(MetadataName.RetryAfter, out var retryAfter))
            context.HttpContext.Response.Headers.RetryAfter = ((int)retryAfter.TotalSeconds).ToString();
        return ValueTask.CompletedTask;
    };

    void AddPerIpPolicy(string name, int permits) =>
        o.AddPolicy(name, http => RateLimitPartition.GetFixedWindowLimiter(
            http.Connection.RemoteIpAddress?.ToString() ?? "unknown",
            _ => new FixedWindowRateLimiterOptions
            {
                PermitLimit = permits,
                Window = TimeSpan.FromSeconds(rateLimit.WindowSeconds),
                QueueLimit = 0
            }));

    AddPerIpPolicy(RateLimitPolicies.Login, rateLimit.LoginPermitLimit);
    AddPerIpPolicy(RateLimitPolicies.PublicTrace, rateLimit.TracePermitLimit);
    AddPerIpPolicy(RateLimitPolicies.Refresh, rateLimit.RefreshPermitLimit);
    AddPerIpPolicy(RateLimitPolicies.ChangePassword, rateLimit.ChangePasswordPermitLimit);
});

builder.Services.AddAuthentication(JwtBearerDefaults.AuthenticationScheme)
    .AddJwtBearer(o =>
    {
        // Keep claim names exactly as issued ("sub", "role") instead of remapping them.
        o.MapInboundClaims = false;
        o.TokenValidationParameters = new TokenValidationParameters
        {
            ValidateIssuer = true,
            ValidIssuer = jwt.Issuer,
            ValidateAudience = true,
            ValidAudience = jwt.Audience,
            ValidateLifetime = true,
            ValidateIssuerSigningKey = true,
            IssuerSigningKey = signingKeys.Key,
            ValidAlgorithms = new[] { SecurityAlgorithms.RsaSha256 },
            ClockSkew = TimeSpan.FromSeconds(30),
            NameClaimType = "sub",
            RoleClaimType = "role"
        };

        // A signed token is not enough: the account must still exist, be active and still have the
        // role the token says. This is what makes deactivating an account or changing its role
        // take effect on the next request instead of when the token expires.
        o.Events = new JwtBearerEvents
        {
            OnTokenValidated = async context =>
            {
                var sub = context.Principal?.FindFirst("sub")?.Value;
                var role = context.Principal?.FindFirst("role")?.Value;
                var db = context.HttpContext.RequestServices.GetRequiredService<AppDbContext>();

                var userId = int.TryParse(sub, out var id) ? id : 0;
                var current = await db.Users.AsNoTracking()
                    .Where(u => u.UserId == userId)
                    .Select(u => new { u.IsActive, u.Role })
                    .FirstOrDefaultAsync(context.HttpContext.RequestAborted);

                if (current is null || !current.IsActive || current.Role.ToString() != role)
                    context.Fail("The account is gone, deactivated, or its role changed.");
            }
        };
    });

builder.Services.AddAuthorization(o =>
{
    o.AddPolicy("AdminOnly", p => p.RequireRole("Admin"));
    o.AddPolicy("ProducerOnly", p => p.RequireRole("Producer"));
    o.AddPolicy("InspectorOnly", p => p.RequireRole("Inspector"));
    o.AddPolicy("WarehouseOnly", p => p.RequireRole("Warehouse"));
    o.AddPolicy("ProducerOrWarehouse", p => p.RequireRole("Producer", "Warehouse"));
    o.AddPolicy("WarehouseOrAdmin", p => p.RequireRole("Warehouse", "Admin"));
    o.AddPolicy("Staff", p => p.RequireRole("Admin", "Producer", "Inspector", "Warehouse"));
    o.AddPolicy("ClientOnly", p => p.RequireRole("Client"));
    o.AddPolicy("ClientOrAdmin", p => p.RequireRole("Client", "Admin"));
    // Producers need open orders to register batches against; Inspectors and Warehouse staff have no use for orders.
    o.AddPolicy("OrdersReaders", p => p.RequireRole("Client", "Producer", "Admin"));
});

// Allowed browser origins come from config (Cors:AllowedOrigins). No origins configured
// means no cross-origin access. Replaces the old AllowAnyOrigin policy.
var origins = builder.Configuration.GetSection("Cors:AllowedOrigins").Get<string[]>() ?? Array.Empty<string>();
builder.Services.AddCors(options =>
{
    options.AddPolicy("Frontend", policy =>
    {
        if (origins.Length > 0)
            policy.WithOrigins(origins).AllowAnyHeader().AllowAnyMethod().AllowCredentials();
    });
});

var app = builder.Build();

// Behind our own nginx (TLS terminates there, traffic to this container is plain HTTP on the
// docker network), so trust its X-Forwarded-* headers; otherwise UseHttpsRedirection below would
// see every request as http and redirect-loop. The docker network is internal and single-host,
// so trusting it entirely (rather than naming nginx's container IP) is fine here.
// Only a proxy on a private network may set them: anyone else could otherwise claim any client address
// and so dodge the per-address rate limits. ForwardedHeaders:TrustedNetworks (CIDR ranges) overrides the list.
var forwardedHeaders = new ForwardedHeadersOptions
{
    ForwardedHeaders = ForwardedHeaders.XForwardedFor | ForwardedHeaders.XForwardedProto,
    ForwardLimit = 1
};
forwardedHeaders.KnownIPNetworks.Clear();
forwardedHeaders.KnownProxies.Clear();
var trusted = app.Configuration.GetSection("ForwardedHeaders:TrustedNetworks").Get<string[]>()
    ?? new[] { "127.0.0.0/8", "::1/128", "10.0.0.0/8", "172.16.0.0/12", "192.168.0.0/16", "fc00::/7" };
foreach (var range in trusted)
{
    if (!System.Net.IPNetwork.TryParse(range, out var network))
        throw new InvalidOperationException("ForwardedHeaders:TrustedNetworks has an invalid range: '" + range + "'.");
    forwardedHeaders.KnownIPNetworks.Add(network);
}
app.UseForwardedHeaders(forwardedHeaders);

// Development only: create/upgrade the local database and add the sample users.
// Other environments apply migrations deliberately (see the CI migration script).
if (app.Environment.IsDevelopment())
{
    using var scope = app.Services.CreateScope();
    var db = scope.ServiceProvider.GetRequiredService<AppDbContext>();
    db.Database.Migrate();
    // Seed:Password lets a demo that is reachable from the internet use its own password instead of the well-known one.
    TraceLinq.Data.Seeding.DbSeeder.Seed(db, app.Configuration["Seed:Password"]);
}

if (app.Environment.IsDevelopment())
{
    app.UseSwagger();
    app.UseSwaggerUI();
}
else
{
    app.UseHsts();
}

app.UseHttpsRedirection();
app.UseRouting();
app.UseCors("Frontend");
app.UseRateLimiter();
app.UseAuthentication();
app.UseAuthorization();
app.MapControllers();

app.Run();

// Lets integration tests reference the entry point.
public partial class Program { }
