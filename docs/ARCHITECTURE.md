# TraceLinq – System Architecture

TraceLinq tracks coffee from the farm to the client. A client places an order, producers register batches against it, and each batch moves through a fixed lifecycle (processing, transit, receiving, sorting, inspection, packing, storage, export, delivery). Anyone can look up a batch's public history from its QR code.

The system is a **JSON API plus a separate single-page frontend**. There are no server-rendered pages (no Razor Pages, MVC views or Blazor).

Diagrams use [Mermaid](https://mermaid.js.org/) and render on GitHub and in VS Code. Related documents: [DATA-MODEL.md](DATA-MODEL.md) (every table and column), [API.md](API.md) and [openapi.json](openapi.json) (every endpoint), [SECURITY.md](SECURITY.md), [USER-FLOWS.md](USER-FLOWS.md).

## 1. Solution layout

| Project | Role |
|---|---|
| `TraceLinq.Api` | ASP.NET Core Web API: controllers, services, DTOs, JWT auth, rate limits, CORS, Swagger. |
| `TraceLinq.Data` | EF Core data library: `AppDbContext`, models, migrations, business rules (`BatchWorkflow`, `OrderWorkflow`, `BatchRules`, `BatchIdGenerator`), password hashing, TOTP, dev seeder. |
| `TraceLinq.Tests` | xUnit tests: pure rules, services, and the whole API through `WebApplicationFactory` with the in-memory provider. |
| `frontend/` | Plain HTML, CSS and JavaScript app (no framework, no bundler). Talks to the API only through `js/api.js`. Has its own Node tests. |
| `deploy/vps/` | Docker Compose stack (SQL Server, API, nginx) and nginx config for the smartduka.site demo. |

Stack: .NET 10, ASP.NET Core controllers, EF Core, SQL Server (LocalDB in development), JWT (RS256), xUnit; vanilla JS in the browser.

## 2. Context and containers

```mermaid
flowchart LR
    subgraph Users
        C[Client]
        P[Producer]
        I[Inspector]
        W[Warehouse]
        A[Admin]
        V[Public visitor<br/>scans QR]
    end

    CF[Cloudflare]

    subgraph VPS["VPS (Docker Compose)"]
        NG[nginx<br/>static files + /api proxy]
        subgraph API["TraceLinq.Api"]
            CT[Controllers]
            SV[Services]
            RU[Rules in TraceLinq.Data]
            EF[AppDbContext<br/>EF Core]
        end
        DB[(SQL Server<br/>volume mssql_data)]
    end

    C & P & I & W & A & V --> CF --> NG
    NG -->|"/ , /js , /css"| FE[frontend/ files]
    NG -->|"/api/*"| CT
    CT --> SV --> RU
    SV --> EF --> DB
```

- The browser loads the frontend as static files from nginx, then calls `/api/...` on the **same address**. nginx forwards that path to the API container, so the refresh cookie (`SameSite=Strict`) works and CORS is only needed for local development.
- Cloudflare sits in front. nginx trusts `CF-Connecting-IP` only from Cloudflare's address ranges, and the API trusts `X-Forwarded-*` only from `ForwardedHeaders:TrustedNetworks`, so rate limits and the audit log see the real visitor address.
- The API is stateless apart from the database. Sessions are an RS256 access token (15 min) plus a refresh token that is stored hashed in the database.

## 3. Layers inside the API

```mermaid
flowchart LR
    CT["Controllers<br/>routing, policies,<br/>HTTP status codes"] --> SV["Services<br/>use cases, return<br/>ServiceResult"]
    SV --> RU["Rules (static)<br/>BatchWorkflow, OrderWorkflow,<br/>BatchRules, BatchIdGenerator"]
    SV --> DB["AppDbContext"]
```

| Layer | Files | Rule |
|---|---|---|
| Controllers | `TraceLinq.Api/Controllers` | Thin. Check the role policy, call one service method, turn its `ServiceResult` into an HTTP response. |
| Services | `TraceLinq.Api/Services` | All use-case logic and database access. They return `ServiceResult<T>` (`Invalid`, `NotFound`, `Conflict`) and never touch HTTP, so they can be tested directly. |
| Rules | `TraceLinq.Data` | Pure functions with no database, unit-tested on their own (which status may follow which, order status from batches, quantity and moisture limits, batch id format). |
| Data | `TraceLinq.Data` | `AppDbContext`, models, migrations. Enums are stored as strings. All foreign keys use `Restrict`, so people with history are deactivated, not deleted. |

Services: `AuthService`, `TokenService`, `TwoFactorService` (+ `TwoFactorSecretProtector`), `BatchService`, `OrderService` (+ `OrderStatusSync`), `UserService`. `MustChangePasswordFilter` is a global action filter.

## 4. Request pipeline

Configured in `TraceLinq.Api/Program.cs`, in this order:

```mermaid
flowchart LR
    R[Request] --> FH[Forwarded headers<br/>trusted networks only]
    FH --> HS[HTTPS redirect]
    HS --> RT[Routing]
    RT --> CO[CORS]
    CO --> RL[Rate limiter<br/>per IP]
    RL --> AN[JWT authentication]
    AN --> AZ[Authorization policies]
    AZ --> MC[MustChangePassword filter]
    MC --> CT[Controller action]
```

- On every authenticated request the JWT bearer handler re-reads the user and rejects the token if the account is gone, inactive, or no longer has the role in the token. Deactivation and role changes take effect on the next request.
- **Rate limits** (fixed window, per IP, 60 s): login, refresh, public trace and change-password each have their own limit (`RateLimit:*` settings).
- **Development only:** `Program.cs` runs `db.Database.Migrate()`, seeds the five sample accounts (`Seed:Password`), and serves Swagger. Elsewhere migrations are applied deliberately (CI builds the migration script). Outside Development the API refuses to start without `Jwt:PrivateKeyPem`.
- The VPS demo currently runs the API with `ASPNETCORE_ENVIRONMENT=Development`, so it migrates and seeds on every start.

## 5. Endpoints and access

| Controller | Routes | Who |
|---|---|---|
| `AuthController` | `api/auth`: `login`, `login/2fa`, `refresh`, `logout`, `change-password`, `me`, `2fa/setup`, `2fa/enable`, `2fa/disable` | Login, 2FA login and refresh are anonymous (rate limited); the rest need a token |
| `OrdersController` | `api/orders`: list, get, create, `{id}/cancel`, `{id}/batches/{batchId}/delivery` | Client creates and cancels; Client, Producer and Admin read; Client or Admin confirm delivery |
| `BatchesController` | `api/batches`: list, get, create, and one action per step (`processing`, `transit`, `receive`, `sorting`, `inspection`, `pack`, `store`, `export`, `deliver`) | Staff roles; each step is limited to the role that performs it |
| `LocationsController` | `api/locations` | Staff |
| `UsersController` | `api/users`: list, get, create, role, activate/deactivate, reset-password, unlock | Admin |
| `AuditLogsController` | `api/audit-logs` | Admin |
| `TraceController` | `api/trace/{batchId}` | Anonymous, rate limited. Returns only batch id, status and timeline |

Roles: `Admin`, `Producer`, `Inspector`, `Warehouse`, `Client`. "Staff" means the first four. A client only ever sees their own orders and the batches on them.

## 6. Batch lifecycle

```mermaid
stateDiagram-v2
    [*] --> Harvested: Producer registers batch against an order
    Harvested --> Processed: Producer records processing
    Processed --> InTransit: Producer or Warehouse (moisture 9.0 - 12.5 %)
    InTransit --> Received: Warehouse receives
    Received --> Sorting: Inspector starts sorting
    Sorting --> Passed: Inspector passes
    Sorting --> Failed: Inspector fails (remarks)
    Passed --> Packed: Warehouse packs
    Packed --> Stored: Warehouse stores (picks location)
    Stored --> Exported: Warehouse or Admin exports
    Exported --> Delivered: Warehouse, Admin or Client confirms
    Failed --> [*]
    Delivered --> [*]
```

`BatchWorkflow.CanMove` is the single source for allowed transitions, and every step writes a `StageEvent` (who, when, notes) that becomes the timeline.

An order moves automatically (`OrderWorkflow.NextStatus`, applied by `OrderStatusSync`):

```mermaid
stateDiagram-v2
    [*] --> Open
    Open --> Fulfilling: first batch registered
    Fulfilling --> Completed: delivered quantity ≥ ordered, nothing still in progress
    Open --> Cancelled: client cancels
    Fulfilling --> Cancelled: client cancels, every batch failed
    Completed --> [*]
    Cancelled --> [*]
```

## 7. Data model (overview)

```mermaid
erDiagram
    USER ||--o{ ORDER : places
    USER ||--o{ BATCH : produces
    ORDER ||--o{ BATCH : "fulfilled by"
    BATCH ||--o{ STAGEEVENT : "timeline"
    BATCH ||--o| PROCESSINGRECORD : has
    BATCH ||--o| QUALITYCHECK : "has at most one"
    BATCH ||--o| WAREHOUSESTORAGE : "has at most one"
    BATCH ||--o{ DOCUMENT : has
    ORDER ||--o{ DOCUMENT : has
    USER ||--o{ STAGEEVENT : records
    USER ||--o{ QUALITYCHECK : inspects
    USER ||--o{ WAREHOUSESTORAGE : operates
    USER ||--o{ AUDITLOG : performs
    USER ||--o{ REFRESHTOKEN : holds
    USER ||--o{ MFACHALLENGE : "2FA login tickets"
    USER ||--o{ DOCUMENT : uploads
```

`Location` is a lookup list for the warehouse store step (the storage record keeps the name as text). Every column, length and index is in [DATA-MODEL.md](DATA-MODEL.md). Concurrency: `Batch.Version` (and a row version) stop two people from moving the same batch at once, and unique indexes on `QualityCheck.BatchId` and `WarehouseStorage.BatchId` block a double inspection or double storage.

## 8. Sign-in and sessions

```mermaid
sequenceDiagram
    actor U as User
    participant FE as Frontend
    participant API as AuthController
    participant DB as SQL Server

    U->>FE: username + password
    FE->>API: POST /api/auth/login
    API->>DB: check hash, lockout (5 fails = 15 min)
    alt 2FA on
        API-->>FE: mfaToken ticket (5 min)
        FE->>API: POST /api/auth/login/2fa (ticket + 6-digit code)
    end
    API-->>FE: access token (15 min, kept in memory) + refresh cookie (HttpOnly, 7 days)
    Note over FE,API: later: POST /api/auth/refresh swaps the cookie for new tokens.<br/>Each refresh token works once; reuse ends every session of that account.
```

- Accounts are created by an admin. There is no public sign-up. A new or reset account has `MustChangePassword`: every endpoint except `change-password` and `me` returns 403 until the password is changed.
- TOTP secrets are encrypted with ASP.NET Data Protection before they are stored.

## 9. Frontend

Plain JavaScript, hash routes (`#/...`), no build step. One job per file (full map in [frontend/README.md](../frontend/README.md)):

- `api.js` is the only place that calls the server; `auth.js` holds the access token in memory and refreshes through the cookie.
- `rbac.js` holds the role menu and the `STEPS` table (who does each batch step, its form and endpoint). The server enforces the same rules; the menu only hides what a role cannot do.
- `landing.js`, `login.js`, `shell.js`, `pages.js`, `batches.js`, `admin.js`, `public.js`, `actions.js` render the screens. All text from the server is escaped before it is shown.
- The public trace page (`#trace-<id>`) works without login.

## 10. Deployment

- `deploy/vps/docker-compose.yml`: `mssql` (SQL Server 2022, volume `mssql_data`), `api` (built from `TraceLinq.Api/Dockerfile`), `nginx` (serves `frontend/` read-only on port 8443 behind Cloudflare). nginx serves only an allow-list of paths (`/`, `/js`, `/css`, `/fonts`, `robots.txt`) and sends the security headers (CSP, HSTS, and others) from `frontend/deploy/security-headers.conf`.
- CI (`.github/workflows/ci.yml`): restore, build, test, vulnerable-package check, format check, migration script, `nginx -t`, frontend tests. A push to `main` then deploys to the VPS over SSH.
- Configuration comes from environment variables: `ConnectionStrings__DefaultConnection`, `Jwt__PrivateKeyPem`, `Cors__AllowedOrigins`, `Seed__Password` / `DEMO_PASSWORD`, `ForwardedHeaders__TrustedNetworks`.

## 11. Known limitations

- The VPS demo runs in Development mode (auto-migrate, auto-seed, and a JWT key that changes on every restart, so users are signed out after a restart).
- Data Protection keys are not persisted, so recreating the API container makes stored 2FA secrets unreadable.
- `Document` exists in the model, but there is no upload or download endpoint yet.
- There are no database backups configured for the `mssql_data` volume.
- An access token keeps working after logout until it expires (15 minutes), as with any stateless JWT.
- See [SECURITY.md](SECURITY.md) and [AUDIT.md](AUDIT.md) for the full list.
