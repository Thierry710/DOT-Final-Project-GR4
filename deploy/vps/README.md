# smartduka.site demo deploy (temporary - delete tomorrow)

Isolated from everything else on the VPS: own Docker network, own volumes, own directory. No
files or containers belonging to any other project are touched.

## One-time setup on the VPS

```bash
cd /opt
git clone <your repo url> tracelinq
cd tracelinq
git checkout deploy/vps-smartduka
cd deploy/vps

cp .env.example .env
nano .env   # set a real MSSQL_SA_PASSWORD and a DEMO_PASSWORD (the password of the sample accounts)

mkdir -p certs
nano certs/origin.pem   # paste the Cloudflare Origin Certificate
nano certs/origin.key   # paste the Cloudflare Origin private key
```

## Start it

```bash
docker compose up -d --build
docker compose logs -f api   # watch for "Now listening on" and migration/seed lines
```

First boot runs EF migrations and seeds the sample accounts automatically (API runs in
`Development` mode for this demo only - see the comment in `docker-compose.yml` for why).

## Security setup

- **Sample accounts.** The five sample accounts (admin, producer1, inspector1, warehouse1, client1) get
  `DEMO_PASSWORD`. Compose refuses to start without it, because the default password is written in the public
  README and anyone could sign in as admin. **It only applies when the database is first created.** On a
  database that already has users, either wipe it (`docker compose down -v`, then `up -d --build`; fine for
  a throwaway demo) or sign in as admin with the old password, change the admin password under Security, and
  reset each other account under Users.
- **Headers.** nginx sends the security headers from `frontend/deploy/security-headers.conf` (CSP, HSTS, COOP,
  X-Frame-Options and more). HSTS starts at one week; raise it once the site has run clean. If something is blocked
  by the CSP, the browser console names it; send it as `Content-Security-Policy-Report-Only` while testing.
- **Only the app is served.** nginx allows `/`, `index.html`, `css/`, `js/`, `fonts/` and `robots.txt` and
  answers 404 to everything else, so tests, docs, CI files and configs in the mounted `frontend/` folder are not public.
- **Visitor addresses.** Cloudflare is in front, so nginx reads the visitor from `CF-Connecting-IP`, but only for
  connections from the ranges in `snippets/cloudflare-ips.conf` (refresh the list now and then; the command is in the
  file). Restrict port 8443 on the VPS firewall to those same ranges so nothing can reach nginx except through
  Cloudflare. The API trusts forwarded addresses only from private networks (`ForwardedHeaders:TrustedNetworks`).
- **Config changes need a restart.** `nginx.conf` is a single-file mount: after changing it run
  `docker compose restart nginx` (the deploy job does this and tests the new config first).

## Verify

```bash
curl -I https://smartduka.site         # once Cloudflare DNS is active; look for Content-Security-Policy and Strict-Transport-Security
curl -I https://smartduka.site/tests/auth.test.js   # must be 404
curl -s https://smartduka.site/robots.txt           # must be the three plain lines, not HTML
docker compose ps                      # all three should be "Up"
```

## Full teardown (everything, no residue)

```bash
cd /opt/tracelinq/deploy/vps
docker compose down -v        # stops + removes containers AND the mssql volume
cd /opt
rm -rf tracelinq
```

Then in Cloudflare: delete the Origin Rule and the DNS record (or delete the whole site), and in
Hostinger: put the original nameservers back (noted before this started).
