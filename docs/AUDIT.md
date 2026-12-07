# TraceLinq system audit

Branch `audit/full-system-ui-redesign`, taken from `dev` at `2c44f67`.
Scope: backend (`TraceLinq.Api`, `TraceLinq.Data`, `TraceLinq.Tests`), the `frontend/` app, CI and docs.
**No backend code was changed.** Everything below under "Backend" is a recommendation for you to decide on.

## How this was checked

| Check | Result |
|---|---|
| `dotnet test TraceLinq.sln` | 372 passed, 0 failed |
| `dotnet format --verify-no-changes` | clean |
| `dotnet list package --vulnerable --include-transitive` | none |
| `npm test` in `frontend/` (before the redesign) | 24 passed |
| Probe tests against the real API in memory | Findings B1 to B4 and B6 are **confirmed by running them**, not just read from code. The probe file was deleted afterwards. |

Everything else was found by reading the code.

## Backend: permissions and RBAC

What is solid: every controller has an `[Authorize]` policy; anonymous callers get 401 on `/api/batches`; each batch step is limited to the right role; producers get 404 (not 403) for other producers' batches and clients get 404 for other clients' orders; the account is re-checked on every request, so deactivation and role changes apply immediately; refresh tokens are single use with reuse detection; passwords use PBKDF2 (210,000 rounds) with a timing-safe compare and a dummy hash for unknown users; lockout works.

### High

**B1. Any signed-in role can read every order, including the client's name.**
`OrdersController` is only `[Authorize]`. `OrderService.ListAsync` and `GetAsync` filter by owner for `Client` only. Probe: `inspector1`, `warehouse1` and `producer2` all got `200` on `GET /api/orders` with "Cleo Client" in the body.
Producers need open orders to register batches, so they stay. Inspectors and warehouse staff have no use for orders.
Suggested fix: a policy such as `OrdersReaders` = Client, Producer, Admin on the two GET endpoints, and consider hiding `ClientName`/`ClientId` from producers (they only need variety, quantity and date). Add a test next to `ApiOrderTests`.

**B2. An order can get stuck forever.**
`OrderWorkflow.NextStatus`: when every batch has failed, `live.Count == 0`, so the order stays `Fulfilling`. `CanCancel` allows `Open` only, so it cannot be cancelled either. Probe: order with one failed batch is `Fulfilling`; cancel returns `409`.
Suggested fix: decide the business rule (let a producer register a replacement batch, which already works, and/or let the client or admin cancel an order whose batches have all failed).

**B3. An order completes after the first delivered batch, whatever the quantity.**
Batch quantities are never compared with the order quantity. Probe: ordered 5000 kg, one 200 kg batch delivered, order became `Completed`, and further batches for it are now refused (`400`).
Suggested fix: track delivered quantity against ordered quantity, and only complete when it is met (or let an admin close it explicitly).

**B4. The public trace page exposes more than the README promises.**
`GET /api/trace/{id}` is anonymous. The README says "stages and times only". It actually returns quantity, the farm `originLocation`, `harvestDate`, the quality result and time, and the warehouse `storageLocation`. Batch IDs are sequential (`BT-20261206-001`, `-002`), so they are easy to enumerate (30 requests per minute per IP slows this but does not stop it).
Suggested fix: decide what a consumer should see. At minimum drop `storageLocation` (the physical site), and either change the README or the DTO. Consider an unguessable public token for the QR code instead of the internal batch ID.

### Medium

**B5. No concurrency control on batch status changes.** `Batch` has no row version. Two simultaneous requests for the same step can both pass `BatchWorkflow.CanMove` and write two `StageEvent` rows. The unique indexes only protect the one-per-batch records (processing, quality, storage). The in-memory test database cannot catch this. Suggested fix: a `[Timestamp] byte[] RowVersion` on `Batch` and a `DbUpdateConcurrencyException` to 409 mapping in `MoveAsync`.

**B6. Staff views are broader than each role needs.** Warehouse and Inspector see inspector remarks, the producer's full name and storage operator names for every batch. If that is intended, document it; if not, narrow the DTO per role.

