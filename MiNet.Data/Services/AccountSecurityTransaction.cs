using System.Data;
using System.Security.Cryptography;
using System.Text;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Storage;
using MiNet.Data.Models;

namespace MiNet.Data.Services;

internal static class AccountSecurityTransaction
{
    public sealed class Scope : IAsyncDisposable
    {
        private readonly IDbContextTransaction? _ownedTransaction;
        private bool _completed;

        public Scope(IDbContextTransaction? ownedTransaction)
        {
            _ownedTransaction = ownedTransaction;
        }

        public bool OwnsTransaction => _ownedTransaction != null;

        public async Task CommitIfOwnedAsync(CancellationToken cancellationToken = default)
        {
            if (_ownedTransaction != null && !_completed)
            {
                await _ownedTransaction.CommitAsync(cancellationToken);
                _completed = true;
            }
        }

        public async ValueTask DisposeAsync()
        {
            if (_ownedTransaction != null)
            {
                await _ownedTransaction.DisposeAsync();
            }
        }
    }

    public static async Task<Scope> BeginOrJoinAccountLockAsync(
        AppDbContext db,
        int userId,
        CancellationToken cancellationToken = default)
    {
        var owned = db.Database.CurrentTransaction == null
            ? await db.Database.BeginTransactionAsync(IsolationLevel.ReadCommitted, cancellationToken)
            : null;
        try
        {
            await LockAccountAsync(db, userId);
            return new Scope(owned);
        }
        catch
        {
            if (owned != null)
                await owned.DisposeAsync();
            throw;
        }
    }

    public static async Task<Scope> BeginOrJoinAsync(
        AppDbContext db,
        CancellationToken cancellationToken = default)
    {
        var owned = db.Database.CurrentTransaction == null
            ? await db.Database.BeginTransactionAsync(IsolationLevel.ReadCommitted, cancellationToken)
            : null;
        return new Scope(owned);
    }

    public static Task LockAccountAsync(AppDbContext db, int userId) =>
        ParityQueries.LockAsync(db, $"minet:profile:{userId}");

    public static Task LockProviderKeyAsync(AppDbContext db, string provider, string providerKey) =>
        ParityQueries.LockAsync(db, $"minet:login:{provider}:{Sha256Hex(providerKey)}");

    public static Task LockEmailAsync(AppDbContext db, string normalizedEmail) =>
        ParityQueries.LockAsync(db, $"minet:email:{Sha256Hex(normalizedEmail)}");

    public static async Task<User?> ReloadLockedUserAsync(AppDbContext db, int userId)
    {
        var tracked = db.ChangeTracker.Entries<User>().FirstOrDefault(e => e.Entity.Id == userId);
        if (tracked != null)
        {
            // Detach any stale snapshot loaded before the lock so UserManager/EF reads committed DB state.
            tracked.State = EntityState.Detached;
        }

        if (db.Database.IsSqlServer())
        {
            return await db.Users
                .FromSqlInterpolated($"SELECT * FROM [dbo].[Users] WITH (UPDLOCK, HOLDLOCK) WHERE [Id] = {userId}")
                .SingleOrDefaultAsync();
        }

        return await db.Users.SingleOrDefaultAsync(u => u.Id == userId);
    }

    public static string Sha256Hex(string input) =>
        Convert.ToHexString(SHA256.HashData(Encoding.UTF8.GetBytes(input)));
}
