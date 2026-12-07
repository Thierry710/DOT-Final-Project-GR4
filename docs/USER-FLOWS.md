# User stories and flows

How each role actually uses TraceLinq, end to end. For the API behind these flows see
[API.md](API.md); for account/password/2FA mechanics see [USER-GUIDE.md](USER-GUIDE.md).

## Roles

- **Admin** — creates and manages accounts, resolves lockouts, watches the audit log.
- **Producer** — registers batches against open orders, records processing, sends batches in transit.
- **Inspector** — moves batches into sorting and records the pass/fail inspection.
- **Warehouse** — receives, packs, stores and exports batches, and can confirm delivery.
- **Client** — places orders and confirms delivery of their own batches.

## Account lifecycle (every role)

**As an Admin, I want to create accounts for my team, so that each person signs in with their own credentials.**
1. Admin opens Users → "Create an account", sets username, full name, role and a temporary password.
2. The account is created with `mustChangePassword: true`.
3. The new person signs in with the temporary password. The app immediately shows a full-screen "Change your password" step — nothing else is reachable until they submit a new one.
4. Once changed, they land on their normal role dashboard.

**As an Admin, I want to reset a forgotten password, so that a locked-out person can get back in without me knowing their new password.**
1. Admin opens Users, finds the person, clicks "Reset password".
2. Confirms in the dialog. The server returns a one-time temporary password, shown once in a copyable field.
3. Admin copies it and hands it to the person directly (not plain email).
4. That account is flagged `mustChangePassword: true` again — same forced-change screen as a new account on next login.

**As an Admin, I want to unlock an account after too many failed logins, so that a legitimate user isn't stuck waiting 15 minutes.**
1. Five wrong passwords in a row locks the account for 15 minutes; the right password is refused too while locked.
2. Admin opens Users, sees the "Locked" badge next to that account, clicks "Unlock".
3. Confirms in the dialog. The lockout clears immediately and the person can sign in right away.

**As an Admin, Producer, Inspector or Warehouse user, I want to turn on two-factor authentication, so that my account is harder to take over with just a password.**
1. Open Security → "Turn on two-factor authentication".
2. Scan the QR code (or type the secret) into an authenticator app.
3. Enter the 6-digit code to confirm. From then on, login is password + code.
4. Until this is turned on, a dismissible reminder banner appears in the app for these four roles. Nothing is blocked — it's a reminder, not a requirement. Client accounts never see this banner.

**As a Client, I don't want to be bothered with 2FA setup, so that placing orders stays simple.**
- 2FA is available to Client accounts but never nagged about — no reminder banner for this role.

## Order and batch lifecycle

**As a Client, I want to place an order, so that producers know what to harvest and how much.**
1. Client opens "Place an order", picks variety, quantity, unit and a date.
2. Order appears as `Open`. Client can cancel it while it stays `Open`.

**As a Producer, I want to register a batch against an open order, so that I can start tracking it through the pipeline.**
1. Producer opens Orders, picks an open order, registers a new batch (status becomes `Harvested`).
2. Producer records processing (method, dates, output weight, moisture %, facility) — batch moves to `Processed`.
3. Producer sends it in transit — refused if moisture is outside 9.0–12.5%. Batch moves to `InTransit`.

**As a Warehouse user, I want to receive and move a batch through storage, so that it's ready for export.**
1. Warehouse receives the batch (`InTransit` → `Received`).
2. After inspection (below), Warehouse packs (`Passed` → `Packed`), stores it at a location (`Packed` → `Stored`), then exports it (`Stored` → `Exported`).
3. Warehouse (or Admin) marks it delivered, or the Client confirms delivery themselves from the order page (`Exported` → `Delivered`).

**As an Inspector, I want to sort and grade a batch, so that only acceptable coffee moves forward.**
1. Inspector starts sorting (`Received` → `Sorting`).
2. Inspector records the inspection result: pass (optional grade) or fail (remarks required). A failed batch is final.

**As a Client, I want to confirm a batch arrived, so that my order can complete.**
1. From the order page, Client confirms delivery of an exported batch.
2. The order completes once every non-failed batch on it has been delivered.

**As anyone with the QR code, I want to trace a batch's journey, so that I can verify where my coffee came from.**
1. Scan the QR label (or open the trace link) — no login required.
2. See the batch's stage history and times (rate-limited, no staff names or internal remarks).

## Recovery gaps (known, not built)

- No self-service "forgot password" — only an admin can reset one (see above).
- No 2FA recovery code. If someone loses their authenticator app, an admin must reset their password and separately clear the 2FA flag directly in the database — there's no UI for an admin to turn off someone else's 2FA. See [API.md §11](API.md#11-notes-for-the-frontend).
