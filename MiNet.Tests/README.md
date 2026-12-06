# MiNet SQL integration tests

These xUnit tests exercise the real ASP.NET Core application and its SQL Server services through `SqlAppFixture`. HTTP requests use `WebApplicationFactory<Program>`; service calls resolve the application's registrations in fresh dependency injection scopes. Database setup and assertions use SQL Server through EF Core, never EF InMemory or SQLite.

## Windows prerequisites

- Windows with SQL Server Express LocalDB installed, including the `(localdb)\MSSQLLocalDB` instance. The Visual Studio Installer's SQL Server Express LocalDB component or the SQL Server Express LocalDB installer can provide it.
- A .NET SDK capable of building the solution's `net10.0` projects, and the .NET 10 LTS / ASP.NET Core 10 runtime needed by the test host.
- NuGet access for the first restore, or an already populated package cache.
- Run as a Windows account that can connect to its LocalDB instance with integrated security and create/drop a disposable test database. No SQL login or production credentials are needed.
- Keep the complete migration chain in `MiNet.Data/Migrations`: the 28-migration baseline, `20261205070922_Add_P1_Chat_And_User_CreatedAt`, `20261205121718_Add_P2_Call_Sessions`, and `20261205181313_Add_DeviceTokenRegistrationSequence` (31 migrations at this checkpoint). Preserve historical migrations. Startup applies migrations; the fixture neither scaffolds another migration nor substitutes `EnsureCreated`. A fresh-database run does not, by itself, prove an upgrade of a pre-existing production database.

A missing LocalDB installation, migration failure, or schema/model mismatch is a test setup failure. These tests deliberately do not fall back to an in-memory provider or a different database.

## Build and run

If an existing application owns the default output DLLs, leave that process running and isolate build/test artifacts with `--artifacts-path .audit/test-build` on both commands. Use the same artifacts path for the matching build and test. Do not use `--no-build` against a stale default build. This still runs the real application and SQL provider.

Run these PowerShell commands from the repository root when source changes justify another verification run:

```powershell
dotnet build .\MiNet.sln --nologo
dotnet test .\MiNet.Tests\MiNet.Tests.csproj --no-build --filter "Category=SqlIntegration" --logger "console;verbosity=normal"
```

Run just the chat regression class:

```powershell
dotnet test .\MiNet.Tests\MiNet.Tests.csproj --no-build --filter "FullyQualifiedName~MiNet.Tests.ChatRegressionTests" --logger "console;verbosity=normal"
```

Run all tests, including the database-name safety unit tests:

```powershell
dotnet test .\MiNet.Tests\MiNet.Tests.csproj --no-build --logger "console;verbosity=normal"
```

If you built a configuration other than Debug, pass the same `--configuration` to both build and test. `--no-build` assumes the preceding build includes the current test sources; omit it when intentionally rebuilding. The SQL integration collection disables parallel test execution; the concurrent-read regression itself intentionally issues simultaneous service calls in separate scopes.

## Verification scope and local evidence

Run the current suite instead of treating historical test counts as a release guarantee. Keep the console log, source revision, command, exit code, and TRX together for each run. Audit logs and handoff receipts are local artifacts, not repository dependencies. To save a fresh TRX after building the matching source:

```powershell
dotnet test .\MiNet.Tests\MiNet.Tests.csproj --no-build --logger "trx;LogFileName=backend.trx" --results-directory .audit/test-results
```

The suite covers SQL chat/ownership/read cursors, account and Cookie state, refresh revocation, actual image signatures and owned-upload cleanup, Stories DTO/visibility/ownership, device registration fences, SignalR authentication expiry, Call lifecycle/participant binding, moderation transactions, and digest failure/retry behavior. Inspect each regression class for its exact scope. Image signature checks are not full decoding or malware scanning. Test doubles for GitHub and push are not real OAuth, FCM delivery, public HTTPS/WSS, TURN, or device acceptance. A build or passing service test does not prove end-to-end media or production scale.

## Owned database safety and cleanup

`OwnedLocalDb` generates one fresh database name per fixture: `MiNetAuditTests_` followed by a 32-character lowercase hexadecimal GUID. It does not accept a database name or connection string from the caller. It connects only to `(localdb)\MSSQLLocalDB`, with Windows integrated security.

The fixture checks that the generated database does **not** already exist before creating it. It refuses to reuse an existing database, even when that database has a matching prefix. The test factory overrides `DefaultConnection` and replaces the EF registrations with the owned connection. `WithDbAsync` checks the exact owned name and server before exposing a context; the chat service-scope helper repeats that guard before resolving `IChatService`. Startup also checks that the provider is SQL Server and that the database has applied migrations with none pending.

Never point these tests at `MiNet`, `MiNetDb`, another developer's database, an audit database from another run, a production database, or **any pre-existing database**. Do not edit application settings, inject a different connection string, or weaken the fixture guard to make a test pass. A name prefix, a valid-looking GUID, or a database being empty is not proof of ownership.

