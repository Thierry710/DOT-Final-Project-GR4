# DOT-Final-Project-GR4 (TraceLinq)

Supply chain traceability backend: an ASP.NET Core Web API (`TraceLinq.Api`) using the EF Core data library (`TraceLinq.Data`). The previous Razor Pages UI was removed; a separate frontend will consume this API.

## Setup
1. Install the .NET 10 SDK and SQL Server (LocalDB is fine).
2. If your SQL Server is not `(localdb)\MSSQLLocalDB`, change `ConnectionStrings:DefaultConnection` in `TraceLinq.Api/appsettings.json` (or set the `ConnectionStrings__DefaultConnection` environment variable).
3. `dotnet tool restore`
4. `dotnet run --project TraceLinq.Api --launch-profile https` - in Development the database is created automatically and sample users are added. Swagger UI is at `/swagger`.

## Sample logins (password for all: Pass@123, Development only)
admin (Admin), producer1 (Producer), inspector1 (Inspector), warehouse1 (Warehouse)

## Auth
`POST /api/auth/login` returns an RS256 JWT access token (15 minutes). Send it as `Authorization: Bearer <token>`. `GET /api/auth/me` returns the current user. Claims: `sub` (user id) and `role`.

The signing key comes from `Jwt:PrivateKeyPem` (user-secrets or the `Jwt__PrivateKeyPem` environment variable, never a committed file). In Development a temporary key is generated at startup, so tokens stop working after a restart. Outside Development the API will not start without a key.

## Endpoints
Full details and example bodies are in Swagger (`/swagger`).

| Method and path | Who | What |
|---|---|---|
| `POST /api/auth/login` | anyone (rate limited) | Get an access token |
| `GET /api/auth/me` | signed in | Current user |
| `GET /api/batches` | signed in | List batches, paged (`page`, `pageSize` max 100, `status`). Producers only see their own |
| `GET /api/batches/{id}` | signed in | One batch with inspection and storage history (a producer gets 404 for someone else's) |
| `POST /api/batches` | Producer | Register a batch |
| `POST /api/batches/{id}/inspection` | Inspector | Pass or fail (`remarks` required on fail) |
| `POST /api/batches/{id}/receive` | Warehouse | Receive a passed batch into a location |
| `POST /api/batches/{id}/dispatch` | Warehouse | Dispatch a batch that is in storage |
| `GET /api/locations` | signed in | Storage locations |
| `GET /api/trace/{batchId}` | anyone (rate limited) | Public QR lookup, with no staff names or remarks |

Errors use the standard problem format: 400 (field errors), 401, 403 (wrong role), 404, 409 (the batch is in the wrong state), 429 (too many requests).

## Rate limiting
Per client IP, fixed window. Defaults: 5 logins and 30 public trace lookups per 60 seconds. Change them with `RateLimit:LoginPermitLimit`, `RateLimit:TracePermitLimit` and `RateLimit:WindowSeconds`. Behind a reverse proxy the proxy's address would be seen unless forwarded headers are configured.

## Tests
`dotnet test TraceLinq.sln`. Unit tests cover the batch rules and every status transition. Integration tests start the real API in memory (in-memory database) and cover login, expired and forged tokens, wrong roles, producer scoping, the full batch lifecycle and rate limiting.

Allowed browser origins are listed in `Cors:AllowedOrigins`. With none configured, cross-origin requests are refused.

## Database changes
Edit the models in `TraceLinq.Data`, then:
`dotnet ef migrations add <Name> --project TraceLinq.Data --startup-project TraceLinq.Api`
Migrations are applied automatically in Development only. Tell the group before renaming tables or columns.

## CI
`.github/workflows/ci.yml` builds, tests, checks formatting, scans for vulnerable packages and generates the migration script on every pull request.
