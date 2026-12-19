#!/usr/bin/env bash
# Production deploy of one release-tag commit reachable from the prod branch. Run as root on the production server by the "Deploy prod tag"
# GitHub Actions workflow, streamed over SSH:
#
#   ssh … 'bash -s -- <release-commit-sha>' < ops/deploy/prod-deploy.sh
#
# It fast-forwards the server checkout to that commit, builds api, worker and frontend on the server, points
# IMAGE_TAG in .env at the new images, recreates only those three services, and waits until they are healthy.
# If they do not become healthy, the three containers go back to the previous IMAGE_TAG (the database is not
# rolled back: migrations applied at API startup stay applied). postgres, redis, rabbitmq and the Telegram
# gateway are never touched. The only file it edits is the IMAGE_TAG line of .env.
#
# The optional services are built and recreated after the three services are healthy; a failed build or an unhealthy
# container is logged as a warning and never fails or rolls back the deploy:
# - hedge-solver (Feature 188, OQ-412): the API falls back to its own solver without it.
# - ai-egress (Feature 201): the SSH tunnel for foreign AI providers; started only when AI_EGRESS_PROXY_URL is set in
#   .env (the value is never printed). Without it, AI calls through the tunnel fail fast (and fall back when enabled).
# - bale-gateway (Feature 202): the Bale bot (@SapioBot); started only when BALE_GATEWAY_ENABLED=true in .env.
# - mcp (Feature 204): the private Sapio MCP host; started only when DATA_TOOLS_MCP_ENABLED=true in .env.
#
# Output goes to the public Actions log: never print .env values, container logs or remote URLs here.

set -euo pipefail

readonly COMPOSE_DIR="${FINANCIAL_COPILOT_COMPOSE_DIR:-/opt/sapio/financial-copilot}"
readonly LOCK_FILE="/run/lock/financial-copilot-deploy.lock"
# BUG-174: a build that takes longer than this (a NuGet or npm download stalled) is stopped and the deploy fails, well
# before the workflow's 90-minute limit, so the run never dies without a message and the lock is freed.
readonly BUILD_TIMEOUT_SECONDS=2700
readonly STOP_GRACE_SECONDS=20
readonly SERVICES=(api worker frontend)
readonly OPTIONAL_SERVICES=(hedge-solver ai-egress bale-gateway mcp)
readonly OPTIONAL_HEALTH_TIMEOUT_SECONDS=120
readonly BUILD_FILES=(-f docker-compose.yml -f docker-compose.local-build.yml)
readonly MIN_FREE_GB=4
readonly KEEP_TAGS_PER_IMAGE=3
readonly API_HEALTH_URL="http://127.0.0.1:5074/health"
readonly FRONTEND_URL="http://127.0.0.1:8080/"
# The API applies pending EF Core migrations at startup, which can take minutes after a large jump.
readonly API_HEALTH_TIMEOUT_SECONDS=600
readonly FRONTEND_TIMEOUT_SECONDS=120
readonly WORKER_SETTLE_SECONDS=45

target_sha="${1:?usage: prod-deploy.sh <release commit sha>}"

log() { printf '[deploy %s] %s\n' "$(date -u +%H:%M:%S)" "$*"; }
fail() { log "FAILED: $*"; exit 1; }
free_gb() { df -BG --output=avail / | tail -1 | tr -dc '0-9'; }
env_tag() { sed -n 's/^IMAGE_TAG=//p' .env | tail -1; }
set_env_tag() { sed -i "s/^IMAGE_TAG=.*/IMAGE_TAG=$1/" .env; }
recreate() { docker compose up -d --no-deps "${SERVICES[@]}"; }
ai_egress_enabled() { grep -Eq '^AI_EGRESS_PROXY_URL=.+' .env; }
bale_gateway_enabled() { grep -Eq '^BALE_GATEWAY_ENABLED=true$' .env; }
mcp_enabled() { grep -Eq '^DATA_TOOLS_MCP_ENABLED=true$' .env; }
optional_fallback() {
  case "$1" in
    hedge-solver) echo "the API plans hedges in process" ;;
    ai-egress) echo "AI calls through the tunnel fail fast (Arvan fallback only if enabled)" ;;
    bale-gateway) echo "the Bale bot does not answer (the previous bale-gateway container keeps running if there is one)" ;;
    mcp) echo "the MCP pilot is unavailable (the previous mcp container keeps running if there is one)" ;;
    *) echo "the API works without it" ;;
  esac
}

