# DOT-Final-Project-GR4 (TraceLinq)

Coffee export traceability backend: an ASP.NET Core Web API (`TraceLinq.Api`) using the EF Core data library (`TraceLinq.Data`). A client places an order, producers harvest batches against it, and each batch moves through a fixed lifecycle until the client confirms delivery. The previous Razor Pages UI was removed; a separate frontend will consume this API. The data model is described in `docs/DATA-MODEL.md`.

The web frontend lives in `frontend/` (see `frontend/README.md`).

## Setup
1. Install the .NET 10 SDK and SQL Server (LocalDB is fine).
2. Set your connection string once. It is never committed:
   `dotnet user-secrets set "ConnectionStrings:DefaultConnection" "Server=(localdb)\MSSQLLocalDB;Database=SupplyChainDB;Trusted_Connection=True;TrustServerCertificate=True;" --project TraceLinq.Api`
   (Deployed environments use the `ConnectionStrings__DefaultConnection` environment variable.)
3. `dotnet tool restore`
4. `dotnet run --project TraceLinq.Api --launch-profile http` - in Development the database is created and migrated automatically and sample data is added. Swagger UI is at `http://localhost:5295/swagger`.

## Sample logins (password for all: Pass@123, Development only)

admin (Admin), producer1 (Producer), inspector1 (Inspector), warehouse1 (Warehouse), client1 (Client). `admin` must change its password on first login, same as any admin-created account; the other four skip that and have 2FA off. See `docs/USER-GUIDE.md` for how that works for real accounts.


## Auth
- `POST /api/auth/login` returns an RS256 JWT access token (15 minutes). Send it as `Authorization: Bearer <token>`. Claims: `sub` (user id), `role`, and `pwd_change` (`"1"` only when the account must change its password before anything else). If the account has two-factor on, this returns a `mfaToken` ticket instead of real tokens — redeem it with `POST /api/auth/login/2fa` and the 6-digit code.
- Login also sets a **refresh token** in an `httpOnly`, `SameSite=Strict` cookie (`refresh_token`, path `/api/auth`, 7 days). `POST /api/auth/refresh` swaps it for a new access token and a new cookie; each refresh token works once. Presenting an already-used one is treated as theft and ends every session of that account. `POST /api/auth/logout` revokes it. A browser frontend on another origin must send requests with credentials, and its origin must be in `Cors:AllowedOrigins`.
- **Lockout:** 5 wrong passwords in a row lock the account for 15 minutes (a locked account refuses even the right password, with the same 401). An admin can lift it early with `POST /api/users/{id}/unlock`.
- **Forced password change:** an account created by an admin, or whose password an admin reset, must change its password (`POST /api/auth/change-password`) before using anything else — every other endpoint returns 403 until it does. See `docs/USER-GUIDE.md`.
- **Two-factor authentication:** each user turns it on/off for themselves (`POST /api/auth/2fa/setup`, `/enable`, `/disable`) — not something an admin does to another account yet. Full walkthrough in `docs/USER-GUIDE.md`.
- **Every request** re-checks that the account still exists, is active and still has the role in the token. Deactivating an account or changing its role takes effect on the next request, not when the token expires.

The signing key comes from `Jwt:PrivateKeyPem` (user-secrets or the `Jwt__PrivateKeyPem` environment variable, never a committed file). In Development a temporary key is generated at startup, so tokens stop working after a restart. Outside Development the API will not start without a key.

## Batch lifecycle
`Harvested -> Processed -> InTransit -> Received -> Sorting -> Passed -> Packed -> Stored -> Exported -> Delivered`, or `Sorting -> Failed` (final). Every step is checked server-side against `BatchWorkflow` and writes a `StageEvent`. A batch cannot go in transit unless its moisture is within `BatchRules.MinMoisturePercent` to `MaxMoisturePercent` (9.0 to 12.5%).

An order is `Open` until its first batch is registered, then `Fulfilling`, then `Completed` once every batch that did not fail is delivered. A client can cancel an order only while it is `Open`.

## Endpoints
Full details and example bodies are in Swagger (`/swagger`). Staff means Admin, Producer, Inspector or Warehouse; a Client token gets 403 on the staff endpoints.

