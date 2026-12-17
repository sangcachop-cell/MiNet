# MiNet Oracle integration tests

These xUnit tests exercise the real ASP.NET Core application and its Oracle services through `SqlAppFixture`. HTTP requests use `WebApplicationFactory<Program>`; service calls resolve the application's registrations in fresh dependency injection scopes. Database setup and assertions use Oracle Database via `Oracle.EntityFrameworkCore`, never EF InMemory or SQLite.

## Windows prerequisites

- **Oracle AI Database 26ai Free** (or Oracle Database 23ai Free) running on `localhost:1521/FREEPDB1`.
- Provisioned `MINET` and `MINET_TEST_ADMIN` users via `scripts/oracle-setup.sql` (including `GRANT EXECUTE ON SYS.DBMS_LOCK ... WITH GRANT OPTION`).
- User environment variable `MINET_TEST_ORACLE_ADMIN` set to the `MINET_TEST_ADMIN` connection string (e.g. `User Id=MINET_TEST_ADMIN;Password=<pw>;Data Source=localhost:1521/FREEPDB1`).
- .NET 10 SDK (`net10.0`).
- Each test fixture creates an isolated throwaway Oracle user/schema (`MINET_TEST_<16_HEX>`), applies `MiNet.Data/OracleMigrations`, runs the suite, and drops the user with `DROP USER ... CASCADE` during `DisposeAsync`.

## Build and run

```powershell
dotnet build .\MiNet.sln -c Release --nologo
dotnet test .\MiNet.Tests\MiNet.Tests.csproj -c Release --no-build
```