worker_state() {
  local id
  id="$(docker compose ps -q worker)"
  [[ -n "$id" ]] && docker inspect -f '{{.State.Running}} {{.RestartCount}}' "$id"
}

wait_healthy() {
  local deadline=$((SECONDS + API_HEALTH_TIMEOUT_SECONDS))
  until [[ "$(curl -fsS --max-time 10 "$API_HEALTH_URL" 2>/dev/null)" == "Healthy" ]]; do
    ((SECONDS < deadline)) || { log "api not Healthy after ${API_HEALTH_TIMEOUT_SECONDS}s"; return 1; }
    sleep 5
  done
  log "api Healthy"
  deadline=$((SECONDS + FRONTEND_TIMEOUT_SECONDS))
  until [[ "$(curl -s -o /dev/null -w '%{http_code}' --max-time 10 "$FRONTEND_URL")" == "200" ]]; do
    ((SECONDS < deadline)) || { log "frontend not answering 200 after ${FRONTEND_TIMEOUT_SECONDS}s"; return 1; }
    sleep 5
  done
  log "frontend 200"
  local before after
  before="$(worker_state)" || { log "worker container missing"; return 1; }
  sleep "$WORKER_SETTLE_SECONDS"
  after="$(worker_state)" || { log "worker container missing"; return 1; }
  [[ "$after" == true* && "$after" == "$before" ]] || { log "worker not stable (before: $before, after: $after)"; return 1; }
  log "worker running and not restarting"
}

# BUG-174: every image build runs in its own process group. When the deploy ends for any reason (failure, the SSH
# session closing because the workflow run was cancelled, a timeout), the whole group is stopped, including the
# docker-buildx client, which cancels its BuildKit build. Before, a cancelled run left docker-buildx running with
# PPID 1 and holding the lock (it inherits fd 9), so every later run failed with "another deploy is running".
build_pgid=""

# Stops the processes of the current build group, TERM first and KILL after STOP_GRACE_SECONDS. Never fails.
stop_build() {
  [[ -n "$build_pgid" ]] || return 0
  if kill -0 -- "-$build_pgid" 2>/dev/null; then
    kill -TERM -- "-$build_pgid" 2>/dev/null || true
    local deadline=$((SECONDS + STOP_GRACE_SECONDS))
    while kill -0 -- "-$build_pgid" 2>/dev/null && ((SECONDS < deadline)); do sleep 1; done
    kill -KILL -- "-$build_pgid" 2>/dev/null || true
  fi
  build_pgid=""
}

# A closed SSH session shows up as SIGHUP or as SIGPIPE on the next write; ignore further SIGPIPE while cleaning up.
on_signal() {
  trap '' PIPE
  stop_build
  exit "$1"
}
trap stop_build EXIT
trap 'on_signal 129' HUP
trap 'on_signal 130' INT
trap 'on_signal 143' TERM
trap 'on_signal 141' PIPE

# run_build <what> <command...>: runs one build in its own session and process group (setsid), stops it after
# BUILD_TIMEOUT_SECONDS, and always leaves no process of the group behind. Returns the build's exit status.
run_build() {
  local what="$1" status=0
  shift
  setsid "$@" &
  build_pgid=$!
  local deadline=$((SECONDS + BUILD_TIMEOUT_SECONDS))
  while kill -0 "$build_pgid" 2>/dev/null; do
    if ((SECONDS >= deadline)); then
      log "build of $what took longer than $((BUILD_TIMEOUT_SECONDS / 60)) min (a package download probably stalled); stopping it"
      stop_build
      return 124
    fi
    sleep 5
  done
  wait "$build_pgid" || status=$?
  stop_build
  return "$status"
}

# PID of the topmost ancestor of a process below init (the one whose parent is PID 1). Nothing when unknown.
top_ancestor() {
  local pid="$1" ppid
  while ppid="$(ps -o ppid= -p "$pid" 2>/dev/null | tr -d ' ')" && [[ -n "$ppid" && "$ppid" != 0 ]]; do
    if [[ "$ppid" == 1 ]]; then
      echo "$pid"
      return 0
    fi
    pid="$ppid"
  done
  return 1
}

