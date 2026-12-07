# TraceLinq – Security Architecture

This document describes the security design as implemented in the code (an ASP.NET Core JSON API with JWT sign-in, and a plain-JavaScript frontend behind nginx), then lists the open gaps. It is based on reading `TraceLinq.Api` (`Program.cs`, controllers, services), `TraceLinq.Data` (`PasswordHasher`, `Totp`, `DbSeeder`), the nginx config and the frontend, plus a black-box scan of a local copy of the API (80 checks, December 2026). It is not a full penetration test: the live site, nginx, Cloudflare and TLS were not scanned.

## 1. Trust boundaries

```mermaid
flowchart LR
    subgraph Untrusted
        B[Browser<br/>any user]
        PUB[Public visitor<br/>QR scan]
    end
    subgraph Edge["Edge"]
        CF[Cloudflare]
        NG[nginx<br/>allow-listed paths,<br/>security headers]
    end
    subgraph Server["Trusted: API"]
        MW[Rate limiter, JWT,<br/>role policies, filters]
        SV[Services<br/>validation + business rules]
    end
    subgraph Data["Trusted: data tier"]
        DB[(SQL Server<br/>constraints + FKs)]
    end

    B -->|HTTPS, Bearer token| CF
    PUB -->|HTTPS, anonymous<br/>api/trace only| CF
    CF --> NG -->|/api/*| MW --> SV
    SV -->|EF Core<br/>parameterized SQL| DB
```

Everything from the browser is untrusted. The server checks authorization on every request, the frontend menu only hides what a role cannot do, and EF Core sends parameterized queries.

## 2. Authentication

| Item | Implementation |
|---|---|
| Mechanism | JWT bearer. RS256 access token valid 15 minutes, sent as `Authorization: Bearer`. The frontend keeps it in memory only (not in `localStorage`). |
| Signing key | `Jwt:PrivateKeyPem` from secrets or an environment variable, never a committed file. In Development a temporary key is generated at start-up, so tokens stop working after a restart. Outside Development the API refuses to start without a key. |
| Claims | `sub` (user id), `role`, and `pwd_change` (only when the account must change its password). Claim mapping is off (`MapInboundClaims = false`). |
| Every request | The bearer handler re-reads the user and rejects the token if the account is gone, inactive, or no longer has the role in the token. Deactivation and role changes apply on the next request, not at expiry. |
| Refresh token | Random value in an `HttpOnly`, `SameSite=Strict` cookie scoped to `/api/auth`, valid 7 days, `Secure` over HTTPS. Only its hash is stored. Each token works once (rotation). Presenting a used one is treated as theft and revokes every session of that account. Logout revokes it. |
| Lockout | 5 wrong passwords lock the account for 15 minutes, even for the right password, with the same 401. An admin can unlock early. |
| Failure message | One generic message for unknown user, wrong password and locked account. Measured response time is the same for a known and unknown username. |
| Two-factor (TOTP) | Optional, per user (`2fa/setup`, `enable`, `disable`). Login then returns a short-lived (5 min) `mfaToken` ticket, redeemed at `login/2fa` with the 6-digit code. The secret is encrypted with ASP.NET Data Protection before it is stored. |
| Forced password change | Admin-created and admin-reset accounts have `MustChangePassword`. A global filter returns 403 on every endpoint except `change-password` and `me` until it is changed. |
| Rate limits | Per IP, 60 s window: login 5, refresh 20, public trace 30, change-password 5. A blocked request gets 429 with `Retry-After`. |
| Audit | Logins (including 2FA), failed attempts, lockouts, token reuse, logout and password changes are written to `AuditLog`. |

### Password storage

`PasswordHasher` uses PBKDF2-SHA256 with a 16-byte random salt, a 32-byte hash and 210,000 iterations. The stored format is `v1.{iterations}.{salt}.{hash}`, so the iteration count can be raised later. Verification uses `CryptographicOperations.FixedTimeEquals`. The minimum password length is 8 characters.

```mermaid
sequenceDiagram
    actor U as User
    participant FE as Frontend
    participant API as AuthController
    participant DB as Database

    U->>FE: username + password
    FE->>API: POST /api/auth/login
    API->>DB: find user, check lockout, verify hash
    alt valid, 2FA off
        API-->>FE: access token + refresh cookie
    else valid, 2FA on
        API-->>FE: mfaToken
        FE->>API: POST /api/auth/login/2fa (mfaToken + code)
        API-->>FE: access token + refresh cookie
    else invalid
        API->>DB: count failure (lock at 5), AuditLog
        API-->>FE: 401 generic message
    end
```

