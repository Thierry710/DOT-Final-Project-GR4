# System architecture

```mermaid
flowchart LR
  U[User in browser] --> UI[Screens: login, shell, pages]
  UI --> R[rbac.js: menu and step table]
  UI --> A[api.js: every request]
  A --> T[auth.js: access token in memory]
  A -->|HTTPS, cookie + bearer token| B[TraceLinq API]
  B --> D[(Database, encrypted at rest)]
```

## Layers and why they are separate
- **Screens** draw things and never decide who is allowed to do what.
- **RBAC rules** hold the menu and the `STEPS` table (who does each batch step, which form, which endpoint) in one place.
- **API layer** is the only code that touches the network. Endpoint URLs are in one table (`EP`); the shape of server JSON is converted in `toOrder` / `toBatch`. Both follow `docs/openapi.json`.
- **Auth** owns the token. No other file reads or stores it.

## Trust rule
The browser can be changed by the user, so hiding a menu link is only for comfort. The API checks the token and the role on every request (and refuses a token whose account was deactivated or whose role changed).

## Hosting rule
The refresh cookie is `SameSite=Strict`, path `/api/auth`. The front end and the API must be on the same site, and the API must list the front end's exact origin and allow credentials.
