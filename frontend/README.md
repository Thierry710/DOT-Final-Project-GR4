# Coffee Batch Tracker (Dev 3: frontend)

TraceLinq look (espresso, caramel and cream, Poppins). Landing page, login, role-based menu, a dashboard per role, batch detail with a printable QR label, audit log, user admin and a public trace page. It talks to the real TraceLinq API. Plain HTML, CSS and JS: no framework, no bundler. The audit behind this redesign is in `../docs/AUDIT.md`.

## Run it
1. Run the API locally (Swagger is at `/swagger`; the API doc is `../docs/API.md`).
2. Set the API address in `js/config.js` (`API_BASE`). The API contract is in `../docs/openapi.json`.
3. Serve this folder from **`http://localhost:<port>`** (the API's launch profile uses `5295`, which is the default `API_BASE`) (for example VS Code Live Server, but use `localhost`, not `127.0.0.1`). The refresh cookie is `SameSite=Strict`, so the app and the API must be on the same site, and `localhost` and `127.0.0.1` are different sites.
4. Add your exact origin (scheme, host, port, for example `http://localhost:5500`) to `Cors:AllowedOrigins` in the API's configuration. It is not set in `appsettings.Development.json` yet.
5. Tests: `npm test` (Node 20+). They run the real `api.js` and `auth.js` against a fake `fetch`, no server needed.

## Test accounts (password `Pass@123`)
`admin`, `producer1`, `inspector1`, `warehouse1`, `client1`. Accounts are created by an admin (Users page), including Client accounts. There is no public sign-up.

Try the whole flow: `client1` places an order, `producer1` registers a batch, records processing and sends it in transit, `warehouse1` receives it, `inspector1` starts sorting and grades it, `warehouse1` packs, stores (pick a location) and exports, then `warehouse1` marks it delivered or `client1` confirms arrival on the order page.

## Folder map (separation of concerns)
| File | One job |
|---|---|
| `index.html` | Page shell, loads the scripts |
| `css/styles.css` | Looks only (colours have a job, explained in comments) |
| `js/config.js` | The API address (`API_BASE`) |
| `js/data.js` | Constants: the real batch statuses, roles, units |
| `js/auth.js` | Access token in memory, refresh through the httpOnly cookie |
| `js/api.js` | The only place that talks to the server. All endpoint URLs are in one table (`EP`) |
| `js/rbac.js` | Role menu and the `STEPS` table: who does each batch step, its form and endpoint |
| `js/ui.js` | Helpers: escape text, icons, dates, toast, dialogs, theme |
| `js/components.js` | Reused pieces: badges, progress line, timeline, tables, empty and error states |
| `js/qr.js` | Small QR encoder (no library); used for batch labels |
| `js/landing.js`, `js/login.js`, `js/shell.js` | Landing page, login, sidebar and routing |
| `js/pages.js` | Overview, orders, place order |
| `js/batches.js` | Batch list, work queues, batch detail, QR label |
| `js/admin.js` | Users (create, role, activate, reset password, unlock) and audit log |
| `js/public.js` | Public trace page (no login) |
| `js/actions.js` | Step forms and click handling |
| `fonts/` | Poppins, self-hosted (the CSP allows no outside fonts) |
| `js/main.js` | Start-up, idle sign-out |
| `tests/` | Tests for login, refresh, each step call, menu and stage rules |
| `ci.yml` | Frontend CI/CD pipeline (not active yet: GitHub only runs workflows in the repo-root `.github/workflows/`, and Pages hosting is undecided) |
| `deploy/security-headers.conf` | Server security headers |
| `docs/` | Architecture, data flow, security, data protection |

## Requirements checklist
| Requirement | Status |
|---|---|
| Log in | Done against the real API. Accounts are made by an admin (no public sign-up) |
| Dark mode, collapsible menu, accessibility | Done (unchanged). Lighthouse runs in CI |
| 2FA, change password, unlock | Done. Forced password change on first login/reset, a Security page for 2FA (warn-only reminder for staff roles), and admin reset-password/unlock from the Users page. See `../docs/USER-GUIDE.md` |
| JWT | RS256 access token (15 min) kept in memory. Refresh token is an httpOnly cookie. On page load the app calls `/api/auth/refresh` |
| Lockout | The server locks after 5 wrong passwords for 15 minutes. The screen shows the server's message |
| Client orders | Client places an order directly (variety, quantity, unit, date), can cancel it while Open, and confirms delivery. No approval step |
| Batch flow | Harvested, Processed, InTransit, Received, Sorting, Passed or Failed, Packed, Stored, Exported, Delivered. One form or button per step |
| RBAC | Menu, page guard and the server. The server is the real check |
| CI/CD | Tests, Lighthouse, then deploy to GitHub Pages from `main`. **Deployment target not agreed yet, see below** |
| DPO, architecture, data flow docs | `docs/` (updated) |
| ARTEX | [artex.lol](https://artex.lol) is an autonomous pentesting console for AI security agents, used during grading. No app change needed for it specifically — see the Security notes above and `docs/openapi.json` for what it has to work with |

## Open points (need the team)
- **Where to host.** The refresh cookie only works when the app and the API share a site (for example `app.example.com` and `api.example.com`). From `github.io` calling another domain, refresh fails silently and every reload logs the user out. The CI job that deploys to GitHub Pages stays as it was until this is decided.
- **2FA, change password, admin reset, unlock:** built — see `../docs/USER-GUIDE.md` and `../docs/USER-FLOWS.md`.
- **Sign-up:** dropped for now. Admins create Client accounts.
- **Brand name** is one constant (`BRAND` in `js/data.js`).
