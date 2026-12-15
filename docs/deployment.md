# Deployment (production)

How Ithaca runs in production, how to set it up once, how every merge is deployed, and how to roll back. The decision
is [ADR-0030](decisions/0030-hosting-pages-worker-vps.md) (provider: [ADR-0032](decisions/0032-vps-hostinger-kvm2.md)); the backlog task is OPS-07. Backups are OPS-08, monitoring
OPS-09.

```
phone ──https──▶ Cloudflare ──┬── ithacamovies.com/*          ▶ Cloudflare Pages (the SPA, deploy/pages/_headers)
                              ├── ithacamovies.com/api/*, /hubs/* ▶ Worker (deploy/cloudflare-worker) ▶ origin
                              └── /films/*, /rooms/*, /sitemap.xml ▶ the same Worker: page from Pages + head tags (ADR-0040)
                                         │ https, Full (strict)
                                         ▼
                              origin.ithacamovies.com = Hostinger KVM 2, EU (ADR-0032), port 443 open to Cloudflare only
                              docker-compose.prod.yml: db (pgvector) → migrate (one-shot) → api (Kestrel, origin cert)
```

| Piece | Where it is defined | Deployed by |
|---|---|---|
| SPA | `src/frontend`, headers in `deploy/pages/_headers` | `deploy.yml` → `wrangler pages deploy` |
| Worker | `deploy/cloudflare-worker` (`node --test` there) | `deploy.yml` → `wrangler deploy` |
| db, migrate, api | `docker-compose.prod.yml`, images on ghcr.io (private) | `deploy.yml` → SSH as `deploy`, `docker compose pull/up` |
| Server | `deploy/server/setup.sh`, the Cloudflare-only firewall unit | once, by hand (step 2) |
| Secrets | `/opt/ithaca/.env` on the server (template `deploy/server/production.env.example`) | by hand, never in git or CI |

## One-time setup (the owner)

Every step that needs a login, a key or a payment is done by the owner in that provider's dashboard. Agents never enter
keys or passwords.

### 1. Cloudflare: zone settings and the origin certificate
1. `ithacamovies.com` → **SSL/TLS → Overview: Full (strict)**. Edge Certificates: **Always Use HTTPS** on, minimum
   TLS 1.2, and **HSTS** on (max-age 6 months, include subdomains) once the site works over HTTPS.
2. **Network: WebSockets** on.
3. **SSL/TLS → Origin Server → Create Certificate**: RSA (2048), hostnames `ithacamovies.com` and `*.ithacamovies.com`,
   15 years. Cloudflare then shows two text boxes, not files (key format: PEM):
   - **Origin Certificate** (starts `-----BEGIN CERTIFICATE-----`): paste it into a plain-text file named `origin.pem`.
   - **Private Key** (starts `-----BEGIN PRIVATE KEY-----`): paste it into a file named `origin.key`. It is shown only
     once; if it's lost, revoke the certificate and create a new one. Never paste it into chat, email or the repo.

   Copy each box whole, from the `-----BEGIN` line to the `-----END` line. Keep both files on your computer until step
   3 puts them on the server, then delete the local copies.

### 2. The VPS (Hostinger KVM 2, ADR-0032)
1. In Hostinger's panel (VPS → OS & Panel) install **plain Ubuntu LTS** (24.04 or later; ours runs 26.04; not a Docker, panel or app template). Set a
   strong root password (keep it in your password manager) and add your own SSH public key. **Don't add a firewall in
   Hostinger's panel** (Security → Firewall; a new VPS has none active, so usually there is nothing to do): `setup.sh`
   sets up the server's own, and a second rule set could silently block Cloudflare (error 522) or SSH (ADR-0032).
2. Hostinger starts with `root` only. Create your admin user `ithaca` once (the password it asks for is only for
   `sudo`; not `admin`, which Ubuntu already uses as a group name):
   ```bash
   ssh root@<vps-ip>
   ```
   then, on the server:
   ```bash
   adduser ithaca && usermod -aG sudo ithaca && install -d -m 700 -o ithaca -g ithaca /home/ithaca/.ssh && install -m 600 -o ithaca -g ithaca /root/.ssh/authorized_keys /home/ithaca/.ssh/authorized_keys && exit
   ```
   Check that `ssh ithaca@<vps-ip>` logs you in **without** asking for the server password before going on. If it asks,
   root had no SSH key to copy: run `ssh-copy-id -i ~/.ssh/id_ed25519.pub ithaca@<vps-ip>` from your Mac (create the
   key first with `ssh-keygen -t ed25519` if you have none). `setup.sh` refuses to run until the key works.
3. On your computer, create the key GitHub Actions deploys with (no passphrase; keep the private half only in GitHub):
   ```bash
   ssh-keygen -t ed25519 -C ithaca-deploy -N "" -f ithaca-deploy
   ```
