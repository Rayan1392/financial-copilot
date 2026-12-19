# BUG-174: production deploy stalls in `dotnet restore` and leaves an orphaned build holding the deploy lock

Status: Gate A and Gate B approved by Kamran on 2026-12-19 («Approve both gates»; urgent hotfix, discovery, design and
plan in one document, `specs/FEATURE_DEVELOPMENT_WORKFLOW.md` "Bug Fixes and Urgent Hotfixes")

Layers / Area: ops · cross-cutting (docker build, `ops/deploy/prod-deploy.sh`)
Related: proposed Feature 218 (prebuilt release images in GitHub Actions + GHCR), the long-term fix. This is phase 0:
the smallest change that keeps today's server-side build working until 218 lands.

## 1. Problem (evidence)

All of this was observed on 2026-12-18/19 in the logs of the "Deploy prod tag" runs and on the production server
(read-only `ps`, `lsof`, `curl`):

- v2.8.0 needed 4 attempts (5 h 17 min).
  - Attempt 1: NuGet stopped sending data while downloading
    `skiasharp.nativeassets.win32.3.119.4.nupkg`, and the download timed out after 60 s. The run was cancelled after 80 min.
  - Attempt 3: `Restored …/FinancialCopilot.API.csproj (in 57.22 min)`. The worker restore timed out on
    `skiasharp.nativeassets.linux.nodependencies`. The run was cancelled at the 90-min workflow limit.
  - Attempt 4, in the evening: the worker restored in 37 s.
- v2.9.0 hung more than 50 min in the API restore. No API-side `.csproj` had changed since v2.8.0. Measured from the
  server, a 2.4 MB nupkg came down at about 70 KB/s, while `ghcr.io` gave 20–30 MB/s.
- The Dockerfiles restore into the image layer only. When that layer is not reused, for example after a base-image
  update or a cache eviction, every package is downloaded again from `api.nuget.org`.
- Five floating versions make every restore ask the network for the latest version, even when the packages are
  already present:
  - `FinancialCopilot.API.csproj:14-15`: `Scalar.AspNetCore 2.*`, `Serilog.AspNetCore 8.*`
  - `FinancialCopilot.Worker.csproj:12-14`: `Serilog.Extensions.Hosting 8.*`, `Serilog.Settings.Configuration 8.*`,
    `Serilog.Sinks.Console 6.*`
- **Orphaned lock.** When a run is cancelled, the SSH session closes and `prod-deploy.sh` and `docker compose` exit.
  `docker-buildx bake` survives with PPID 1. It inherited fd 9, the `flock` on
  `/run/lock/financial-copilot-deploy.lock`, so every later run fails in 6 s with `FAILED: another deploy is running`.
  This happened in v2.8.0 attempt 2 and in v2.9.0 attempts 2 and 3. The owner had the process stopped by hand
  (PID 2056031, 2026-12-19).

Expected: a release deploys in about 25 min, and a cancelled run leaves nothing behind. Actual: hour-long stalls and a
deploy lock held by a dead run.

## 2. Fix

1. **Persistent NuGet cache across builds.**
   - What: `RUN --mount=type=cache,id=nuget,target=/root/.nuget/packages,sharing=locked` on both the `dotnet restore`
     and the `dotnet publish` steps of `docker/api.Dockerfile`, `worker.Dockerfile`, `mcp.Dockerfile`,
     `hedge-solver.Dockerfile` and `telegram-gateway.Dockerfile`.
   - Why both steps: publish runs `--no-restore` and reads the same folder.
   - Effect: a package is downloaded once per server. It is downloaded again only when a release adds or changes a
     package.
   - `sharing=locked` serializes concurrent api and worker restores on the shared folder. It is safe, and it costs a
     minute or two of build time.
   - No `# syntax=` line: that would pull `docker/dockerfile` from Docker Hub, which answers 403 to the server. The
     built-in frontend of Docker 29 supports `RUN --mount`.
