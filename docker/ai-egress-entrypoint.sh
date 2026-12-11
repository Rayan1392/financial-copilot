#!/bin/sh
# Feature 201: keeps one SSH session to the foreign host open with a SOCKS5 listener on :1080. When ssh exits (network
# drop, keepalive timeout, forward failure) the container exits and Docker restarts it (restart: unless-stopped).
# Never prints the key or the host's address book; the host and user come from AI_EGRESS_SSH_* in .env.
set -eu

: "${AI_EGRESS_SSH_HOST:?AI_EGRESS_SSH_HOST is not set}"
: "${AI_EGRESS_SSH_USER:=ai-tunnel}"
: "${AI_EGRESS_SSH_PORT:=22}"
key=/keys/id_ed25519
known_hosts=/keys/known_hosts

if [ ! -r "$key" ] || [ ! -r "$known_hosts" ]; then
  echo "ai-egress: $key or $known_hosts missing (see docs/operations/ai-egress-tunnel.md)" >&2
  exit 1
fi

# The mount is read-only and ssh refuses keys other users can read: use a private copy.
install -m 600 "$key" /tmp/id_ed25519

echo "ai-egress: connecting as $AI_EGRESS_SSH_USER on port $AI_EGRESS_SSH_PORT"
exec ssh -N -D 0.0.0.0:1080 \
  -i /tmp/id_ed25519 -p "$AI_EGRESS_SSH_PORT" \
  -o BatchMode=yes \
  -o IdentitiesOnly=yes \
  -o UserKnownHostsFile="$known_hosts" \
  -o StrictHostKeyChecking=yes \
  -o ExitOnForwardFailure=yes \
  -o ConnectTimeout=10 \
  -o ServerAliveInterval=15 \
  -o ServerAliveCountMax=3 \
  -o TCPKeepAlive=yes \
  "$AI_EGRESS_SSH_USER@$AI_EGRESS_SSH_HOST"