| Method and path | Who | What |
|---|---|---|
| `POST /api/auth/login` | anyone (rate limited) | Get an access token and refresh cookie, or a 2FA ticket |
| `POST /api/auth/login/2fa` | anyone with a ticket (rate limited) | Redeem the ticket + code for real tokens |
| `POST /api/auth/refresh` | refresh cookie (rate limited) | New access token, new cookie |
| `POST /api/auth/logout` | anyone | Revoke the refresh token |
| `GET /api/auth/me` | signed in | Current user |
| `POST /api/auth/change-password` | signed in | Change password; clears the forced-change flag |
| `POST /api/auth/2fa/setup`, `/enable`, `/disable` | signed in | Turn two-factor on or off for your own account |
| `GET /api/batches` | staff | List batches, paged (`page`, `pageSize` max 100, `status`). Producers only see their own |
| `GET /api/batches/{id}` | staff | One batch with processing, inspection, storage and timeline (a producer gets 404 for someone else's) |
| `POST /api/batches` | Producer | Register a batch against an existing order (`orderId` required) |
| `POST /api/batches/{id}/processing` | Producer (owner) | Record processing: Harvested to Processed |
| `POST /api/batches/{id}/transit` | Producer (owner) or Warehouse | Processed to InTransit (refused if moisture is out of range) |
| `POST /api/batches/{id}/receive` | Warehouse | InTransit to Received |
| `POST /api/batches/{id}/sorting` | Inspector | Received to Sorting |
| `POST /api/batches/{id}/inspection` | Inspector | Sorting to Passed or Failed (`remarks` required on fail, optional `grade`) |
| `POST /api/batches/{id}/pack` | Warehouse | Passed to Packed |
| `POST /api/batches/{id}/store` | Warehouse | Packed to Stored, in a location |
| `POST /api/batches/{id}/export` | Warehouse or Admin | Stored to Exported |
| `POST /api/batches/{id}/deliver` | Warehouse or Admin | Exported to Delivered (a client can confirm the same step through the orders endpoint) |
| `GET /api/locations` | staff | Storage locations |
| `GET /api/orders` | signed in | List orders, paged (`status`). Clients only see their own |
| `GET /api/orders/{id}` | signed in | An order with each batch's progress and timeline (a client gets 404 for someone else's) |
| `POST /api/orders` | Client | Place an order |
| `POST /api/orders/{id}/cancel` | Client (owner) or Admin | Cancel an Open order |
| `POST /api/orders/{id}/batches/{batchId}/delivery` | Client (owner) or Admin | Exported to Delivered |
| `GET /api/users`, `GET /api/users/{id}` | Admin | List or read accounts (`role`, `isActive`, paged) |
| `POST /api/users` | Admin | Create an account, including Client accounts |
| `PUT /api/users/{id}/role` | Admin | Change a role (not your own) |
| `POST /api/users/{id}/deactivate`, `/activate` | Admin | Switch an account off or on (not your own) |
| `POST /api/users/{id}/reset-password` | Admin | New random temporary password, returned once; forces a password change on next login |
| `POST /api/users/{id}/unlock` | Admin | Clear a lockout |
| `GET /api/audit-logs` | Admin | Security and admin trail (`userId`, `batchId`, paged) |
| `GET /api/trace/{batchId}` | anyone (rate limited) | Public QR lookup: stages and times only, no staff names, remarks or notes |

What a client sees of a batch (`/api/orders/...`) is deliberately smaller than the staff view: no inspector remarks, no staff names, no storage details.

Errors use the standard problem format: 400 (field errors), 401, 403 (wrong role), 404, 409 (wrong state), 429 (too many requests).

## Rate limiting
Per client IP, fixed window. Defaults per 60 seconds: 5 logins, 20 token refreshes and 30 public trace lookups. Change them with `RateLimit:LoginPermitLimit`, `RateLimit:RefreshPermitLimit`, `RateLimit:TracePermitLimit` and `RateLimit:WindowSeconds`. Behind a reverse proxy the proxy's address would be seen unless forwarded headers are configured.

## API file for frontend developers
`docs/openapi.json` is the whole API in OpenAPI format. Open it without running anything: go to https://editor.swagger.io, then File > Import file; or import it into Postman or Insomnia. A test fails if it drifts from the code. After changing an endpoint, DTO or XML comment, regenerate it with `UPDATE_OPENAPI=1 dotnet test --filter OpenApiTests` (PowerShell: `$env:UPDATE_OPENAPI=1` first) and commit the result.

## Tests
`dotnet test TraceLinq.sln`. Unit tests cover the batch and order rules, every status transition, lockout and refresh tokens (with a controllable clock). Integration tests start the real API in memory (in-memory database) and cover login, expired and forged tokens, wrong roles, producer and client scoping, the full batch lifecycle through delivery, account management and rate limiting. The in-memory database does not enforce unique indexes, so the real-database behavior is checked separately.

Allowed browser origins are listed in `Cors:AllowedOrigins`. With none configured, cross-origin requests are refused.

## Database changes
Edit the models in `TraceLinq.Data`, then:
`dotnet ef migrations add <Name> --project TraceLinq.Data --startup-project TraceLinq.Api`
Migrations are applied automatically in Development only. Tell the group before renaming tables or columns.

## CI/CD
`.github/workflows/ci.yml` builds, tests, checks formatting, scans for vulnerable packages and generates the migration script on every pull request and on every push to `dev` or `main`. A push to `main` additionally deploys: it SSHes into the VPS and rebuilds the `deploy/vps` Docker Compose stack from the new code.
