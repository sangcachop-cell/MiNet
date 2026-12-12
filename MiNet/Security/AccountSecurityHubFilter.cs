using System.Security.Claims;
using Microsoft.AspNetCore.Identity;
using Microsoft.AspNetCore.SignalR;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Options;
using MiNet.Data;
using MiNet.Data.Helpers;
using MiNet.Data.Helpers.Constants;
using MiNet.Data.Services;

namespace MiNet.Security;

public sealed class AccountSecurityHubFilter : IHubFilter
{
    private readonly IServiceScopeFactory _scopeFactory;
    private readonly IAccountConnectionRegistry _registry;

    public AccountSecurityHubFilter(
        IServiceScopeFactory scopeFactory,
        IAccountConnectionRegistry registry)
    {
        _scopeFactory = scopeFactory;
        _registry = registry;
    }

    public async Task OnConnectedAsync(HubLifetimeContext context, Func<HubLifetimeContext, Task> next)
    {
        var validated = await ValidatePrincipalAsync(context.Context);
        if (!validated.Valid)
        {
            context.Context.Abort();
            return;
        }

        var connectionId = context.Context.ConnectionId;
        var hubContext = context.Context;
        _registry.Register(
            connectionId,
            validated.UserId,
            validated.IsBearer,
            validated.CredentialStamp!,
            () => hubContext.Abort());

        // Re-validate after registration to catch revocations that committed between auth and Register.
        var revalidated = await ValidatePrincipalAsync(context.Context);
        if (!revalidated.Valid || revalidated.UserId != validated.UserId)
        {
            _registry.Unregister(connectionId);
            context.Context.Abort();
            return;
        }

        await next(context);
    }

    public async Task OnDisconnectedAsync(
        HubLifetimeContext context,
        Exception? exception,
        Func<HubLifetimeContext, Exception?, Task> next)
    {
        _registry.Unregister(context.Context.ConnectionId);
        await next(context, exception);
    }

    public async ValueTask<object?> InvokeMethodAsync(
        HubInvocationContext invocationContext,
        Func<HubInvocationContext, ValueTask<object?>> next)
    {
        var validated = await ValidatePrincipalAsync(invocationContext.Context);
        if (!validated.Valid)
        {
            _registry.Unregister(invocationContext.Context.ConnectionId);
            invocationContext.Context.Abort();
            throw new HubException("Your session has expired or been revoked. Please sign in again.");
        }

        return await next(invocationContext);
    }

    private async Task<(bool Valid, int UserId, bool IsBearer, string? CredentialStamp)> ValidatePrincipalAsync(
        HubCallerContext callerContext)
    {
        var principal = callerContext.User;
        if (principal?.Identity?.IsAuthenticated != true)
            return default;

        var idClaims = principal.FindAll(ClaimTypes.NameIdentifier)
            .Select(c => c.Value)
            .Distinct(StringComparer.Ordinal)
            .ToList();
        if (idClaims.Count != 1 || !int.TryParse(idClaims[0], out var userId) || userId <= 0)
            return default;

        var bearerStamps = principal.FindAll(CustomClaim.SecurityStampHash).Select(c => c.Value).ToList();
        await using var scope = _scopeFactory.CreateAsyncScope();
        var identityOptions = scope.ServiceProvider.GetRequiredService<IOptions<IdentityOptions>>().Value;
        var cookieStampType = identityOptions.ClaimsIdentity.SecurityStampClaimType;
        var cookieStamps = principal.FindAll(cookieStampType).Select(c => c.Value).ToList();

        if (bearerStamps.Count > 1 || cookieStamps.Count > 1 || (bearerStamps.Count > 0 && cookieStamps.Count > 0))
            return default;

        var isBearer = bearerStamps.Count == 1;
        var isCookie = cookieStamps.Count == 1;
        if (!isBearer && !isCookie)
            return default;

        var db = scope.ServiceProvider.GetRequiredService<AppDbContext>();
        var user = await db.Users.AsNoTracking()
            .Where(u => u.Id == userId)
            .Select(u => new { u.Id, u.IsDeleted, u.LockoutEnabled, u.LockoutEnd, u.SecurityStamp })
            .SingleOrDefaultAsync();

        var now = DateTimeOffset.UtcNow;
        if (user == null || user.IsDeleted || (user.LockoutEnabled && user.LockoutEnd.HasValue && user.LockoutEnd > now))
            return default;

        if (string.IsNullOrWhiteSpace(user.SecurityStamp))
            return default;

        if (isBearer)
        {
            var stampHash = bearerStamps[0];
            if (!SecurityStampFingerprint.Matches(userId, user.SecurityStamp, stampHash))
                return default;
            return (true, userId, true, stampHash);
        }

        var rawStamp = cookieStamps[0];
        if (!string.Equals(rawStamp, user.SecurityStamp, StringComparison.Ordinal))
            return default;
        return (true, userId, false, rawStamp);
    }
}
