# TraceLinq API reference

For the frontend developers. Everything here matches the code in `TraceLinq.Api`. If Swagger (`/swagger`) and this page ever disagree, Swagger is generated from the code, so trust Swagger and tell Dev 2.

- **Base URL (local):** `http://localhost:5295`
- **Format:** JSON in and out, property names in `camelCase`, enums as **names** (`"Harvested"`, never numbers).
- **Dates:** `yyyy-MM-dd` for dates (`harvestDate`). Timestamps (`occurredAt`, `createdAt`, `expiresAt` ...) are **UTC and always end in `Z`**, for example `2026-12-05T14:21:58.123Z`. Parse them as UTC and show them in the viewer's own time zone (in JavaScript, `new Date(value)` does this). Dates without a time are never shifted.
- **IDs:** batch ids are strings like `BT-20261205-001`; order and user ids are integers.

## Contents
1. [Signing in](#1-signing-in)
2. [Roles](#2-roles)
3. [The batch lifecycle](#3-the-batch-lifecycle)
4. [Errors](#4-errors)
5. [Auth endpoints](#5-auth-endpoints)
6. [Order endpoints](#6-order-endpoints)
7. [Batch endpoints](#7-batch-endpoints)
8. [Public trace](#8-public-trace)
9. [Admin endpoints](#9-admin-endpoints)
10. [Enums and limits](#10-enums-and-limits)
11. [Notes for the frontend](#11-notes-for-the-frontend)

---

## 1. Signing in

1. `POST /api/auth/login` with a username and password. The response body has an **access token** (a JWT, valid 15 minutes). The same response sets a **refresh cookie** (`refresh_token`).
2. Send the access token on every request: `Authorization: Bearer <accessToken>`. Keep it in memory only.
3. Shortly before it expires, call `POST /api/auth/refresh` (no body, no `Authorization` header, the browser sends the cookie). You get a new access token and a new cookie. **Each refresh token works once.**
4. `POST /api/auth/logout` ends the session.

Things the server does that you should expect:
- **Lockout:** 5 wrong passwords in a row lock that account for 15 minutes. While locked, even the right password gets the same `401` as a wrong one.
- **Live checks:** on every request the server confirms the account still exists, is active, and still has the role in the token. If an admin deactivates a user or changes their role, their very next request gets `401`, even though the token has not expired. On `401`, try one refresh; if that also fails, send the user to the login screen.
- **Rate limits** (per IP, per 60 seconds): login 5, refresh 20, public trace 30. A blocked request gets `429` with a `Retry-After` header (seconds).

## 2. Roles

`Admin`, `Producer`, `Inspector`, `Warehouse`, `Client`. "Staff" below means the first four.

| Role | Can do |
|---|---|
| Client | Place and cancel orders, see their own orders and their batches' progress, confirm delivery |
| Producer | Register batches, record processing, send a batch in transit (own batches only) |
| Inspector | Start sorting, pass or fail a batch |
| Warehouse | Receive, pack, store, export, deliver; send in transit |
| Admin | Everything an admin-only endpoint offers (users, audit log), export, deliver, cancel any open order |

A **Client token gets `403` on every staff endpoint** (`/api/batches`, `/api/locations`). A client only ever uses `/api/orders`.

## 3. The batch lifecycle

```
Harvested -> Processed -> InTransit -> Received -> Sorting -> Passed -> Packed -> Stored -> Exported -> Delivered
                                                          \-> Failed   (final)
```

| Step (endpoint) | From -> To | Who | What it records |
|---|---|---|---|
| `POST /api/batches` | -> Harvested | Producer | The batch, linked to an order |
| `POST /api/batches/{id}/processing` | Harvested -> Processed | Producer (owner) | Processing record (method, dates, weight, moisture) |
| `POST /api/batches/{id}/transit` | Processed -> InTransit | Producer (owner) or Warehouse | Refused if moisture is outside 9.0% to 12.5% |
| `POST /api/batches/{id}/receive` | InTransit -> Received | Warehouse | |
| `POST /api/batches/{id}/sorting` | Received -> Sorting | Inspector | |
| `POST /api/batches/{id}/inspection` | Sorting -> Passed or Failed | Inspector | Quality check (result, grade, remarks). **Failed is final** |
| `POST /api/batches/{id}/pack` | Passed -> Packed | Warehouse | |
| `POST /api/batches/{id}/store` | Packed -> Stored | Warehouse | Storage location and time |
| `POST /api/batches/{id}/export` | Stored -> Exported | Warehouse or Admin | Closes the storage record |
| `POST /api/batches/{id}/deliver` | Exported -> Delivered | Warehouse or Admin | |
| `POST /api/orders/{orderId}/batches/{batchId}/delivery` | Exported -> Delivered | Client (owner) or Admin | Same step, confirmed by the client |

The server checks the order of steps on every request: skipping a step gets `409`. Every step adds one entry to the batch's `timeline`.

**Order status** follows from its batches: `Open` (no batches yet) -> `Fulfilling` (first batch registered) -> `Completed` (every batch that did not fail is delivered). `Cancelled` is only possible from `Open`. A cancelled or completed order accepts no new batches.

## 4. Errors

| Code | Meaning | Body |
|---|---|---|
| 400 | The request is invalid | Validation problem, names the fields (see below) |
| 401 | No token, bad or expired token, account deactivated or role changed, or wrong login | Empty for a bad token; a problem for login/refresh |
| 403 | Signed in, but the wrong role for this endpoint | Empty |
| 404 | Not found, **or not yours** (another client's order, another producer's batch) | Problem |
| 409 | Valid request, wrong state (skipped step, already done, duplicate username, moisture out of range) | Problem |
| 429 | Rate limited | Empty, with `Retry-After` |

Problem (404, 409, login 401):
```json
{ "type": "https://tools.ietf.org/html/rfc9110#section-15.5.10", "title": "Batch BT-20261205-001 cannot be packed because its status is Harvested.", "status": 409, "traceId": "00-..." }
```
Show `title` to the user; it is written to be readable.

Validation problem (400), `errors` is keyed by field name:
```json
{ "title": "One or more validation errors occurred.", "status": 400,
  "errors": { "Unit": ["Please choose a unit from the list."] } }
```
Field names come back in PascalCase from our own checks (`Unit`, `HarvestDate`) and as `$.variety` when the JSON itself is bad (an unknown enum name, a wrong type). Match them case-insensitively.

---

## 5. Auth endpoints

### `POST /api/auth/login`
Anyone. Rate limited.
```json
{ "username": "producer1", "password": "Pass@123" }
```
`200`, account without two-factor on:
```json
{ "accessToken": "eyJ...", "expiresAt": "2026-12-05T14:36:00Z",
  "user": { "userId": 2, "username": "producer1", "fullName": "Jean Producer", "role": "Producer", "mustChangePassword": false, "twoFactorEnabled": false },
  "requiresTwoFactor": false, "mfaToken": null }
```
`200`, account with two-factor on: `accessToken`, `expiresAt` and `user` are `null`, `requiresTwoFactor` is `true`, and `mfaToken` is a short-lived ticket (5 minutes) to send to `login/2fa` along with the code. No cookie is set yet in this case.

Also sets the cookie `refresh_token` (HttpOnly, SameSite=Strict, path `/api/auth`, 7 days) once the login is fully complete. `401` for a wrong username or password, a deactivated account, or a locked account (all identical).

### `POST /api/auth/login/2fa`
Anyone, with a valid `mfaToken` from `login`. Rate limited.
```json
{ "mfaToken": "...", "code": "123456" }
```
`200`: same shape as a normal successful login (`requiresTwoFactor: false`, tokens set, cookie set). `401` for a wrong code or an unknown, expired or already-used ticket. The ticket is single-use either way.

### `POST /api/auth/refresh`
No body. Needs the cookie (send requests with credentials). `200` returns the same shape as login and replaces the cookie. `401` if there is no cookie, or the token is unknown, expired or already used. Reusing a used token is treated as theft and ends **all** sessions of that account.

### `POST /api/auth/logout`
No body. `204`. Revokes the refresh token and clears the cookie. Always safe to call.

### `GET /api/auth/me`
Signed in. `200`: `{ "userId": 2, "username": "producer1", "fullName": "Jean Producer", "role": "Producer", "mustChangePassword": false, "twoFactorEnabled": false }`.

### `POST /api/auth/change-password`
Signed in. `{ "currentPassword": "Pass@123", "newPassword": "NewSecret456" }`. `200`: a fresh `LoginResponse`, same shape as `login` — a new access token and refresh cookie for **this** device. `400` if the current password is wrong or the new one doesn't meet the rules (at least 8 characters, a letter and a digit). Clears `mustChangePassword` if it was set, and revokes every other refresh token (every other session signs out). Adopt the returned access token immediately: the old one still carries whatever `pwd_change` claim it was issued with and keeps getting `403` from everything except this endpoint and `me` until it would otherwise expire. This is the one endpoint (along with `me`) still reachable while `mustChangePassword` is true; every other endpoint returns `403` until the password is changed.

### `POST /api/auth/2fa/setup`
Signed in. No body. `200`: `{ "secret": "BASE32SECRET...", "otpAuthUri": "otpauth://totp/TraceLinq:producer1?secret=...&issuer=TraceLinq" }`. Generates a new secret each call; it is not saved as the account's secret until `2fa/enable` confirms it with a code.

### `POST /api/auth/2fa/enable`
Signed in. `{ "code": "123456" }`, the 6-digit code for the secret `2fa/setup` just returned. `204` on success (`twoFactorEnabled` becomes `true`). `400` for a wrong code.

### `POST /api/auth/2fa/disable`
Signed in. `{ "password": "Pass@123" }` — the account password, not a code. `204` on success. `400` for a wrong password.

**Accounts an admin creates, or whose password an admin resets, start with `mustChangePassword: true`.** The JWT carries this as a `pwd_change` claim (`"1"` when true, absent otherwise) so the frontend can read it from the token too, without waiting for `me`.

---

## 6. Order endpoints

All need a token.

### `GET /api/orders`
Query: `status` (`Open|Fulfilling|Completed|Cancelled`), `page` (from 1), `pageSize` (1 to 100, default 20). A **client sees only their own orders**; staff see all. Newest first.
```json
{ "items": [ { "orderId": 7, "clientId": 6, "clientName": "Global Roasters Ltd", "variety": "Arabica",
               "quantity": 500, "unit": "kg", "requestedDate": "2027-01-31", "status": "Fulfilling",
               "batchCount": 2, "createdAt": "2026-12-05T10:00:00" } ],
  "page": 1, "pageSize": 20, "totalCount": 1 }
```

### `GET /api/orders/{id}`
An order with the progress of each batch. `404` for another client's order. **This is the client's progress screen.**
```json
{ "orderId": 7, "clientId": 6, "clientName": "Global Roasters Ltd", "variety": "Arabica", "quantity": 500,
  "unit": "kg", "requestedDate": "2027-01-31", "status": "Fulfilling", "createdAt": "2026-12-05T10:00:00",
  "batches": [ { "batchId": "BT-20261205-001", "variety": "Arabica", "quantity": 200, "unit": "kg",
                 "originLocation": "Musanze", "status": "Exported",
                 "timeline": [ { "status": "Harvested", "occurredAt": "2026-12-05T10:05:00" },
                               { "status": "Processed", "occurredAt": "2026-12-05T10:20:00" } ] } ] }
```
A client's view never includes inspector remarks, staff names or storage details.

### `POST /api/orders`
**Client only.**
```json
{ "variety": "Arabica", "quantity": 500, "unit": "kg", "requestedDate": "2027-01-31" }
```
`201` with the order (status `Open`, no batches) and a `Location` header. `400` for an unknown variety, a quantity that is not above 0 or has more than 2 decimals, a unit not in the list, or a requested date in the past.

### `POST /api/orders/{id}/cancel`
Client (owner) or Admin. No body. `200` with the order. `409` unless the order is `Open`.

### `POST /api/orders/{id}/batches/{batchId}/delivery`
Client (owner) or Admin. No body. Confirms a batch arrived (`Exported` -> `Delivered`). `200` with the order (it becomes `Completed` once all its batches are delivered). `404` if the order is not theirs or the batch is not in that order. `409` if the batch is not `Exported`.

---

## 7. Batch endpoints

**Staff only** (a client gets `403`). All return the batch detail below unless stated.

### Batch detail (returned by every step and by `GET /api/batches/{id}`)
```json
{ "batchId": "BT-20261205-001", "variety": "Arabica", "quantity": 200, "unit": "kg",
  "originLocation": "Musanze", "harvestDate": "2026-11-25", "status": "Stored",
  "producerId": 2, "producerName": "Jean Producer", "orderId": 7, "createdAt": "2026-12-05T10:05:00",
  "processing": { "method": "Wet", "startDate": "2026-11-26", "endDate": "2026-12-01", "outputWeight": 180,
                  "moisturePercent": 11.5, "facility": "Musanze Washing Station" },
  "qualityCheck": { "result": "Passed", "grade": "AA", "remarks": "Clean cup",
                    "inspectorName": "Alice Inspector", "checkedAt": "2026-12-05T11:00:00" },
  "storage": { "storageLocation": "Section A, Shelf 1", "storedAt": "2026-12-05T11:30:00",
               "dispatchedAt": null, "operatorName": "Eric Warehouse" },
  "timeline": [ { "status": "Harvested", "occurredAt": "2026-12-05T10:05:00", "userName": "Jean Producer", "notes": null } ] }
```
`processing`, `qualityCheck` and `storage` are `null` until that step has happened.

### `GET /api/batches`
Query: `status` (any batch status), `page`, `pageSize` (max 100). A producer sees only their own. Returns a page of summaries (`batchId, variety, quantity, unit, originLocation, harvestDate, status, producerId, producerName, orderId, createdAt`).
- **Inspector's sorting queue:** `?status=Received`.
- **Warehouse queues:** `?status=InTransit` (to receive), `?status=Passed` (to pack), `?status=Packed` (to store), `?status=Stored` (to export), `?status=Exported` (to deliver).

### `GET /api/batches/{id}`
The detail above. `404` if it does not exist or (for a producer) belongs to someone else.

### `POST /api/batches`  (Producer)
```json
{ "variety": "Arabica", "quantity": 200, "unit": "kg", "originLocation": "Musanze",
  "harvestDate": "2026-11-25", "orderId": 7 }
```
`201` with the detail (status `Harvested`) and a `Location` header. `orderId` is **required** and must be an order that is `Open` or `Fulfilling`. The first batch moves its order to `Fulfilling`.

### `POST /api/batches/{id}/processing`  (Producer, owner)
```json
{ "method": "Wet", "startDate": "2026-11-26", "endDate": "2026-12-01", "outputWeight": 180,
  "moisturePercent": 11.5, "facility": "Musanze Washing Station" }
```
`endDate` is optional. Start cannot be before the harvest date or in the future; end cannot be before the start. Moisture is 0 to 100 with at most 2 decimals. `409` unless the batch is `Harvested`.

### `POST /api/batches/{id}/transit`  (Producer owner, or Warehouse)
No body. `409` unless `Processed`, **and `409` if the recorded moisture is outside 9.0% to 12.5%** (the message says the reading and the range, so show it to the user).

### `POST /api/batches/{id}/receive`  (Warehouse)  and  `/sorting`  (Inspector)  and  `/pack`  (Warehouse)
No body. Move `InTransit -> Received`, `Received -> Sorting`, `Passed -> Packed`. `409` from any other status.

### `POST /api/batches/{id}/inspection`  (Inspector)
```json
{ "result": "Passed", "grade": "AA", "remarks": "Clean cup" }
```
`result` is `Passed` or `Failed`. `grade` is optional (max 10). `remarks` (max 300) is **required when `Failed`**. Failed batches are final: they can never be packed, stored or exported, and the decision cannot be changed. `409` unless `Sorting`.

### `POST /api/batches/{id}/store`  (Warehouse)
```json
{ "locationName": "Section A, Shelf 1" }
```
The name must come from `GET /api/locations`. `409` unless `Packed`.

### `POST /api/batches/{id}/export`  (Warehouse or Admin)  and  `/deliver`  (Warehouse or Admin)
No body. `Stored -> Exported`, `Exported -> Delivered`.

### `GET /api/locations`
Staff. `[ { "locationId": 1, "locationName": "Section A, Shelf 1" } ]`, alphabetical.

---

## 8. Public trace

### `GET /api/trace/{batchId}`
**No login.** Rate limited (30 per minute per IP). This is what the QR code on a batch label opens. `404` for an unknown id.
```json
{ "batchId": "BT-20261205-001", "variety": "Arabica", "quantity": 200, "unit": "kg",
  "originLocation": "Musanze", "harvestDate": "2026-11-25", "status": "Exported",
  "qualityResult": "Passed", "checkedAt": "2026-12-05T11:00:00", "storageLocation": "Section A, Shelf 1",
  "timeline": [ { "status": "Harvested", "occurredAt": "2026-12-05T10:05:00" } ] }
```
It never contains staff names, remarks, grades or internal notes.

---

## 9. Admin endpoints

**Admin only** (anyone else gets `403`).

### `GET /api/users`
Query: `role`, `isActive` (`true|false`), `page`, `pageSize`. Alphabetical by username.
```json
{ "items": [ { "userId": 1, "username": "admin", "fullName": "System Admin", "role": "Admin",
               "isActive": true, "createdAt": "2026-12-01T09:00:00", "mustChangePassword": false, "twoFactorEnabled": false } ], "page": 1, "pageSize": 20, "totalCount": 1 }
```
Never includes password hashes or 2FA secrets.

### `GET /api/users/{id}`
One account, same shape. `404` if unknown.

### `POST /api/users`
Creates any role, including `Client`.
```json
{ "username": "new.client", "fullName": "New Client", "password": "Secret123", "role": "Client" }
```
`201` with the account. Username: 3 to 50 characters, letters, digits, `.`, `-`, `_`; unique regardless of letter case (`409` if taken). Password: at least 8 characters with a letter and a digit. The new account starts with `mustChangePassword: true`: it must change the password it was created with before it can use any other endpoint.

### `PUT /api/users/{id}/role`
`{ "role": "Inspector" }`. `409` if it is your own account or the role is unchanged. Their refresh tokens are revoked and their old access token stops working immediately.

### `POST /api/users/{id}/deactivate`  and  `POST /api/users/{id}/activate`
No body. `409` if it is your own account or nothing would change. A deactivated user is locked out on their next request, and cannot sign in.

### `POST /api/users/{id}/reset-password`
No body. `200`: `{ "temporaryPassword": "..." }` — a random password, returned once and never stored or shown again; share it with the account holder yourself. Also sets `mustChangePassword: true` on the account, so they are forced to replace it on their next sign-in.

### `POST /api/users/{id}/unlock`
No body. Clears a lockout so the account can sign in again immediately. `409` if the account is not currently locked out.

### `GET /api/audit-logs`
Query: `userId`, `batchId`, `page`, `pageSize`. Newest first. Account changes, logins, lockouts, token reuse, rejected batches.
```json
{ "items": [ { "logId": 12, "userId": 1, "userName": "admin",
               "action": "Role changed: pat Producer -> Inspector", "batchId": null,
               "createdAt": "2026-12-05T14:00:00" } ], "page": 1, "pageSize": 20, "totalCount": 1 }
```

---

## 10. Enums and limits

| Enum | Values |
|---|---|
| `role` | `Admin`, `Producer`, `Inspector`, `Warehouse`, `Client` |
| `BatchStatus` | `Harvested`, `Processed`, `InTransit`, `Received`, `Sorting`, `Passed`, `Failed`, `Packed`, `Stored`, `Exported`, `Delivered` |
| `OrderStatus` | `Open`, `Fulfilling`, `Completed`, `Cancelled` |
| `variety` | `Bourbon`, `Caturra`, `Catuai`, `Typica`, `Arabica`, `Robusta`, `Other` |
| `method` | `Wet`, `Dry` |
| `result` | `Passed`, `Failed` |

| Field | Rule |
|---|---|
| `quantity`, `outputWeight` | above 0, at most 2 decimals, at most 1,000,000,000 |
| `unit` | exactly one of `kg`, `t`, `L`, `bags`, `crates`, `pieces` (case-sensitive) |
| `moisturePercent` | 0 to 100, at most 2 decimals; must be 9.0 to 12.5 to go in transit |
| `originLocation`, `facility` | up to 150 characters |
| `grade` | up to 10 characters |
| `remarks` | up to 300 characters |
| `pageSize` | 1 to 100 (larger values are capped) |

## 11. Notes for the frontend

- **CORS:** the API only answers browsers whose origin is listed in its `Cors:AllowedOrigins` setting, and it allows credentials. Tell Dev 2 the exact origin(s) (scheme, host and port, no trailing slash), for local development and for the deployed site.
- **Refresh cookie:** it is `SameSite=Strict`, scoped to `/api/auth`, and `Secure` over HTTPS. Call `refresh` and `logout` with credentials (`fetch(..., { credentials: "include" })` or Axios `withCredentials: true`). With `Strict`, the browser only sends it when the frontend and the API are on the **same site** (for example `app.example.com` and `api.example.com`). If they will be on unrelated domains (for example a `github.io` page calling an API on another domain), the cookie will not be sent, and this needs a change on the server first. Decide this before deploying.
- **Content-Security-Policy:** `connect-src` in the frontend's headers must include the API's `https://` address.
- **Keep the token out of storage:** hold the access token in a variable, not `localStorage`. The refresh cookie is what survives a page reload: on app start, call `refresh` to get a token.
- **Not built yet:** document upload and download, and a separate stage-events endpoint (the timeline is already in the order and batch responses).
