# Deployment and operations gates

This is an operator runbook, not evidence that a deployment has happened. Keep the release blocked until every applicable acceptance item has recorded evidence. The current realtime trackers, OAuth code store and bounded chat push queue are **single-instance/in-memory**; this build is not a multi-node deployment contract.

## 1. Prepare an isolated staging environment

- Use a supported ASP.NET Core runtime matching the project's target and a SQL Server instance. Review the support lifecycle of .NET 9 before production; a framework upgrade needs its own build and compatibility verification.
- Provision a public HTTPS domain, valid certificate, WebSocket-capable reverse proxy, SQL backup storage and persistent writable media storage outside the disposable release directory.
- Set `ASPNETCORE_ENVIRONMENT=Production` (or `Staging`), never `Development` or `Testing` on a public host. Those two local environments intentionally retain fixture-compatible passwords and do not enforce production HTTPS/rate limiting.
- Run a single application instance until shared presence/call tracking, distributed throttling, durable queues and a SignalR backplane have been implemented and load-tested.
- Set `AllowedHosts` to the actual host names. Restrict SQL/media/management ports with network policy. Do not expose LocalDB or use the checked-in development connection string in staging.

## 2. Supply configuration through the host's secret store

Do not commit credentials, service-account JSON, `.env` files or local connection overrides.

| Configuration | Requirement |
| --- | --- |
| `ConnectionStrings__DefaultConnection` | Dedicated SQL Server database/login with encrypted transport and a valid server certificate. Startup still applies EF migrations; coordinate its schema permissions and backup policy. |
| `Jwt__Key`, `Jwt__Issuer`, `Jwt__Audience` | A high-entropy signing key of at least 32 characters and deployment-specific issuer/audience. Rotate with a documented session-expiry window. |
| `Auth__GitHub__ClientId`, `Auth__GitHub__ClientSecret` | OAuth application credentials; register the exact HTTPS `/signin-github` callback. Web and mobile OAuth must complete a real round trip. |
| `Cors__AllowedOrigins__0` etc. | Exact HTTPS origins only, no wildcard or `null`. Test browser preflight, credentials and media separately. |
| `Security__KnownProxies__0` etc. | Only explicitly trusted reverse-proxy IPs. Forwarded headers accept one hop; never trust an arbitrary caller's `X-Forwarded-For` or `X-Forwarded-Proto`. |
| `Security__AuthPermitLimit` | Credential requests per client IP per minute; default 10, bounded to 1–100, no queue. This is per-instance and can affect users sharing a NAT. Tune from measured traffic, not by disabling controls. |
| `Fcm__Enabled` and FCM service-account options | Enable only with provisioned secret-store credentials and corresponding Firebase client configuration. A local recording/no-op sender is not delivery evidence. |
| `IceServers` | Public STUN/TURN configuration and short-lived TURN credentials as defined by the application's options. Do not ship long-lived shared TURN secrets in a client bundle. |

See the option classes for the exact FCM/ICE fields before provisioning. They are intentionally not invented or duplicated here. Configure the reverse proxy to strip inbound forwarded headers, supply its own, forward WebSocket upgrade traffic and use timeouts appropriate for `/chatHub`, `/notificationHub` and `/callHub`.

## 3. Build, backup, migrate and deploy

1. Record the source revision, reviewed diff, dependency lockfiles and CI run. CI configuration alone is not a successful CI run.
2. Restore the last backup into an isolated database and rehearse all pending migrations against representative data. Verify duplicate membership cleanup, owner succession, legacy null timestamps, call foreign keys and device registration fences. Preserve historical migration files.
3. Create and verify a restorable backup immediately before deployment. Record operator, backup identifier, schema version and a rollback decision window.
4. Build and test the same source:

   ```powershell
   dotnet build MiNet.sln --configuration Release
   dotnet test MiNet.Tests/MiNet.Tests.csproj --configuration Release --no-build
   dotnet publish MiNet/MiNet.csproj --configuration Release --output artifacts/publish
   ```

5. Stop or drain the one instance and deploy the reviewed artifact. Keep media and secrets outside the artifact. Startup deliberately retains `Database.MigrateAsync()`; do not start several migration writers simultaneously.
6. Production/staging requires 12-character mixed-case, digit and symbol passwords. Startup ensures missing roles exist but creates known demo users **only in Development**. Provision the first real administrator using an operator-controlled Identity workflow. Existing legacy demo accounts are not automatically deleted: disable/rotate them and revoke existing sessions before exposure.
7. Refresh the deployed page and verify actual HTTPS/WSS behavior at the deployed URL. Building locally or starting another server does not update an existing deployment.

## 4. Health, monitoring and smoke acceptance

- `GET /health/live`: anonymous, process liveness only; does not execute the database check.
- `GET /health/ready`: anonymous SQL connectivity check; return 503 when unhealthy. Both use a generic body and non-cacheable responses, without connection details.
- HTTP redirects to HTTPS with 308 in production-like environments. HTTPS emits HSTS for 180 days; subdomains and preload are deliberately not opted in automatically.
- Responses include `nosniff`, same-origin frame protection, a referrer policy and self-only camera/microphone permissions. A strict CSP still needs an inventory/refactor of existing inline and external assets; do not claim a strict CSP from these headers.
- Credential POSTs and password changes are rate-limited per IP. Verify 429 `application/problem+json` and `Retry-After`, valid login, lockout, refresh, Cookie and hub token expiry.
- Check SQL rows and response DTOs using disposable staging users: valid token 200, no token 401, foreign-owner 403, deleted/private data visibility and upload rejection. Never use production personal data as a test fixture.
- Complete real GitHub OAuth, FCM foreground/background/token rotation/logout, two-device chat and a two-network audio/video call. Prove TURN relay on restrictive networks, not only local peer-to-peer or fake camera tests.
- Record request/error rate, latency percentiles, CPU/memory, SQL query count/plans, queue drops and media failures with token/password/OAuth/SDP/ICE redaction. Avoid query-string token logging by the proxy or application telemetry.

## 5. Rollback and retention

A code rollback is not an EF schema rollback. Do not automatically call `database update` to an earlier migration against production. Stop writes, compare backward compatibility and restore the rehearsed backup into a replacement database when required; preserve the failed deployment and logs for diagnosis. Test SQL/media restoration and health/smoke checks before switching traffic.

Before release, define and implement retention/cleanup for expired stories and files, soft-deleted posts, refresh/device-token fences, reports and call history. This runbook is not that cleanup implementation. Prove capacity, authorization and distributed failure behavior before removing the single-instance restriction.
