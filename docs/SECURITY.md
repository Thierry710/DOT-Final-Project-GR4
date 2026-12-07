# TraceLinq – Security Architecture

This document describes the security design as implemented in the code, then lists gaps and recommendations. It is based on a read of `Program.cs`, the Account and Admin pages, `PasswordHasher`, `DbSeeder`, and the Warehouse, Inspector, Producer and Trace pages. It is not a penetration test.

## 1. Trust boundaries

```mermaid
flowchart LR
    subgraph Untrusted
        B[Browser<br/>any user]
        PUB[Public visitor<br/>QR scan]
    end
    subgraph Server["Trusted: web server"]
        MW[Auth + Authorization<br/>middleware]
        PM[Page models<br/>validation + business rules]
    end
    subgraph Data["Trusted: data tier"]
        DB[(SQL Server<br/>constraints + FKs)]
    end

    B -->|HTTPS, auth cookie| MW
    PUB -->|HTTPS, anonymous<br/>/Trace only| MW
    MW --> PM
    PM -->|EF Core<br/>parameterized SQL| DB
```

Everything from the browser is untrusted. Authorization is checked on the server for every request, and EF Core sends parameterized queries.

## 2. Authentication

| Item | Implementation |
|---|---|
| Mechanism | ASP.NET Core cookie authentication (`Program.cs`). |
| Login | `Account/Login`: looks up an active user by username, verifies the password, signs in. |
| Cookie | `HttpOnly`, 8-hour expiry, sliding. `SecurePolicy = SameAsRequest`. |
| Claims | `NameIdentifier` (user id), `Name`, `FullName`, `Role`. |
| Logout | POST only, so a link on another site cannot sign a user out. |
| Redirects | `ReturnUrl` is accepted only when `Url.IsLocalUrl` is true, which blocks open redirects. |
| Failure message | One generic message, "Invalid username or password.", for unknown user, wrong password and inactive user. |
| Audit | Successful logins are written to `AuditLog`. |

### Password storage

`PasswordHasher` uses PBKDF2-SHA256 with a 16-byte random salt, a 32-byte hash and 210,000 iterations. The stored format is `v1.{iterations}.{salt}.{hash}`, so the iteration count can be raised later. Verification uses `CryptographicOperations.FixedTimeEquals`. This follows current guidance.

```mermaid
sequenceDiagram
    actor U as User
    participant L as Account/Login
    participant DB as Users table
    participant H as PasswordHasher

    U->>L: username + password
    L->>DB: find active user by username
    L->>H: Verify(password, stored hash)
    alt valid
        L->>L: SignIn(cookie with role claim)
        L->>DB: AuditLog "Login"
        L-->>U: redirect to role home
    else invalid
        L-->>U: "Invalid username or password."
    end
```

## 3. Authorization

Authorization is role-based and set in `Program.cs`:

```mermaid
flowchart TB
    REQ[Request] --> Q{Page in an<br/>anonymous list?}
    Q -->|Account/*, Trace/*, Index,<br/>Privacy, Error| OPEN[Allowed]
    Q -->|no| LOGIN{Logged in?}
    LOGIN -->|no| REDIR[Redirect to /Account/Login]
    LOGIN -->|yes| ROLE{Role folder?}
    ROLE -->|/Admin| A[AdminOnly]
    ROLE -->|/Producer| P[ProducerOnly]
    ROLE -->|/Inspector| I[InspectorOnly]
    ROLE -->|/Warehouse| W[WarehouseOnly]
    ROLE -->|other| ANY[Any signed-in user]
```

- The default is deny: `AuthorizeFolder("/")` requires login for everything, and public pages are an explicit allow list. A new page is protected without anyone remembering to add an attribute.
- A wrong-role user is sent to `/Account/AccessDenied`.
- Business rules add a second layer. `BatchWorkflow` stops illegal status changes. The Inspector page rejects batches that are not `Registered`. The Warehouse page rejects batches that are not `Passed` (receive) or not `InStorage` (dispatch).

### Role capabilities

| Role | Can do | Cannot do |
|---|---|---|
| Admin | Manage users (create, edit, reset password, activate/deactivate, delete). | Own role or active flag cannot be removed from yourself. The last active Admin cannot be removed. |
| Producer | Register batches, view batch details and QR labels. | Inspect or store. |
| Inspector | Pass or fail registered batches, view history. | Register, store. |
| Warehouse | Receive passed batches, dispatch stored batches. | Inspect, register. |
| Public | Look up a batch by ID at `/Trace`. | Anything else. |

