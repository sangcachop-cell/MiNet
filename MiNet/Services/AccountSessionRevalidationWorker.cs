using Microsoft.EntityFrameworkCore;
using MiNet.Data;
using MiNet.Data.Helpers;
using MiNet.Data.Services;

namespace MiNet.Services;

public sealed class AccountSessionRevalidationWorker : BackgroundService
{
    private readonly IServiceScopeFactory _scopeFactory;
    private readonly IAccountConnectionRegistry _registry;
    private readonly ILogger<AccountSessionRevalidationWorker> _logger;

    public AccountSessionRevalidationWorker(
        IServiceScopeFactory scopeFactory,
        IAccountConnectionRegistry registry,
        ILogger<AccountSessionRevalidationWorker> logger)
    {
        _scopeFactory = scopeFactory;
        _registry = registry;
        _logger = logger;
    }

    protected override async Task ExecuteAsync(CancellationToken stoppingToken)
    {
        using var timer = new PeriodicTimer(TimeSpan.FromSeconds(5));
        try
        {
            while (await timer.WaitForNextTickAsync(stoppingToken))
            {
                try
                {
                    await RevalidateAsync(stoppingToken);
                }
                catch (OperationCanceledException) when (stoppingToken.IsCancellationRequested)
                {
                    return;
                }
                catch (Exception ex)
                {
                    _logger.LogWarning(ex, "Account session revalidation tick failed.");
                }
            }
        }
        catch (OperationCanceledException) when (stoppingToken.IsCancellationRequested)
        {
        }
    }

    private async Task RevalidateAsync(CancellationToken cancellationToken)
    {
        var snapshot = _registry.SnapshotConnections();
        if (snapshot.Count == 0)
            return;

        var userIds = snapshot.Select(c => c.UserId).Distinct().ToList();
        await using var scope = _scopeFactory.CreateAsyncScope();
        var db = scope.ServiceProvider.GetRequiredService<AppDbContext>();
        var states = await db.Users.AsNoTracking()
            .Where(u => userIds.Contains(u.Id))
            .Select(u => new { u.Id, u.IsDeleted, u.LockoutEnabled, u.LockoutEnd, u.SecurityStamp })
            .ToDictionaryAsync(u => u.Id, cancellationToken);

        var now = DateTimeOffset.UtcNow;
        foreach (var connection in snapshot)
        {
            var valid = states.TryGetValue(connection.UserId, out var user) &&
                        !user.IsDeleted &&
                        (!user.LockoutEnabled || !user.LockoutEnd.HasValue || user.LockoutEnd <= now) &&
                        !string.IsNullOrWhiteSpace(user.SecurityStamp) &&
                        (connection.IsBearer
                            ? SecurityStampFingerprint.Matches(connection.UserId, user.SecurityStamp, connection.CredentialStamp)
                            : string.Equals(connection.CredentialStamp, user.SecurityStamp, StringComparison.Ordinal));

            if (!valid)
            {
                _registry.Unregister(connection.ConnectionId);
                try
                {
                    connection.Abort();
                }
                catch
                {
                }
            }
        }
    }
}