# The lock is held only by what an earlier deploy left behind when its SSH session closed: every holder descends from
# an orphaned deploy script (`bash -s -- <commit sha>` reparented to PID 1) or is an orphaned build client
# (`docker-buildx bake` from docker compose, reparented to PID 1). Stop them and return 0. Any other holder (a live
# deploy descends from sshd), or no way to tell, returns 1 and the deploy fails as before.
recover_orphaned_lock() {
  command -v lsof >/dev/null 2>&1 || return 1
  local pids pid root args roots=""
  # Close fd 9 inside the substitution first: its subshell, lsof and grep would otherwise inherit it and show up as holders.
  pids="$(exec 9>&-; lsof -t "$LOCK_FILE" 2>/dev/null | grep -vx "$$" | sort -u || true)"
  [[ -n "$pids" ]] || return 1
  for pid in $pids; do
    root="$(top_ancestor "$pid")" || { log "cannot trace the lock holder PID $pid; leaving it"; return 1; }
    args="$(ps -o args= -p "$root" 2>/dev/null)"
    if [[ ! "$args" =~ ^(/usr/bin/|/bin/)?bash\ -s\ --\ [0-9a-f]{40}$ && "$args" != *docker-buildx\ bake*compose-build-metadataFile* ]]; then
      log "the lock is held by PID $pid, which is not left over from an earlier deploy; leaving it"
      return 1
    fi
    roots+="$root"$'\n'
  done
  pids="$(printf '%s\n%s' "$pids" "$roots" | grep -v '^$' | sort -u)"
  log "the lock is held only by processes left over from an earlier deploy (PID ${pids//$'\n'/ }); stopping them"
  # shellcheck disable=SC2086 # one argument per PID
  kill -TERM $pids 2>/dev/null || true
  local deadline=$((SECONDS + STOP_GRACE_SECONDS))
  for pid in $pids; do
    while kill -0 "$pid" 2>/dev/null && ((SECONDS < deadline)); do sleep 1; done
    kill -KILL "$pid" 2>/dev/null || true
  done
  return 0
}

[[ "$EUID" -eq 0 ]] || fail "must run as root"
cd "$COMPOSE_DIR" || fail "missing $COMPOSE_DIR"
exec 9>"$LOCK_FILE"
if ! flock -n 9; then
  if ! recover_orphaned_lock || ! flock -w 30 9; then
    fail "another deploy is running"
  fi
  log "lock recovered"
fi

# 1. Preconditions: clean tracked files, a known previous tag, enough disk for three image builds.
[[ -z "$(git status --porcelain --untracked-files=no)" ]] ||
  fail "tracked local changes in $COMPOSE_DIR; resolve them by hand before deploying"
prev_tag="$(env_tag)"
[[ -n "$prev_tag" ]] || fail "IMAGE_TAG is not set in .env"
if (($(free_gb) < MIN_FREE_GB)); then
  log "low disk ($(free_gb)G); pruning dangling images and old build cache"
  docker image prune -f >/dev/null
  # Keep the NuGet and npm cache mounts (BUG-174): pruning them makes the next build download every package again.
  docker builder prune -f --filter until=168h --filter 'type!=exec.cachemount' >/dev/null
  (($(free_gb) >= MIN_FREE_GB)) || fail "only $(free_gb)G free; need ${MIN_FREE_GB}G"
fi

# 2. Check out exactly the tagged commit. Defense in depth: reject commits outside origin/prod.
# --no-tags: the server deploys by commit, and release tags may be renamed (docs/release/release-process.md).
git fetch --quiet --no-tags origin +refs/heads/prod:refs/remotes/origin/prod
git cat-file -e "${target_sha}^{commit}" 2>/dev/null || fail "commit $target_sha not found on origin/prod"
git merge-base --is-ancestor "$target_sha" origin/prod || fail "commit $target_sha is not reachable from origin/prod"
if git show-ref --verify --quiet refs/heads/prod; then
  git checkout --quiet prod
else
  git checkout --quiet -b prod --track origin/prod
fi
git merge --quiet --ff-only "$target_sha" || fail "local prod cannot fast-forward to $target_sha"
[[ "$(git rev-parse HEAD)" == "$(git rev-parse "$target_sha")" ]] ||
  fail "local prod is ahead of $target_sha (a newer commit was already deployed)"
