# Data protection (for the Data Protection Officer)

Fill in the placeholders in [brackets]. Check the legal points with your teacher or the real DPO.

- **Data Protection Officer:** [name, email, phone]
- **Personal data used:** username, display name, role, order and batch records linked to a person or company. No passwords in the browser.
- **Purpose:** to let people sign in and track their own coffee orders and batches.
- **Legal basis:** [for example, contract or legitimate interest]
- **Who can see it:** only the roles in the RBAC table (`docs/DATA_FLOW.md`). Clients see only their own orders.
- **Retention:** [for example, delete accounts 12 months after the last order]
- **Data subject rights:** access, correction, deletion, objection. Contact the DPO. [response time]
- **Breach plan:** tell the DPO at once; the DPO decides about telling the regulator and affected people. Rwanda's data protection law (Law No 058/2021) has deadlines, so check the current text.
- **Privacy by design:** no tracking, no external requests, only the light/dark choice is saved in the browser, the refresh token is an httpOnly cookie, least-privilege roles, encryption in transit and at rest (see `docs/SECURITY.md`).
