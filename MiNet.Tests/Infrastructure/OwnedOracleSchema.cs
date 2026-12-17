using System.Text.RegularExpressions;
using Oracle.ManagedDataAccess.Client;

namespace MiNet.Tests.Infrastructure;

/// <summary>Owns exactly one throwaway Oracle schema/user; refuses to touch any other user.</summary>
internal sealed class OwnedOracleSchema : IAsyncDisposable
{
    internal const string AdminEnvVar = "MINET_TEST_ORACLE_ADMIN";
    internal const string Prefix = "MINET_TEST_";
    private readonly string _ownedName = Prefix + Guid.NewGuid().ToString("N")[..16].ToUpperInvariant();
    private readonly string _password = "Mt!" + Guid.NewGuid().ToString("N")[..20];
    private string? _adminConnectionString;
    private string? _dataSource;
    private bool _created;

    public string Name => _ownedName;
    public string ConnectionString => BuildConnectionString(_ownedName, _password, _dataSource
        ?? throw new InvalidOperationException("The fixture schema has not been created yet."));

    internal static void ValidateOwnedName(string candidate, string ownedName)
    {
        if (!Regex.IsMatch(candidate, @"\AMINET_TEST_[A-F0-9]{16}\z") ||
            !string.Equals(candidate, ownedName, StringComparison.Ordinal))
            throw new InvalidOperationException("Refusing to access an Oracle schema not owned by this fixture.");
    }

    private static string ResolveAdminConnectionString()
    {
        var cs = Environment.GetEnvironmentVariable(AdminEnvVar)
                 ?? Environment.GetEnvironmentVariable(AdminEnvVar, EnvironmentVariableTarget.User);
        if (string.IsNullOrWhiteSpace(cs))
            throw new InvalidOperationException($"Set {AdminEnvVar} to run Oracle integration tests.");
        return cs;
    }

    private static string BuildConnectionString(string userId, string password, string dataSource) =>
        new OracleConnectionStringBuilder
        {
            UserID = userId,
            Password = password,
            DataSource = dataSource,
            Pooling = true,
            ConnectionTimeout = 30
        }.ConnectionString;

    public void AssertConnection(string? connectionString)
    {
        var actual = new OracleConnectionStringBuilder(connectionString);
        ValidateOwnedName(actual.UserID, _ownedName);
        if (_dataSource != null && !string.Equals(actual.DataSource, _dataSource, StringComparison.OrdinalIgnoreCase))
            throw new InvalidOperationException("The fixture must use its fixed Oracle DataSource.");
    }

    public async Task CreateAsync()
    {
        ValidateOwnedName(_ownedName, _ownedName);
        if (_created)
            throw new InvalidOperationException("The fixture schema has already been created.");

        _adminConnectionString = ResolveAdminConnectionString();
        var adminBuilder = new OracleConnectionStringBuilder(_adminConnectionString);
        _dataSource = adminBuilder.DataSource;

        await using var admin = new OracleConnection(_adminConnectionString);
        await admin.OpenAsync();

        await using (var exists = new OracleCommand("SELECT COUNT(*) FROM ALL_USERS WHERE USERNAME = :p_name", admin))
        {
            exists.Parameters.Add(new OracleParameter("p_name", _ownedName));
            if (Convert.ToInt32(await exists.ExecuteScalarAsync()) > 0)
                throw new InvalidOperationException("Refusing to reuse an existing Oracle user.");
        }

        // Identifier is internally generated and validated against the strict prefix + hex allowlist.
        await ExecAsync(admin, $"CREATE USER {_ownedName} IDENTIFIED BY \"{_password}\" DEFAULT TABLESPACE USERS QUOTA UNLIMITED ON USERS");
        await ExecAsync(admin, $"GRANT CREATE SESSION, CREATE TABLE, CREATE SEQUENCE, CREATE TRIGGER, CREATE VIEW, CREATE PROCEDURE TO {_ownedName}");
        await ExecAsync(admin, $"GRANT EXECUTE ON SYS.DBMS_LOCK TO {_ownedName}");

        _created = true;
        Console.WriteLine($"Created isolated Oracle fixture schema: {_ownedName}");
    }

    public async ValueTask DisposeAsync()
    {
        if (!_created || _adminConnectionString == null)
            return;

        ValidateOwnedName(_ownedName, _ownedName);
        OracleConnection.ClearAllPools();

        await using var admin = new OracleConnection(_adminConnectionString);
        await admin.OpenAsync();

        Exception? lastError = null;
        for (var attempt = 0; attempt < 10; attempt++)
        {
            try
            {
                await ExecAsync(admin, $"DROP USER {_ownedName} CASCADE");
                lastError = null;
                break;
            }
            catch (OracleException ex) when (ex.Number == 1940) // ORA-01940: cannot drop a user that is currently connected
            {
                OracleConnection.ClearAllPools();
                lastError = ex;
                await Task.Delay(300);
            }
        }
        if (lastError != null)
            throw lastError;

        await using var check = new OracleCommand("SELECT COUNT(*) FROM ALL_USERS WHERE USERNAME = :p_name", admin);
        check.Parameters.Add(new OracleParameter("p_name", _ownedName));
        if (Convert.ToInt32(await check.ExecuteScalarAsync()) > 0)
            throw new InvalidOperationException("Fixture Oracle schema cleanup did not complete.");

        _created = false;
        Console.WriteLine($"Dropped and verified isolated Oracle fixture schema: {_ownedName}");
    }

    private static async Task ExecAsync(OracleConnection conn, string sql)
    {
        await using var cmd = new OracleCommand(sql, conn) { CommandTimeout = 120 };
        await cmd.ExecuteNonQueryAsync();
    }
}
