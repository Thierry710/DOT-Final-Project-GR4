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
nano .env   # set a real MSSQL_SA_PASSWORD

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

## Verify

```bash
curl -I https://smartduka.site         # once Cloudflare DNS is active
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