**B7. Missing account features, which the UI needs.**
- No change-password endpoint, and no admin password reset. Admins create accounts with a "temporary password" that the person can never change.
- No way to unlock a locked account (deactivate and activate does not clear `LockoutEnd`) and `UserAdminDto` does not show whether an account is locked.
- 2FA: `TwoFactorSecret` and `TwoFactorEnabled` exist in the model and migration, but there are no enrol, verify or login-challenge endpoints, and `AuthService.LoginAsync` never checks `TwoFactorEnabled`. Until those exist the columns do nothing.

**B8. Audit trail gaps.** Logged: successful logins, lockouts, refresh-token reuse, user create, role change, activate/deactivate, order cancel, failed quality checks. Not logged: failed logins before lockout, logout, order creation, batch registration, delivery confirmation by a client, any admin read. Actions are free text with no IP address and no machine-readable action code, so they cannot be filtered by type.

### Low

**B9. Time handling.** Services use `TimeProvider.GetLocalNow().DateTime` for stored timestamps, lockout and refresh expiry, while tokens use `DateTime.UtcNow`. On a server not set to UTC, or across a daylight-saving change, lockouts and refresh expiry can drift. Store UTC.

**B10. Setup defaults.**
- `launchSettings.json` serves the API on `5295` (http) and `7082` (https); the frontend's `API_BASE` pointed at `5000`. **Fixed in the frontend on this branch.**
- `Cors:AllowedOrigins` is not set in `appsettings.Development.json`, so a browser app cannot call the API until each developer configures it. Add the dev origin there (for example `http://localhost:5500`).
- `appsettings.json` has `AllowedHosts: "*"`.
- No forwarded-headers setup, so behind a reverse proxy every user shares one rate-limit bucket (the README already notes this).
- No security headers (`X-Content-Type-Options`, etc.) on API responses, and no `FallbackPolicy` requiring authentication, so a new controller without `[Authorize]` would be public by accident.

**B11. Smaller points.** `BatchRules.Units` allows `L` and `pieces`, which are odd units for coffee. `PublicTraceDto` has no cache headers. Page size is capped at 100 with no "next page" in the old frontend. `Document`/`DocType` model exists but has no endpoints (API.md already says so).

## Frontend: findings (before the redesign)

| # | Finding | Status on this branch |
|---|---|---|
| F1 | `API_BASE` pointed at port 5000, API runs on 5295 | Fixed |
| F2 | Plain, unstyled look; emoji used as icons; no loading or empty states; browser `confirm()` dialogs | Redesigned |
| F3 | No batch detail page (processing record, inspection, storage, full timeline) although `GET /api/batches/{id}` exists | Added |
| F4 | No audit log page, no change-role UI, no public trace page, although the API has all three | Added |
| F5 | Warehouse could not start transit (API allows Producer or Warehouse); Admin could not export or deliver (API allows Warehouse or Admin) | Added |
| F6 | Only `kg` offered as a unit; the API accepts `kg, t, L, bags, crates, pieces` | Fixed |
| F7 | Lists silently cut off at 100 items | Fixed (pages through results) |
| F8 | No QR/label for a batch although the QR is the public trace entry point | Added |
| F9 | Silent sign-out after 5 minutes idle | Now warns first |
| F10 | `esc()` did not escape single quotes | Fixed |
| F11 | Sample-login hints must never show in production | Only on `localhost` |
| F12 | `frontend/ci.yml` is not in `.github/workflows/`, so frontend tests never run in CI | Reported, not changed (needs a hosting decision) |
| F13 | Lighthouse and security-header config assume no web fonts and no inline `<style>` | Kept compatible (fonts are self-hosted) |

## What I did not do, on purpose

- No backend edits. B1 to B11 are yours to decide.
- No 2FA screen. The backend has no endpoints for it (B7); a screen would be fake.
- No change-password or unlock screens, for the same reason.

## Status update (since this audit)

**B7 is resolved.** The backend now has `change-password`, 2FA (`setup`/`enable`/`disable`/
`login/2fa`) and `unlock` endpoints, and the frontend has screens for all of them (forced
password change on first login, a Security page for 2FA, admin reset-password and unlock
from the Users page).
See [USER-GUIDE.md](USER-GUIDE.md) for how they behave and [USER-FLOWS.md](USER-FLOWS.md)
for the end-to-end flows. The rest of this document (B1 to B6, B8 to B11, and the frontend
findings) still reflects the state at the time it was written — check the current code before
treating any of it as still open.