- [ ] 2. **Persistent npm cache.** `RUN --mount=type=cache,id=npm,target=/root/.npm,sharing=locked npm ci` in
   `docker/frontend.Dockerfile` and in the `telegram-images` stage of `docker/api.Dockerfile`.
- [ ] 3. **Pin the five floating NuGet versions** to the versions production runs today (read from the running containers'
   `*.deps.json`, equal to a local restore):
   - `Scalar.AspNetCore` 2.21.0
   - `Serilog.AspNetCore` 8.0.3
   - `Serilog.Extensions.Hosting` 8.0.0
   - `Serilog.Settings.Configuration` 8.0.4
   - `Serilog.Sinks.Console` 6.1.2 (Worker)

   No behavior change. With exact versions already in the cache, restore makes no network call.
- [ ] 4. **`ops/deploy/prod-deploy.sh`: no orphans, no stale lock.**
   - a. Every `docker compose … build` runs through one helper, in its own process group:
     `setsid … & wait`.
     - A trap on `EXIT HUP INT TERM PIPE` sends TERM to that group, which includes `docker-buildx`.
     - Stopping the buildx client cancels its BuildKit build. This was confirmed on 2026-12-19.
   - b. Each build has a time limit, `BUILD_TIMEOUT_SECONDS=2700` (45 min).
     - A stalled restore ends with a clear `FAILED: build of … took longer than 45 min` and frees the lock.
     - This happens before the 90-min workflow limit, so the run never dies without a message.
   - c. **Stale-lock recovery at start.** If `flock -n` fails, the script lists the processes that hold the lock file.
     - For each holder it finds the topmost ancestor below init (`top_ancestor`).
     - If every holder descends from something an earlier deploy left behind, it logs the PIDs, stops them (TERM,
       then KILL after 20 s) and takes the lock. Two kinds count:
       - a deploy script whose SSH session closed (`bash -s -- <40-hex sha>` reparented to PID 1)
       - an orphaned build client (`docker-buildx bake … compose-build-metadataFile…` with PPID 1)
     - Otherwise it fails as today.
     - A live deploy never matches: its top ancestor is `sshd`.
     - Widened on 2026-12-19 during implementation. On cancelling v2.9.0 run 50452114401, the whole chain stayed alive
       on the server (`bash -s -- 722361a4…` with PPID 1, then `docker compose`, then `docker-buildx`) because nothing
       had written to the closed pipe yet. The first, buildx-only rule would not have recovered it.
   - d. The low-disk prune keeps the new caches: `docker builder prune -f --filter until=168h --filter type!=exec.cachemount`.

**Out of scope** (left to Feature 218):
- Restore for one runtime (`-r linux-musl-x64`). SkiaSharp 3.119.4 lists its Windows and macOS native packages as
  dependencies for every `net*` target, so a RID would not avoid those downloads. This corrects the review of
  2026-12-19. The cache already makes them a one-time cost.
- Pinning base images by digest.
- Building in Actions and pushing to GHCR.

## 3. Risks

- **The first deploy after this fix still downloads every package once,** because the cache is empty. On a bad
  network hour it can stall like today, but it now stops cleanly after 45 min and frees the lock. To lower the risk,
  the owner can start that first deploy in a good hour: v2.8.0 attempt 4 at 18:03 UTC restored in 37 s.
- **Cache size:** about 1–2 GB of build cache on a disk that is 82% full (18 GB free). This is less than today's
  25 GB of unshared layer cache.
- **Stale-lock recovery stops processes automatically on the production server.** It is limited to the exact
  orphan patterns above. Anything else still fails and waits for a person.
- **A deploy whose SSH session closed keeps running until it next writes output** (then SIGPIPE stops it and the
  trap stops its build group) or until the 45-min build limit. During that time it still holds the lock. The next
  deploy recovers it (4c).

## 4. Plan (tasks)

