# Data flow

## Sign in, refresh and a request
```mermaid
sequenceDiagram
  participant U as User
  participant UI as Login screen
  participant API as TraceLinq API
  U->>UI: username and password
  UI->>API: POST /api/auth/login
  alt account has 2FA on
    API-->>UI: mfaToken ticket (no real tokens yet)
    U->>UI: 6-digit code from authenticator app
    UI->>API: POST /api/auth/login/2fa (ticket + code)
    API-->>UI: access token (RS256, 15 min) + httpOnly refresh cookie
  else 2FA off
    API-->>UI: access token (RS256, 15 min) + httpOnly refresh cookie
  end
  Note over UI,API: pwd_change claim set: UI shows forced "change your password" screen; only /api/auth/me and /api/auth/change-password work until it's cleared
  U->>UI: open a page
  UI->>API: GET /api/orders (Bearer token)
  API-->>UI: only the data this role may see
  Note over UI,API: token near its end, or a 401: POST /api/auth/refresh (cookie), then retry once
  Note over UI,API: page reload: POST /api/auth/refresh gets a new token without asking for the password
```

## Batch statuses
Harvested, Processed, InTransit, Received, Sorting, Passed, Packed, Stored, Exported, Delivered. Failed is final and only comes from grading at Sorting.

| Status now | Next step | Who | Needs |
|---|---|---|---|
| Harvested | Record processing | Producer | method (Wet/Dry), dates, output weight, moisture %, facility |
| Processed | Send in transit | Producer | moisture 9.0 to 12.5 %, otherwise the server refuses with a message |
| InTransit | Mark received | Warehouse | |
| Received | Start sorting | Inspector | |
| Sorting | Grade | Inspector | result Passed or Failed, grade, remarks |
| Passed | Pack | Warehouse | |
| Packed | Store | Warehouse | a location from `/api/locations` |
| Stored | Export | Warehouse | |
| Exported | Deliver | Warehouse | |

## Orders
The client places an order (variety, quantity, unit, date). A producer registers one or more batches against it (`POST /api/batches` with the order id). The order becomes Fulfilling, then Completed when every batch is delivered.

| Who | May see / do |
|---|---|
| Client | Place orders, cancel an Open order, confirm delivery, see own orders |
| Producer | Register batches, processing, transit |
| Inspector | Start sorting and grade batches |
| Warehouse | Receive, pack, store, export, deliver |
| Admin | See all orders, create and manage accounts |

## Where data lives
| Data | Place |
|---|---|
| Access token | Browser memory only. Gone on reload; the cookie gets a new one |
| Refresh token | httpOnly cookie. JavaScript cannot read it. The server stores only its hash |
| Passwords | Never stored in the browser. Server stores hashes |
| Orders, batches, users | Server database |
| Light/dark choice | Browser localStorage (not personal data) |
