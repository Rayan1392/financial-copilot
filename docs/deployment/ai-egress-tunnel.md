# AI egress tunnel (Feature 201)

Calls from the Iran prod server to foreign AI providers (`api.openai.com`, later `api.anthropic.com`) leave through an
SSH tunnel to the foreign host, because both providers refuse Iran and large HTTPS bodies to the foreign host's IP
break in transit (spec 201 tests, 2026-12-11). Everything else (ArvanCloud, Codal, TSETMC, NADPCO, TahlilApp, SMS,
Telegram gateway) stays direct.

```
api / worker ──socks5──▶ ai-egress (compose, :1080, internal) ══ssh══▶ foreign host (user ai-tunnel) ──▶ api.openai.com
```

## Pieces

| Piece | Where | Notes |
|---|---|---|
| `ai-egress` service | `docker-compose.yml`, image `docker/ai-egress.Dockerfile` | `ssh -N -D 0.0.0.0:1080`, keepalive 15 s × 3, restarts on exit, not published |
| Key + `known_hosts` | Iran server `${AI_EGRESS_SECRETS_DIR:-/opt/sapio/secrets/ai-egress}` (`id_ed25519`, `known_hosts`) | mounted read-only; dir 700, files 600 |
| Login | foreign host user `ai-tunnel`, no shell | key line limited to the two AI hosts (below) |
| App setting | `.env` `AI_EGRESS_PROXY_URL` → `AiEgress:ProxyUrl` | empty = direct; `AI_EGRESS_HOSTS`, `AI_EGRESS_CONNECT_TIMEOUT_SECONDS` (5) |
| Health | `GET /health/ai-egress` (API) | `Healthy` / `Degraded`; `/health` (deploy gate) never includes it. Since BUG-171 the probe (every 60 s, 10 s limit) walks the real path: port 1080 → SOCKS CONNECT to the first `AI_EGRESS_HOSTS` entry on 443 → TLS handshake; no HTTP request, no key. A failure names its step (`proxy_connect`, `socks_connect`, `tls`); the admin help-assistant status tab shows it too |

## One-time setup (owner's OK for each server step)

Foreign host (as root; back up first):

```bash
useradd --create-home --shell /usr/sbin/nologin ai-tunnel
install -d -m 700 -o ai-tunnel -g ai-tunnel /home/ai-tunnel/.ssh
# paste the PUBLIC key generated on the Iran server below:
echo 'restrict,port-forwarding,permitopen="api.openai.com:443",permitopen="api.anthropic.com:443" ssh-ed25519 AAAA... ai-egress' \
  > /home/ai-tunnel/.ssh/authorized_keys
chown ai-tunnel:ai-tunnel /home/ai-tunnel/.ssh/authorized_keys && chmod 600 /home/ai-tunnel/.ssh/authorized_keys
```

If sshd has `AllowUsers`/`AllowGroups`, add `ai-tunnel` there and reload sshd.

Iran server:

```bash
install -d -m 700 /opt/sapio/secrets/ai-egress
ssh-keygen -t ed25519 -N "" -C ai-egress -f /opt/sapio/secrets/ai-egress/id_ed25519
ssh-keyscan -p <ssh-port> <foreign-host> > /opt/sapio/secrets/ai-egress/known_hosts   # compare the fingerprint
chmod 600 /opt/sapio/secrets/ai-egress/*
# .env (app dir):
#   AI_EGRESS_SSH_HOST=<foreign-host>   AI_EGRESS_SSH_PORT=<ssh-port>   AI_EGRESS_SSH_USER=ai-tunnel
#   AI_EGRESS_PROXY_URL=socks5://ai-egress:1080
docker compose -f docker-compose.yml -f docker-compose.local-build.yml build ai-egress   # or let the next deploy build it
docker compose up -d ai-egress && docker compose up -d api worker
```

## Verify

```bash
docker compose ps ai-egress                                   # healthy
curl -s http://127.0.0.1:5074/health/ai-egress                # Healthy
# restriction: a forward to another host must be refused (run on the Iran server with the same key):
ssh -i /opt/sapio/secrets/ai-egress/id_ed25519 -p <ssh-port> -o UserKnownHostsFile=/opt/sapio/secrets/ai-egress/known_hosts \
  -N -L 127.0.0.1:18080:example.com:80 ai-tunnel@<foreign-host> &  sleep 3; curl -s -m 5 http://127.0.0.1:18080 ; kill %1
```

API logs show one warning `AI egress tunnel unreachable` when it goes down and one line when it is back.

## Rollback

`.env`: `AI_EGRESS_PROXY_URL=` then `docker compose up -d api worker` (AI calls go direct again). Optionally
`docker compose stop ai-egress`. Removing the login: delete `/home/ai-tunnel/.ssh/authorized_keys` on the foreign host.

## Failure behaviour

- Tunnel down → AI calls to listed hosts fail within `AI_EGRESS_CONNECT_TIMEOUT_SECONDS` as a transport failure.
  Feature 195 then makes one ArvanCloud call only if `AI_MODEL_ROUTE_FALLBACK_ENABLED=true` and an Arvan key is set.
- Each deploy recreates `ai-egress` (a few seconds without the tunnel).
- If the SSH session itself gets throttled later: Plan B is Xray VLESS+Reality or Hysteria2 on the foreign host
  behind the same `AI_EGRESS_PROXY_URL` (SOCKS stays the interface; no app change).