4. Copy `deploy/server/` and `ithaca-deploy.pub` to the server and run the setup (updates, automatic security updates,
   Docker, the `deploy` user, SSH keys only, root login off, ufw, the Cloudflare-only rule for port 443, folders):
   ```bash
   scp -r deploy/server ithaca-deploy.pub ithaca@<vps-ip>:~/
   ```
   ```bash
   ssh -t ithaca@<vps-ip> 'cd ~/server && sudo ./setup.sh ~/ithaca-deploy.pub'
   ```
   Before closing that session, check from a second terminal that `ssh ithaca@<vps-ip>` still works (`root` no longer
   can).

### 3. Certificate and secrets on the server
1. Put `origin.pem` and `origin.key` (step 1) in `/etc/ithaca/certs/`, then run the setup again: it gives both files to
   the container's user (uid 1654) with mode 400. From your computer, in the folder with the two files:
   ```bash
   scp origin.pem origin.key ithaca@<vps-ip>:~/
   ```
   ```bash
   ssh -t ithaca@<vps-ip> 'sudo mv ~/origin.pem ~/origin.key /etc/ithaca/certs/ && cd ~/server && sudo ./setup.sh ~/ithaca-deploy.pub'
   ```
   Then delete the local `origin.key`.
2. Create `/opt/ithaca/.env` from `deploy/server/production.env.example` with the real values
   (`sudo -u deploy nano /opt/ithaca/.env`, then `sudo chmod 600 /opt/ithaca/.env`).
3. The **edge key** (BE-24): the secret our Worker sends with each visitor's IP, so per-IP rate limits see real users
   and no other Cloudflare customer can pick an address. Generate it once on your computer (`openssl rand -hex 32`),
   put it in `.env` as `RateLimits__EdgeProxyKey`, and the same value in GitHub as `EDGE_PROXY_KEY` (step 5). The
   deploy gives it to the Worker. To rotate: change both, then deploy; until the deploy finishes the two differ, so
   per-IP limits fall back to Cloudflare addresses for a minute and the API logs an edge-key warning.

### 4. DNS and the Pages project
1. DNS: an **A record `origin` → the VPS IPv4, Proxied** (orange cloud). This is the Worker's `ORIGIN`
   (`deploy/cloudflare-worker/wrangler.toml`). Users never see it.
2. Create the Pages project once (Direct Upload; GitHub Actions uploads each build):
   ```bash
   npx --yes wrangler@4.156.0 pages project create ithaca --production-branch main
   ```
3. Pages → `ithaca` → **Custom domains → add `ithacamovies.com`** (Cloudflare adds the DNS record). Optional: redirect
   `www` to the apex with a Redirect Rule.
4. Pages → `ithaca` → **Metrics → Web Analytics → Enable** (ADR-0041). Cloudflare injects its cookieless beacon on the
   next deploy; the CSP in `deploy/pages/_headers` already allows it. Visits, referrers, countries and devices then show
   under **Analytics & Logs → Web Analytics**. Ad blockers hide some visits, so treat the numbers as a floor.

### 5. GitHub: approval, secrets, variables
1. **Settings → Environments → New `production`**: Required reviewers = the owner; Deployment branches = `main` only.
   This is the one manual approval before every production deploy (a single job deploys API, Worker and site).
