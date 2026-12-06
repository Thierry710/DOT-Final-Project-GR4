# Reply to Dev 2 (frontend switch to the real API)

Hi Dev 2, thanks, this was clear. I switched the frontend to the real API using your message, your API tests and `docs/openapi.json`. Unit tests pass (24) and every role's pages load in a browser against a stubbed API with no errors. I have not yet run it against your live API.

**1. Stages: done.** The 11 real statuses; Roasted is gone. Failed is shown as final after Sorting.

**2. Requests -> Orders: done.** The Requests page and the approval step are removed. The client has "Place an order" (variety list from your enum, quantity above 0, unit, date), can cancel an Open order and can confirm delivery. The producer registers batches (`POST /api/batches`, with variety and unit taken from the order) for Open or Fulfilling orders. Order progress comes from `GET /api/orders/{id}`.

**3. One button per step: done.** `processing` (Wet/Dry, dates, output weight, moisture, facility), `transit`, `receive`, `sorting` and `inspection` (Passed/Failed, grade, remarks) by the inspector, `pack`, `store` (`locationName` from `/api/locations`), `export`, `deliver`. The moisture refusal message from the 409 is shown as is.

**4. Login and sessions: done.** `MOCK_SECRET` and the signing code are gone. The access token stays in memory. Refresh runs on page load and after a 401, and logout is called with credentials included. Seeded accounts and `Pass@123` are in the README.

**5. Decisions**
- **2FA:** the OpenAPI has no 2FA endpoint at all, so I removed the code step. I can add TOTP later if you add the endpoints, or email codes if we agree an email column and who sends mail.
- **Sign-up:** removed. Admins create accounts on the Users page, which can also activate and deactivate accounts.

**6. Deployment: still open.** I have not changed the GitHub Pages job, only added a warning in `ci.yml`. We need the app and the API on one site because of `SameSite=Strict`.

**What I need from you**
1. The API address and port for local dev (I assumed `http://localhost:5000`), and CORS with credentials allowed for my origin. I will send my exact origin once I know my port; for now it is `http://localhost:<port>` with `localhost` (not `127.0.0.1`) on both sides.
2. Where each of us hosts.
3. Does `GET /api/batches` work for the Inspector and Warehouse roles? I assumed yes, and that a Client only uses orders. I also assumed Producer can send in transit (the spec does not say who).

**Not built yet:** audit log page, change role, public trace page. All are in the spec, so I can add them if wanted.