new_tag="$(git rev-parse --short=7 HEAD)"
log "deploying $(git log -1 --format='%h %s') (previous IMAGE_TAG: $prev_tag)"

# 3. Compose must resolve all three services to IMAGE_TAG; an override pinning them would make the deploy a no-op.
resolved="$(IMAGE_TAG="$new_tag" docker compose config --images "${SERVICES[@]}")"
for service in "${SERVICES[@]}"; do
  grep -q "financial-copilot-$service:$new_tag\$" <<<"$resolved" ||
    fail "compose does not resolve $service to IMAGE_TAG (is it pinned in docker-compose.override.yml?)"
done

# 4. Build on the server, from the build file set (the override is runtime-only).
log "building ${SERVICES[*]} as $new_tag"
run_build "${SERVICES[*]}" env IMAGE_TAG="$new_tag" docker compose "${BUILD_FILES[@]}" build "${SERVICES[@]}" ||
  fail "build of ${SERVICES[*]} failed; the running version is untouched"

optional_ready=()
for service in "${OPTIONAL_SERVICES[@]}"; do
  if [[ "$service" == ai-egress ]] && ! ai_egress_enabled; then
    log "ai-egress not configured (AI_EGRESS_PROXY_URL empty); skipping it"
    continue
  fi
  if [[ "$service" == bale-gateway ]] && ! bale_gateway_enabled; then
    log "bale-gateway not enabled (BALE_GATEWAY_ENABLED is not true); skipping it"
    continue
  fi
  if [[ "$service" == mcp ]] && ! mcp_enabled; then
    log "mcp not enabled (DATA_TOOLS_MCP_ENABLED is not true); skipping it"
    continue
  fi
  if run_build "$service" env IMAGE_TAG="$new_tag" docker compose "${BUILD_FILES[@]}" build "$service"; then
    optional_ready+=("$service")
  else
    log "WARNING: $service build failed; $(optional_fallback "$service") until the next deploy"
  fi
done

# 5. Switch, verify, and roll the containers back if the new version is not healthy.
set_env_tag "$new_tag"
log "recreating ${SERVICES[*]}"
if ! recreate || ! wait_healthy; then
  log "new version unhealthy; rolling containers back to $prev_tag (see docker logs on the server)"
  set_env_tag "$prev_tag"
  recreate
  if wait_healthy; then
    fail "deploy of $new_tag rolled back; $prev_tag is running again"
  fi
  fail "deploy of $new_tag rolled back, but $prev_tag is not healthy either; intervene on the server"
fi

# 5b. The optional services: recreate and wait for their container healthcheck; failures are warnings only.
if ((${#optional_ready[@]} > 0)); then
  for service in "${optional_ready[@]}"; do
    if ! docker compose up -d --no-deps "$service"; then
      log "WARNING: $service did not start; $(optional_fallback "$service")"
      continue
    fi
    deadline=$((SECONDS + OPTIONAL_HEALTH_TIMEOUT_SECONDS))
    until [[ "$(docker inspect -f '{{.State.Health.Status}}' "$(docker compose ps -q "$service")" 2>/dev/null)" == "healthy" ]]; do
      if ((SECONDS >= deadline)); then
        log "WARNING: $service not healthy after ${OPTIONAL_HEALTH_TIMEOUT_SECONDS}s; $(optional_fallback "$service")"
        break
      fi
      sleep 5
    done
    if [[ "$(docker inspect -f '{{.State.Health.Status}}' "$(docker compose ps -q "$service")" 2>/dev/null)" == "healthy" ]]; then
      log "$service healthy"
    fi
  done
fi

# 6. Keep the newest images per service (always the current and previous tags), drop dangling layers.
for service in "${SERVICES[@]}" "${OPTIONAL_SERVICES[@]}"; do
  repository="financial-copilot-$service"
  # grep exits 1 when only the current and previous tags exist; that is not a failure.
  docker images "$repository" --format '{{.Tag}}' |
    { grep -vx -e '<none>' -e "$new_tag" -e "$prev_tag" || true; } |
    tail -n +"$((KEEP_TAGS_PER_IMAGE - 1))" |
    while read -r old_tag; do docker rmi "$repository:$old_tag" >/dev/null 2>&1 || true; done
done
docker image prune -f >/dev/null
log "deployed $new_tag; $(free_gb)G free"