2. **Settings → Environments → New `preview`**: no reviewers; it holds only the Pages token for PR previews.
3. **Secrets** (never echoed by the workflow). The production ones are environment secrets, so only an approved run can
   use them; a workflow changed on a branch can't reach them.

   | Name | Where | Value |
   |---|---|---|
   | `DEPLOY_SSH_KEY` | environment `production` | the private half of `ithaca-deploy` |
   | `CLOUDFLARE_API_TOKEN` | environment `production` | API token with Account › Cloudflare Pages: Edit, Account › Workers Scripts: Edit, Zone `ithacamovies.com` › Workers Routes: Edit **and** Zone › Zone: Read (wrangler looks the zone up by name) |
   | `SENTRY_AUTH_TOKEN` | environment `production` | a Sentry organization token (`osama-vz`) for source-map uploads |
   | `EDGE_PROXY_KEY` | environment `production` | the edge key from step 3.3 (the same value as `RateLimits__EdgeProxyKey` in the server's `.env`) |
   | `CLOUDFLARE_PAGES_TOKEN` | environment `preview` | a second API token with Account › Cloudflare Pages: Edit only (it could still publish to Pages' production branch, so PR authors must be trusted collaborators) |

4. **Variables** (repository variables, not secret; the deploy is skipped until they exist):

   | Name | Value |
   |---|---|
   | `PAGES_PROJECT` | `ithaca` |
   | `CLOUDFLARE_ACCOUNT_ID` | from the Cloudflare dashboard |
   | `DEPLOY_HOST` | the VPS IPv4 (SSH goes straight to the server, not through Cloudflare) |
   | `DEPLOY_SSH_KNOWN_HOSTS` | the output of `ssh-keyscan -t ed25519 <vps-ip>`, checked against `ssh-keygen -lf /etc/ssh/ssh_host_ed25519_key.pub` on the server |
   | `SITE_URL` | `https://ithacamovies.com` |
   | `VITE_SENTRY_DSN` | the `ithaca-frontend` DSN (public by design) |

### 6. Before real users: blockers
- **BE-23 (issue #64), done (PR #88):** Data Protection keys persisted in PostgreSQL, so deploys don't sign everyone out
  or void reset links.
- **BE-24 (issue #74):** the API takes the client IP only from our Worker, which proves itself with the edge key
  (step 3.3). Without it all users share one rate limit.

## Every deploy

1. A merge to `main` starts **Deploy** (`.github/workflows/deploy.yml`): it builds the site (with hidden source maps)
   and the two images (`ithaca-api`, `ithaca-migrate`, tagged with the commit).
2. The owner approves the `production` environment in the run, once.
3. One job then deploys, in order:
   - **API:** the compose file is copied to `/opt/ithaca`, the images are pulled, `migrate` runs, then the new `api`
     starts; the job waits for its health check and then for `/api/health/ready` at the origin
     (`origin.ithacamovies.com`, no Worker or Pages involved). The server keeps the running commit in
     `/opt/ithaca/DEPLOYED` and the one before in `PREVIOUS`.
   - **Worker** (`wrangler deploy`).
   - **Site:** the source maps go to Sentry and are deleted, so they are never served; then Pages (production branch
     `main`) and a smoke check through the domain.

If the API's health check fails after `up`, the new `api` container is left running and the run stops before the Worker
and site: roll back (below).

Pull requests get a Pages preview of the SPA (UI only: previews on `*.pages.dev` have no API, ADR-0030 §1).

Migrations must stay compatible with the API version before them (add columns and tables; remove in a later release):
the old API keeps serving for the seconds between `migrate` and the new `api`, and rollbacks rely on it.

## Rollback

| What | How | Time |
|---|---|---|
| **Site** | Cloudflare → Pages → `ithaca` → Deployments → an earlier production deployment → **Rollback to this deployment** | seconds |
| **API** (and everything) | Actions → **Deploy** → Run workflow, `ref` = the commit to go back to (`cat /opt/ithaca/PREVIOUS` on the server), approve. Works for commits from OPS-07 on (they contain `docker-compose.prod.yml` and the Worker) | a few minutes |
| **Worker** | `npx --yes wrangler@4.156.0 rollback` in `deploy/cloudflare-worker`, or the Run workflow above | seconds |

**A rollback across a migration:** the old API runs against the newer schema, which works when the migration only added
things (the rule above). If it can't, revert the schema first with the **newer** image (its bundle knows the
migration), then roll back:
```bash
ssh deploy@<vps-ip> 'cd /opt/ithaca && ITHACA_REGISTRY=ghcr.io/osamashtayat ITHACA_TAG=$(cat DEPLOYED) \
  docker compose -f docker-compose.prod.yml run --rm migrate <LastGoodMigrationName>'
```
A destructive migration that can't be reverted means restoring the database (OPS-08).

## Product metrics (ADR-0041)
Daily counts from our own tables (new users, accounts, solo decks, swipes, mood queries, rooms, rooms with 2+ people,
votes, results, matches, guests, imports), read-only. Run from a checkout on your machine; the script goes over SSH:
```bash
ssh deploy@<vps-ip> 'cd /opt/ithaca && docker compose -f docker-compose.prod.yml exec -T db \
  psql -U ithaca -d ithaca -v days=14 -v tz=Asia/Amman' < scripts/metrics.sql
```
`days` (default 14) and `tz` (default UTC) are optional; use the `POSTGRES_USER` / `POSTGRES_DB` from `/opt/ithaca/.env`
if you changed them. What each column counts, and its limits, is at the top of `scripts/metrics.sql`. Anonymous users are
deleted after 30 idle days (ADR-0039), so copy numbers you want to keep.

## Moving to another VPS (ADR-0030 §4)
Steps 2–3 on the new server, restore the latest dump (OPS-08), change the `origin` A record and `DEPLOY_HOST` /
`DEPLOY_SSH_KNOWN_HOSTS`, run Deploy. Pages, the Worker and the users' URLs don't change.

## OPS-07 acceptance checks

| Check | How |
|---|---|
| The domain serves the app from Pages over HTTPS | `curl -sI https://ithacamovies.com/` shows `server: cloudflare` and the `_headers` CSP; the app loads on a phone |
| `/api` goes through the Worker, not to Pages | `curl -s https://ithacamovies.com/api/health` returns `{"status":"ok"}` (JSON, not `index.html`) |
| Sign-in works (Secure cookies, antiforgery) | sign up and sign in on a phone; in desktop devtools the `ithaca_session` and `XSRF-TOKEN` cookies are `Secure`, `SameSite=Lax` |
| A room works across two phones | open a room on one phone, join from the link on another (mobile data, not the same Wi-Fi), vote to a match; both update live |
| Per-IP limits see real clients (after BE-24) | two networks each get their own limit (e.g. failed sign-ins from one phone don't lock the other out) |
| The VPS refuses direct traffic | from any machine: `curl -k --max-time 10 https://<vps-ip>/api/health` times out; `nc -vz <vps-ip> 5432` fails |
| Site and API rollbacks rehearsed once | do one site rollback and one API rollback (Run workflow with the previous commit), then deploy `main` again |
| Frontend errors show readable source lines in Sentry | in the browser console on the site run `setTimeout(() => { throw new Error('ithaca sentry check') })`; the event in `ithaca-frontend` shows the original `.tsx` lines |

## Search and link previews (ADR-0040, OPS-23)

The Worker also serves `/films/*` and `/rooms/*` (the SPA page from Pages with the film's or a room's own head tags) and
`/sitemap.xml` (the API's `/api/seo/sitemap.xml`). `deploy/pages/_headers` sends `X-Robots-Tag: noindex` on private
screens.

| Check | How |
|---|---|
| Film pages carry their own tags | `curl -s https://ithacamovies.com/films/550 \| grep -E '<title>\|og:image\|ld\+json'` shows the film's title, poster and a `Movie` block |
| Unknown films answer 404 | `curl -sI https://ithacamovies.com/films/999999999` shows `404` and `x-robots-tag: noindex` |
| Room links preview as a room card | paste a room link into WhatsApp: "Join the movie room · Ithaca", no room name |
| Private screens are noindex | `curl -sI https://ithacamovies.com/deck` shows `x-robots-tag: noindex` |
| The sitemap is served | `curl -s https://ithacamovies.com/sitemap.xml \| head` shows a `urlset` with film URLs |
| Google reads the film data | [Rich Results Test](https://search.google.com/test/rich-results) on a film URL finds a valid `Movie` |

**If a film page loops or the Worker errors on `/films/*`:** the route can't reach Pages with the request itself. Set
`PAGES_ORIGIN` in `wrangler.toml` to the project's `https://<project>.pages.dev` URL and deploy; the Worker then fetches
pages from there.

**Owner, once:** verify the domain and submit the sitemap.
1. [Google Search Console](https://search.google.com/search-console) → Add property → **Domain** → `ithacamovies.com`;
   copy the TXT record into Cloudflare DNS (`@`, TXT), then Verify. Sitemaps → submit `https://ithacamovies.com/sitemap.xml`.
2. [Bing Webmaster Tools](https://www.bing.com/webmasters) → Import from Google Search Console (or the same DNS TXT
   step), then submit the same sitemap.
3. A few days later, Search Console → Pages shows which film pages are indexed and why others aren't.

## Troubleshooting
- **`/api/...` returns the SPA's HTML:** the Worker routes aren't matching. Check Workers → `ithaca-api-proxy` →
  Settings → Domains & Routes shows both routes on the `ithacamovies.com` zone.
- **Cloudflare 525/526:** the origin certificate or SSL mode. The server must present the Cloudflare origin certificate
  on 443 (`/etc/ithaca/certs`, readable by uid 1654) and the zone must be Full (strict).
- **Cloudflare 522 / timeouts:** the firewall. `sudo iptables -S ITHACA-CLOUDFLARE` lists Cloudflare's ranges and
  `sudo iptables -S DOCKER-USER` shows the jump (inbound on the public interface only, so the containers' own outbound
  HTTPS isn't affected); `sudo systemctl restart ithaca-cloudflare-firewall` re-applies them. Docker's published ports
  bypass ufw by design.
- **The deploy stops with "required variable … is missing":** `/opt/ithaca/.env` lacks a provider line; production
  never falls back to the Fake providers.
- **Everyone signed out after a deploy:** the Data Protection keys aren't being read from the database (BE-23, #64);
  check the API logs at startup for Data Protection warnings.
- **A manual `docker compose` on the server fails or wants `ithaca/ithaca-api:local`:** the image names exist only in
  the deploy session. Set them first: `export ITHACA_REGISTRY=ghcr.io/osamashtayat ITHACA_TAG=$(cat DEPLOYED)` in
  `/opt/ithaca`.
- **Rollback queued behind a deploy waiting for approval:** production deploys run one at a time; approve or reject the
  waiting run first.
