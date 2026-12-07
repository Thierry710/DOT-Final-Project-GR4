# TraceLinq User Guide: Accounts, Passwords and Two-Factor Login

This covers how accounts are created, how to sign in, and how password resets and
two-factor authentication (2FA) work. For the API shapes behind all of this, see
[API.md](API.md#5-auth-endpoints).

## 1. Sample accounts (local development only)

A fresh development database is seeded with one account per role. All of them share the

same starting password.

| Username | Role | Forced password change on first login? |
|---|---|---|
| `admin` | Admin | **Yes** — change it before doing anything else |
| `producer1` | Producer | No |
| `inspector1` | Inspector | No |
| `warehouse1` | Warehouse | No |
| `client1` | Client | No |

The admin account is deliberately not left usable with its seeded password, even in
development — it's the one account that can create every other account, so it gets the
same forced-change treatment section 2 describes. The other four are sample/demo
accounts meant to be usable immediately, so they skip it.


**Password for all of them: `Pass@123`**

The login screen itself offers these as one-click buttons ("sample accounts") when it's
opened from `localhost` — see `SHOW_DEMO_LOGINS` in `frontend/js/config.js`. They don't
exist outside a seeded development database; there is no such thing as a global default
password for a real deployment.

## 2. How a real account gets created

Only an Admin can create an account (`POST /api/users`, or the "Users" page in the
frontend). The admin sets a temporary password when creating it.

**That account is immediately flagged `mustChangePassword: true`.** The person can sign
in with the temporary password, but every other part of the app is blocked (`403`) until
they change it — the only two things reachable in that state are `GET /api/auth/me` and
`POST /api/auth/change-password`. In the frontend, this shows up automatically as a
full-screen "Change your password" step right after login, before the person can reach
anything else.

Once they submit a new password, the flag clears and the app opens normally.

## 3. Resetting a forgotten password

An admin can reset anyone's password from the Users page (`POST
/api/users/{id}/reset-password`). The server generates a new random temporary password
and returns it **once** — it is never stored in plain text or shown again, so the admin
must copy it immediately and hand it to the account holder directly (in person or over a
secure channel, not email in plain text).

This also sets `mustChangePassword: true` again, so the same forced-change screen shows
up the next time that person signs in — exactly like a brand-new account.

## 4. Two-factor authentication (2FA)


2FA is off by default for every account. Each signed-in user turns it on for themselves
from the **Security** page (in the sidebar menu, under every role) — there is no
admin-side "turn it on for someone else."

**Admin, Producer, Inspector and Warehouse accounts are expected to have it on.** This
is a reminder, not an enforced requirement: an account in one of those roles that
hasn't enabled 2FA sees a dismissible banner in the app pointing at the Security page,
but nothing is actually blocked server-side — unlike the forced password change in
section 2, logging in and using the app works exactly the same either way. Client
accounts never see this reminder; 2FA is purely optional for them.


### Turning it on
1. Open **Security** → "Turn on two-factor authentication".
2. A QR code appears. Scan it with an authenticator app (Google Authenticator, Authy, or
   anything else that supports standard TOTP — this isn't tied to one specific app).
   Can't scan it? The same secret is shown as text underneath, to type in by hand.
3. Enter the 6-digit code the app is showing, and confirm.

From then on, logging in is a two-step process: username + password first, then the
current 6-digit code from the app.

### Turning it off
Open **Security** → "Turn off two-factor authentication" and enter your account
password (not a 2FA code — turning it off is deliberately not itself protected by the
thing being turned off).

### If someone loses their authenticator app
There is no recovery-code mechanism yet. An admin cannot turn off 2FA on someone else's
behalf through the UI. The only way back in today is for an admin to reset that
person's password (section 3) and, separately, clear `TwoFactorEnabled`/
`TwoFactorSecret` directly in the database. This is a known gap — see
[API.md §11](API.md#11-notes-for-the-frontend) for what else is "not built yet."

## 5. Lockouts

Five wrong passwords in a row lock an account for 15 minutes — the right password gets
refused too while locked, identically to a wrong one, so a login failure doesn't reveal
whether the account exists. An admin can lift a lockout early from the Users page
(`POST /api/users/{id}/unlock`).

## 6. Quick reference

| Situation | What happens |
|---|---|
| Sample/seeded account | No forced change, no 2FA. Password `Pass@123`. |
| Admin creates a new account | Forced password change on first login. 2FA off until the user turns it on. |
| Admin resets a password | Forced password change again, same as a brand-new account. |
| User turns on 2FA | Login becomes password + 6-digit code from then on. |
| User turns off 2FA | Requires the account password to confirm, not a code. |
| 5 wrong passwords | Account locked 15 minutes, or until an admin unlocks it. |
