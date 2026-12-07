# Security notes

| Topic | What is done | Who finishes it |
|---|---|---|
| Authentication | Username and password against the API, no role picker, the server's error text | Server: hashing, rate limit (done) |
| Lockout | Server locks an account for 15 minutes after 5 wrong passwords (the login screen shows the server's message, status 401 or 429) | Done on the server |
| 2FA | TOTP, user-controlled (Security page). Warn-only reminder for Admin/Producer/Inspector/Warehouse; not enforced server-side, never shown for Client | Done |
| Forced password change | Admin-created or admin-reset accounts must change their password before using anything else (`403` on every other endpoint until they do) | Done on the server |
| Account lockout recovery | Admin can clear a lockout early from the Users page (`POST /api/users/{id}/unlock`) | Done |
| JWT | RS256, 15 minutes, in memory only. No secret or signing code in the front end | Server signs and keeps the key |
| Refresh | httpOnly, SameSite=Strict cookie. Rotated on every use; reuse ends all sessions | Hosting must be same-site |
| RBAC | Menu and page guard for comfort; the API enforces roles | Done on the server |
| Encryption in transit | The API address must start with `https://`. Headers in `deploy/security-headers.conf` (HSTS, CSP with the API in `connect-src`) | DevOps: TLS certificate |
| Encryption at rest | Server database | Dev 2 |
| XSS | All text is escaped before it is drawn. CSP blocks other scripts | Keep it that way in new pages |
| CORS | The API refuses origins not on its allowed list | Send Dev 2 the exact origins |
| Sessions | Auto sign-out after 5 minutes idle (calls `/api/auth/logout`) | |

## Known limits
- Reading the role from the token only decides what to show. The server decides what is allowed.
- A refresh across sites (for example `github.io` to another domain) fails because of `SameSite=Strict`. Host both on one site.