## 3. Authorization

Authorization is role-based, declared as `[Authorize(Policy = ...)]` on controllers and actions (`Program.cs` defines the policies):

| Policy | Roles |
|---|---|
| `AdminOnly`, `ProducerOnly`, `InspectorOnly`, `WarehouseOnly`, `ClientOnly` | that role |
| `Staff` | Admin, Producer, Inspector, Warehouse |
| `ProducerOrWarehouse`, `WarehouseOrAdmin`, `ClientOrAdmin`, `OrdersReaders` | the roles named (`OrdersReaders` = Client, Producer, Admin) |

- Only `api/auth/login`, `login/2fa`, `refresh`, `logout` and `api/trace/{batchId}` are anonymous. Everything else needs a token.
- A wrong role gets 403, a missing or invalid token gets 401.
- A client can only read and act on their own orders and the batches on them. Another client's order id returns not found.
- Business rules add a second layer. `BatchWorkflow` refuses any status change that skips a step, each batch step is limited to the role that performs it, and order status is derived from its batches by `OrderWorkflow`.
- Request bodies are bound to explicit DTOs, so extra fields such as `clientId`, `status` or `producerId` are ignored.

### Role capabilities

| Role | Can do | Cannot do |
|---|---|---|
| Admin | Manage users (create, change role, activate/deactivate, reset password, unlock), read the audit log, read orders, cancel orders, export and deliver batches. | Place orders or perform producer, inspector or warehouse-only steps. |
| Producer | Register batches against an order, record processing, send in transit, read orders. | Inspect, receive, pack or store. |
| Inspector | Start sorting, pass or fail a batch. | Register, pack, store. |
| Warehouse | Receive, pack, store, export and deliver batches, send in transit. | Inspect, register. |
| Client | Place and cancel own orders, confirm delivery, read own orders. | Anything on staff endpoints or users. |
| Public | Look up a batch by id (`api/trace/{batchId}`). | Anything else. |

## 4. Input handling and data protection

- **Validation:** DTO validation plus shared rules in `BatchRules` (quantity range, moisture 9.0 to 12.5 % before transit, units from a fixed list, dates). Oversized strings, negative and huge quantities and bad units return 400. Malformed JSON returns 400 and a wrong content type 415, with no stack trace.
- **SQL injection:** all queries go through EF Core LINQ. Injection strings were stored as plain text and the tables stayed intact.
- **CSRF:** the access token is sent in a header by script, not in a cookie, so a foreign site cannot ride it. The only cookie is the refresh cookie: `SameSite=Strict`, scoped to `/api/auth`, and it can only rotate tokens, which a foreign site cannot read.
- **XSS:** the API returns JSON. The frontend escapes all server text before rendering it (`ui.js`), and nginx sends a strict CSP (`script-src 'self'`, no inline scripts).
- **CORS:** only origins in `Cors:AllowedOrigins`, with credentials. Unknown origins and `null` get no CORS headers.
- **Public trace:** returns only the batch id, status and timeline, not inspector remarks, staff names or storage details. It is rate limited.
- **Concurrency and integrity:** a `Version` column on `Batch`, plus unique indexes on `QualityChecks.BatchId` and `WarehouseStorage.BatchId`, turn races into handled errors instead of duplicates.
- **Deletion:** `Restrict` foreign keys keep history intact. Users with records are deactivated, not deleted.
- **Audit trail:** `AuditLog` records the acting user for logins, security events, user management, orders, batch registration and failed quality checks.

## 5. Edge, secrets and environments

- **nginx** (`deploy/vps/nginx.conf`) serves an allow-list only (`/`, `/js`, `/css`, `/fonts`, `robots.txt`), so tests, docs, CI files and dotfiles return 404. Security headers come from `frontend/deploy/security-headers.conf`: CSP, HSTS (one week), `X-Content-Type-Options`, `X-Frame-Options`, `Referrer-Policy`, `Permissions-Policy`, COOP.
- **Real client address:** nginx believes `CF-Connecting-IP` only from Cloudflare's ranges, and the API trusts `X-Forwarded-*` only from `ForwardedHeaders:TrustedNetworks`. Rate limits and the audit log therefore see the visitor, and a client cannot spoof its address.
- **Secrets:** connection string, JWT key and the seed password come from user-secrets or environment variables. `.env` is git-ignored.
- **Seed data:** `DbSeeder` creates five sample accounts and runs only in Development. `Seed:Password` (at least 10 characters) replaces the well-known `Pass@123` for a demo reachable from the internet. The seeded `admin` must change its password on first use.
- **Outside Development** the API enables the exception handler and HSTS, and requires a JWT key.