Normal fixture disposal stops the application and drops **only the exact database this fixture successfully created**, then verifies that its database no longer exists. The fixture logs these ownership/lifecycle messages:

```text
Created isolated SQL fixture database: MiNetAuditTests_<this-run-guid>
Dropped and verified isolated SQL fixture database: MiNetAuditTests_<this-run-guid>
```

Rows are intentionally left in that disposable database between tests; each test creates distinct users and rooms, and final fixture disposal removes the whole owned database. There is no per-test deletion against application databases.

If the test process is forcibly terminated, automatic disposal may not run. Preserve the complete creation log for that run. Any manual cleanup must be limited to that **one exact full name** on the fixed LocalDB server, with independent evidence that this specific run created it. If ownership is uncertain, leave it alone and report it. Never enumerate/drop databases by prefix, use wildcard cleanup, delete every GUID-named database, delete MDF/LDF files, or drop an unrelated existing database. Do not retry a name collision by deleting the database that already exists. A fresh test run generates a different GUID.

## External services and credentials

The test factory uses the `Testing` environment, a randomly generated test JWT signing key, deterministic GitHub responses, and a recording push service. FCM is disabled. Google/GitHub OAuth configuration uses test placeholders; no real OAuth flow is initiated. The weekly digest worker is removed from the fixture. Chat service persistence still uses the application's real implementation; queued chat push work can use the recording push replacement.

No production secrets, GitHub token, Firebase service account, real device token, external account, or existing user's password is required. Test accounts are created by the fixture inside its disposable database. The tests do not validate real GitHub OAuth or FCM delivery.

## Chat regression coverage

- A persisted read cursor never decreases after a stale request, preserves its timestamp on an ignored stale update, rejects a message from another room, and supports marking through the current latest message.
- Simultaneous read requests use separate service scopes and SQL contexts; the final cursor equals the greatest requested message ID.
- Forward catch-up drains 237 missed messages across three pages. All messages share a timestamp; IDs define the order. The first response establishes a fixed `throughId`, and messages inserted afterward remain for the next catch-up cycle even though `latestMessageId` advances. Anchored queries ignore offset `skip`, and exhausted pages terminate cleanly.
- Backward history traverses 235 original messages while new messages are inserted between pages, with no duplicates, missing original IDs, or leakage of the new inserts into the older pages.
- Outsiders, removed members, and locked members cannot send, read, mute, rename, add/remove members, transfer ownership, leave, edit, or delete persisted room state. Whole-room snapshots check that rejected service operations changed nothing. HTTP checks cover the real conversation/message routes: outsider/removed requests return JSON 403; a previously issued JWT for a now-locked account returns JSON 401.
- Active members cannot exercise owner-only group operations or edit/delete another author's messages. An owner also cannot edit/delete a member's message. Author edits persist; saving identical content preserves the edit timestamp; deletion persists an empty tombstone that remains in ID history and cannot be edited or found by content search.
- An owner leaving promotes the earliest active membership, with membership ID as the tie-breaker. An older locked member is skipped. The successor can manage the room and transfer ownership; the former owner loses management rights, and a transfer to a locked member fails without changing room state.
- Mute persists for only the requesting member and suppresses push eligibility without clearing unread messages. Global unread totals include rooms outside a one-item page, a filtered result, or an empty offset page. Own, deleted, and system messages do not inflate unread counts; reading another room updates the global total.
- Successful chat JSON is checked for private Identity fields using the existing contract assertions.

## Design limits

The SQL fixture starts from a newly created database and applies the migration chain. These tests do not prove a legacy-data upgrade/backfill or validate deduplication of memberships that existed before the new migration. That needs a separately owned upgrade fixture and reviewed legacy seed data.

Bulk history setup writes messages through the guarded real SQL context to create large, tied-timestamp datasets efficiently. Ordinary message mutation, cursor, membership, ownership, mute, and unread behavior uses the real application service or HTTP routes. Bulk seeding itself does not exercise SignalR delivery, push enqueueing, or conversation timestamp updates; tests that need conversation ordering set those timestamps explicitly in their own rows.

There is no real SignalR/WebSocket client in this class. It does not assert event delivery/order, connection eviction, reconnect behavior in Flutter/Web, live unread badge races, actual push delivery, uploads, or external OAuth. The concurrency regression checks the final persisted read cursor under simultaneous calls; it does not force every possible SQL scheduling interleaving or measure throughput. Timestamp assertions use server-local `DateTime.Now`, matching application conventions.

A successful run applies only to its recorded source snapshot, command, and environment. Keep later failures visible; do not mark a test skipped or replace SQL Server to hide an unverified schema or behavior problem. Runtime/browser checks need separate evidence and do not change the SQL-only limits of `ChatRegressionTests`.
