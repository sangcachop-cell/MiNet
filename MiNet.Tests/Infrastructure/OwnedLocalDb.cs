using System.Text.RegularExpressions;
using Microsoft.Data.SqlClient;

namespace MiNet.Tests.Infrastructure;

/// <summary>Owns exactly one new database; it never accepts a caller-provided database or connection string.</summary>
internal sealed class OwnedLocalDb : IAsyncDisposable
{
    internal const string Prefix = "MiNetAuditTests_";
    internal const string Server = @"(localdb)\MSSQLLocalDB";
    private readonly string _ownedName = Prefix + Guid.NewGuid().ToString("N");
    private bool _created;

    public string Name => _ownedName;
    public string ConnectionString => BuildConnectionString(_ownedName);

    internal static void ValidateOwnedName(string candidate, string ownedName)
    {
        if (!Regex.IsMatch(candidate, @"\AMiNetAuditTests_[a-f0-9]{32}\z") ||
            !string.Equals(candidate, ownedName, StringComparison.Ordinal))
            throw new InvalidOperationException("Refusing to access a database not owned by this fixture.");
    }

    private static string BuildConnectionString(string catalog) => new SqlConnectionStringBuilder
    {
        DataSource = Server,
        InitialCatalog = catalog,
        IntegratedSecurity = true,
        Encrypt = false,
        TrustServerCertificate = true,
        Pooling = false,
        MultipleActiveResultSets = true,
        ConnectTimeout = 30
    }.ConnectionString;

    public void AssertConnection(string? connectionString)
    {
        var actual = new SqlConnectionStringBuilder(connectionString);
        ValidateOwnedName(actual.InitialCatalog, _ownedName);
        if (!string.Equals(actual.DataSource, Server, StringComparison.OrdinalIgnoreCase))
            throw new InvalidOperationException("The fixture must use its fixed LocalDB server.");
    }

    public async Task CreateAsync()
    {
        ValidateOwnedName(_ownedName, _ownedName);
        if (_created)
            throw new InvalidOperationException("The fixture database has already been created.");

        await using var master = new SqlConnection(BuildConnectionString("master"));
        await master.OpenAsync();
        await using var exists = new SqlCommand("SELECT DB_ID(@name)", master);
        exists.Parameters.AddWithValue("@name", _ownedName);
        if (await exists.ExecuteScalarAsync() is not DBNull)
            throw new InvalidOperationException("Refusing to reuse an existing database.");

        // The identifier is generated internally and checked against a strict prefix + GUID allowlist.
        await using var create = new SqlCommand($"CREATE DATABASE [{_ownedName}]", master) { CommandTimeout = 120 };
        await create.ExecuteNonQueryAsync();
        _created = true;
        Console.WriteLine($"Created isolated SQL fixture database: {_ownedName}");
    }

    public async ValueTask DisposeAsync()
    {
        if (!_created)
            return;
        ValidateOwnedName(_ownedName, _ownedName);
        await using var master = new SqlConnection(BuildConnectionString("master"));
        await master.OpenAsync();
        await using var drop = new SqlCommand(
            $"IF DB_ID(@name) IS NOT NULL BEGIN ALTER DATABASE [{_ownedName}] SET SINGLE_USER WITH ROLLBACK IMMEDIATE; DROP DATABASE [{_ownedName}]; END",
            master) { CommandTimeout = 120 };
        drop.Parameters.AddWithValue("@name", _ownedName);
        await drop.ExecuteNonQueryAsync();
        await using var check = new SqlCommand("SELECT DB_ID(@name)", master);
        check.Parameters.AddWithValue("@name", _ownedName);
        if (await check.ExecuteScalarAsync() is not DBNull)
            throw new InvalidOperationException("Fixture database cleanup did not complete.");
        _created = false;
        Console.WriteLine($"Dropped and verified isolated SQL fixture database: {_ownedName}");
    }
}