## 4. Input handling and data protection

- **Validation:** data annotations plus shared rules in `BatchRules` (quantity range and 2 decimals, production date not in the future, unit from a fixed list). Inspector remarks are required on failure and capped at 300 characters.
- **SQL injection:** all queries go through EF Core LINQ. No raw SQL was found in the pages read.
- **CSRF:** Razor Pages validates antiforgery tokens on POST by default, and no handler was found that disables it.
- **XSS:** Razor output is HTML-encoded by default. The public Trace page prints inspector remarks with `@`, so they are encoded.
- **Concurrency and integrity:** the batch ID primary key and unique indexes on `QualityChecks.BatchId` and `WarehouseStorage.BatchId` are enforced by the database, so races become handled errors instead of duplicate records.
- **Deletion:** `Restrict` foreign keys keep history intact. Users with records are deactivated rather than deleted.
- **Audit trail:** `AuditLog` records logins, batch registration, quality checks, receipts, dispatches and user create/update/delete, with the acting user.

## 5. Secrets and environments

- The connection string in `appsettings.json` uses Windows integrated auth to LocalDB. It holds no password.
- `.env` is git-ignored.
- `DbSeeder` creates the sample users, all with password `Pass@123`, and only runs when `IsDevelopment()`.
- In non-Development environments the app enables `UseExceptionHandler` and HSTS.

## 6. Findings and recommendations

Ordered by priority.

| # | Finding | Risk | Recommendation |
|---|---|---|---|
| 1 | Login has no lockout, throttling or rate limit. | Password guessing, especially against the known sample usernames. | Add ASP.NET Core rate limiting on `POST /Account/Login` and count failed attempts per user or IP. |
| 2 | Auth cookie `SecurePolicy` is `SameAsRequest`. | In production behind plain HTTP the cookie could travel unencrypted. | Set `CookieSecurePolicy.Always` outside Development. Also set `SameSite=Lax` or `Strict` explicitly. |
| 3 | Role and active status are fixed into the cookie at login. | A deactivated user, or one whose role changed, keeps access until the cookie expires (up to 8 hours, longer with sliding renewal). | Use `CookieAuthenticationEvents.OnValidatePrincipal` to re-check `IsActive` and `Role` against the database, or shorten the expiry. |
| 4 | Password policy is a minimum of 6 characters (Admin Users page). | Weak passwords. | Require at least 12 characters, or at least 8 plus a blocklist of common passwords. |
| 5 | The public Trace page loads producer, inspector and storage data, and shows inspector remarks. | Information disclosure if remarks or names are sensitive. Batch IDs are guessable (`BT-yyyyMMdd-NNN`), so anyone can enumerate batches. | Decide what a public visitor should see. Show only product, origin, dates and status, and drop inspector names and remarks unless intended. Consider rate limiting the page. |
| 6 | No security response headers are set (CSP, `X-Content-Type-Options`, `X-Frame-Options`/`frame-ancestors`, `Referrer-Policy`). | Weaker defence in depth against XSS and clickjacking. | Add a small header middleware. |
| 7 | Seeded accounts share the known password `Pass@123`. | Safe only while the seeder stays Development-only. | Keep the `IsDevelopment()` guard. Never run it against a shared or production database, and change the passwords if the app is deployed for demos. |
| 8 | `AuditLog.BatchId` has no foreign key and the log can be altered by anyone with database access. | Limited tamper evidence. | Restrict database permissions for the app account (insert-only on `AuditLog`) if audit integrity matters. |
| 9 | Failed logins are not audited. | Attacks leave no trail. | Log failed attempts with the username and time (not the password). |
| 10 | `AllowedHosts` is `*`. | Host-header issues behind some proxies. | Set the real host names in production. |

## 7. Verification checklist

Before deployment:

- [ ] Environment is not `Development`, so no seeding and the exception handler is on.
- [ ] HTTPS enforced and the cookie is `Secure`.
- [ ] Sample users removed or passwords changed.
- [ ] Database account uses least privilege (no `db_owner`).
- [ ] Rate limiting active on login.
- [ ] Each role tested against another role's URLs and gets `AccessDenied`.