## 6. Findings and recommendations

From the December 2026 scan of a local copy. No way was found to read another user's data, forge a login or get past a role check. Findings 1 to 4 were confirmed in code; 5 to 9 were reported by code review and not independently verified. Ordered by priority.

| # | Finding | Risk | Recommendation |
|---|---|---|---|
| 1 | `POST /api/auth/2fa/setup` overwrites the stored secret even when 2FA is already on, and asks for no password or code. | Anyone holding a live access token can replace the victim's authenticator secret and lock them out. | Refuse setup while 2FA is enabled. Keep the new secret pending and promote it only in `enable`. |
| 2 | The VPS compose file runs the API with `ASPNETCORE_ENVIRONMENT=Development`. | Error responses can include stack traces. It migrates and seeds on every start, and the JWT key changes on every restart. | Run as Production with a fixed `Jwt__PrivateKeyPem`. Put migration and seeding behind an explicit setting. |
| 3 | Data Protection keys are not persisted (`AddDataProtection()` with no key storage, no volume). | Recreating the API container makes every stored 2FA secret undecryptable, so all 2FA users get a 500 at `login/2fa`. | Mount a volume and use `PersistKeysToFileSystem`. Fail closed on decrypt errors. |
| 4 | `2fa/disable` has no rate limit, and wrong passwords there do not count toward lockout. | A token holder can guess the password there, and the password alone turns 2FA off. | Reuse the lockout helper, add a rate limit and require a TOTP code. |
| 5 | A TOTP code can be replayed inside its window, and wrong codes do not count toward lockout. | Brute force or replay of a 6-digit code. | Store the last accepted time step per user. Count 2FA failures toward lockout. |
| 6 | Five wrong passwords lock a known account (for example `admin`) for 15 minutes. | Anyone can lock out a known username. | Progressive delay or a CAPTCHA step. |
| 7 | Two simultaneous refreshes with the same cookie can both succeed. | A stolen token can be used once in parallel with the owner. | Make revocation a conditional update and check the affected row count. |
| 8 | A batch is not checked against its order's variety, unit or quantity. An admin password reset or role change does not shorten live access tokens (up to 15 minutes). | One large batch can complete an order. A reset account keeps a live token briefly. | Validate batch fields against the order. Add a token version claim and check it per request. |
| 9 | Defaults: `.env.example` ships working demo passwords, the seeder accepts the literal `Pass@123`, the API connects to SQL Server as `sa` with `TrustServerCertificate=True`. | Weak credentials if deployed unchanged. | Reject known defaults, use a least-privilege SQL login, validate the certificate. |
| 10 | `AuditLog.BatchId` has no foreign key and the log can be altered by anyone with database access. | Limited tamper evidence. | Give the app's database account insert-only rights on `AuditLog` if integrity matters. |
| 11 | `AllowedHosts` is `*` in `appsettings.json`. | Host-header issues behind some proxies. | Set the real host name in production. |

By design, not a finding: an access token still works after logout until it expires (15 minutes), as with any stateless JWT.

## 7. Verification checklist

Before using real data:

- [ ] Environment is not `Development` (no auto-seed, exception handler on, fixed JWT key).
- [ ] `Jwt__PrivateKeyPem` and Data Protection keys persist across restarts and container rebuilds.
- [ ] Sample accounts removed, or `DEMO_PASSWORD` set to a strong value and the `admin` password changed.
- [ ] The API uses a least-privilege SQL login, not `sa`, and the `mssql_data` volume is backed up.
- [ ] HTTPS enforced end to end, CSP and HSTS present, HSTS raised once the site runs clean.
- [ ] `Cors__AllowedOrigins` and `ForwardedHeaders__TrustedNetworks` set to the real values.
- [ ] Each role tried against another role's endpoints and gets 403.
- [ ] Rate limits active on login, refresh, public trace and change-password.