- [x] 1. Add the `bugs.md` row for BUG-174 (this proposal).
- [x] 2. Dockerfiles: cache mounts (fix 1 and 2).
- [x] 3. Pin the five NuGet versions (fix 3). Restore and build `FinancialCopilot.API` and `FinancialCopilot.Worker`
   locally.
- [x] 4. `prod-deploy.sh`: build helper with `setsid`, trap and timeout (4a, 4b), stale-lock recovery (4c), prune filter (4d).
- [x] 5. Docs: `docs/deployment/deploy-prod-ci.md`. Cover what a stalled or cancelled deploy does now, and how to see the
   lock holder (`lsof /run/lock/financial-copilot-deploy.lock`).

## 5. Verification

- `bash -n ops/deploy/prod-deploy.sh` and `shellcheck` if available.
- A script test for the stale-lock recovery on a throwaway Linux container, using a fake orphan that holds the lock:
  - The script stops the orphan and continues.
  - A non-orphan holder makes the script fail as today.
- Local `docker compose -f docker-compose.yml -f docker-compose.local-build.yml build api worker`, twice. Then touch
  one `.csproj` and build again.
  - The third build must restore with no download from `api.nuget.org` (BuildKit log, no `GET https://api.nuget.org`).
  - The images must start and answer health checks as before.
- Unit tests unaffected (no source change except versions equal to today's). Build of the solution green.

### Results (2026-12-19)

- `bash -n` passed. `shellcheck` 0.10 reported no findings at any level.
- Container tests on `redis:7.4-alpine` with bash, util-linux, lsof and procps, using a copy of the script: 12 of 12
  passed.

  | Test | Case | Result |
  |---|---|---|
  | T1 | orphaned buildx holding the lock | recovered |
  | T2 | live non-deploy holder | refused, holder untouched |
  | T7 | orphaned `bash -s -- <sha>` chain | recovered, chain gone |
  | T8 | live `bash -s` chain | refused, untouched |
  | T3 | build timeout | whole group stopped |
  | T4 | SIGHUP to the deploy | group stopped, deploy exited |
  | T5 | build exit status | passed through |
  | T6 | writer dies on a closed pipe while its quiet child runs | child stopped |

- `dotnet build` of `FinancialCopilot.API` and `FinancialCopilot.Worker` (Release): 0 errors. The resolved versions
  equal production's.
- `docker builder prune --filter 'type!=exec.cachemount'` is accepted by Docker 29.
- Docker build of the worker image twice on the developer machine (also in Iran):
  - First build, cache empty: restore took about 20 min. BuildKit reported 1218 s, attached to an earlier
    interrupted build of the same step.
  - The second build ran after a change to the `.csproj`, which reruns the restore layer. Restore took **8.9 s**
    with the cache. Publish took 137 s the first time.
  - The image held 103 assemblies and `Serilog.Sinks.Console/6.1.2`. AC-1 holds for NuGet.

## 6. Acceptance criteria

- AC-1: Rebuilding an image when no package changed downloads no NuGet or npm package.
- AC-2: The floating versions are replaced by exact versions equal to production's current ones.
- AC-3: Cancelling a deploy run while it builds leaves no `docker-buildx` process and no lock holder on the server.
  The next run starts immediately. Checked on the first real cancel, or with the container test above.
- AC-4: A build that runs longer than 45 min fails with a clear message and frees the lock.
- AC-5: A lock held only by orphaned builds is recovered at the start of the next deploy, and the log says so. Any
  other holder still fails the deploy.
- AC-6: Local builds, `docker-compose.local-build.yml` and the runtime images behave as before.

## 7. Release

- This changes Dockerfiles, two `.csproj` files and the deploy script, so it needs a new version.
- v2.9.0 is tagged on `722361a4`. Whether it reaches production depends on the run in progress.
- If v2.9.0 does not deploy, the fix ships as the next release, and that release carries v2.9.0's changes too.
- The number is the owner's call: v2.10.0 by the MINOR rule, or v2.9.1 as a hotfix from `prod`.
- The fix has no user-facing line of its own; the release section carries whatever else ships with it.
