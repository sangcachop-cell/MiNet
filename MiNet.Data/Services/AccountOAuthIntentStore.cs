using System.Security.Cryptography;
using System.Text;
using Microsoft.Extensions.Caching.Memory;
using Microsoft.IdentityModel.Tokens;

namespace MiNet.Data.Services;

public sealed class AccountOAuthIntentStore : IAccountOAuthIntentStore
{
    private const string SecretPrefix = "acc-oauth-secret:";
    private const string IdPrefix = "acc-oauth-id:";

    private readonly IMemoryCache _cache;
    private readonly object _gate = new();

    public AccountOAuthIntentStore(IMemoryCache cache)
    {
        _cache = cache;
    }

    public (string OpaqueSecret, AccountOAuthIntent Intent) CreateIntent(
        int userId,
        string securityStampHash,
        string loginProvider,
        string purpose,
        string redirectUri,
        string codeChallenge,
        string state,
        TimeSpan ttl)
    {
        var opaqueSecret = Base64UrlEncoder.Encode(RandomNumberGenerator.GetBytes(32));
        var intentId = Base64UrlEncoder.Encode(RandomNumberGenerator.GetBytes(24));
        var expiresAt = DateTime.Now.Add(ttl);
        var intent = new AccountOAuthIntent(
            intentId,
            userId,
            securityStampHash,
            loginProvider,
            purpose,
            redirectUri,
            codeChallenge,
            state,
            expiresAt,
            AccountOAuthIntentStage.Started);

        var secretHash = Hash(opaqueSecret);
        var cacheOptions = new MemoryCacheEntryOptions { AbsoluteExpirationRelativeToNow = ttl };
        lock (_gate)
        {
            _cache.Set(SecretPrefix + secretHash, intentId, cacheOptions);
            _cache.Set(IdPrefix + intentId, intent, cacheOptions);
        }

        return (opaqueSecret, intent);
    }

    public bool TryAdvanceToProviderReturned(string opaqueSecret, out AccountOAuthIntent? intent)
    {
        intent = null;
        if (string.IsNullOrWhiteSpace(opaqueSecret))
            return false;

        var secretHash = Hash(opaqueSecret.Trim());
        lock (_gate)
        {
            if (!_cache.TryGetValue(SecretPrefix + secretHash, out string? intentId) || string.IsNullOrEmpty(intentId))
                return false;
            _cache.Remove(SecretPrefix + secretHash);

            if (!_cache.TryGetValue(IdPrefix + intentId, out AccountOAuthIntent? current) || current == null)
                return false;
            if (DateTime.Now >= current.ExpiresAt || current.Stage != AccountOAuthIntentStage.Started)
            {
                _cache.Remove(IdPrefix + intentId);
                return false;
            }

            var remaining = current.ExpiresAt - DateTime.Now;
            if (remaining <= TimeSpan.Zero)
            {
                _cache.Remove(IdPrefix + intentId);
                return false;
            }

            var updated = current with { Stage = AccountOAuthIntentStage.ProviderReturned };
            _cache.Set(IdPrefix + intentId, updated, new MemoryCacheEntryOptions { AbsoluteExpirationRelativeToNow = remaining });
            intent = updated;
            return true;
        }
    }

    public bool TryPeek(string intentId, out AccountOAuthIntent? intent)
    {
        intent = null;
        if (string.IsNullOrWhiteSpace(intentId))
            return false;

        lock (_gate)
        {
            if (!_cache.TryGetValue(IdPrefix + intentId, out AccountOAuthIntent? current) || current == null)
                return false;
            if (DateTime.Now >= current.ExpiresAt)
            {
                _cache.Remove(IdPrefix + intentId);
                return false;
            }

            intent = current;
            return true;
        }
    }

    public bool TryComplete(string intentId, int expectedUserId, string expectedPurpose, out AccountOAuthIntent? intent)
    {
        intent = null;
        if (string.IsNullOrWhiteSpace(intentId))
            return false;

        lock (_gate)
        {
            if (!_cache.TryGetValue(IdPrefix + intentId, out AccountOAuthIntent? current) || current == null)
                return false;
            _cache.Remove(IdPrefix + intentId);

            if (DateTime.Now >= current.ExpiresAt ||
                current.Stage != AccountOAuthIntentStage.ProviderReturned ||
                current.UserId != expectedUserId ||
                !string.Equals(current.Purpose, expectedPurpose, StringComparison.Ordinal))
            {
                return false;
            }

            intent = current with { Stage = AccountOAuthIntentStage.Completed };
            return true;
        }
    }

    public void Remove(string intentId)
    {
        if (string.IsNullOrWhiteSpace(intentId))
            return;

        lock (_gate)
        {
            _cache.Remove(IdPrefix + intentId);
        }
    }

    private static string Hash(string input) =>
        Convert.ToHexString(SHA256.HashData(Encoding.UTF8.GetBytes(input)));
}
