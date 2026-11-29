using Microsoft.Extensions.Caching.Memory;
using Microsoft.Extensions.Options;
using Microsoft.IdentityModel.Tokens;
using MiNet.Data.Helpers.Options;
using System.Security.Cryptography;
using System.Text;

namespace MiNet.Data.Services
{
    public class MobileOAuthCodeStore : IMobileOAuthCodeStore
    {
        private const string CacheKeyPrefix = "mobile-oauth-code:";
        private const int DefaultAuthCodeMinutes = 2;

        private readonly IMemoryCache _cache;
        private readonly MobileAuthOptions _options;
        private readonly object _lock = new();

        public MobileOAuthCodeStore(
            IMemoryCache cache,
            IOptions<MobileAuthOptions> options)
        {
            _cache = cache;
            _options = options.Value;
        }

        public string CreateCode(int userId, string redirectUri, string codeChallenge)
        {
            if (userId <= 0)
                throw new ArgumentOutOfRangeException(nameof(userId), "User ID must be positive.");

            if (string.IsNullOrWhiteSpace(redirectUri))
                throw new ArgumentException("Redirect URI is required.", nameof(redirectUri));

            if (string.IsNullOrWhiteSpace(codeChallenge))
                throw new ArgumentException("PKCE code challenge is required.", nameof(codeChallenge));

            var ttlMinutes = _options.AuthCodeMinutes > 0
                ? _options.AuthCodeMinutes
                : DefaultAuthCodeMinutes;

            var rawBytes = RandomNumberGenerator.GetBytes(32);
            var rawCode = Base64UrlEncoder.Encode(rawBytes);
            var cacheKey = BuildCacheKey(rawCode);

            var entry = new AuthCodeEntry(
                userId,
                redirectUri.Trim(),
                codeChallenge.Trim(),
                DateTime.Now.AddMinutes(ttlMinutes));

            lock (_lock)
            {
                _cache.Set(cacheKey, entry, new MemoryCacheEntryOptions
                {
                    AbsoluteExpirationRelativeToNow = TimeSpan.FromMinutes(ttlMinutes)
                });
            }

            return rawCode;
        }

        public bool TryConsumeCode(string code, string redirectUri, string codeVerifier, out int userId)
        {
            userId = 0;

            if (string.IsNullOrWhiteSpace(code))
                return false;

            var cacheKey = BuildCacheKey(code.Trim());

            lock (_lock)
            {
                if (!_cache.TryGetValue(cacheKey, out AuthCodeEntry? entry) || entry == null)
                    return false;

                // Remove immediately before validation to enforce strict single-use and prevent probing
                _cache.Remove(cacheKey);

                if (DateTime.Now >= entry.ExpiresAt)
                    return false;

                if (string.IsNullOrWhiteSpace(redirectUri) || string.IsNullOrWhiteSpace(codeVerifier))
                    return false;

                var trimmedRedirectUri = redirectUri.Trim();
                if (!string.Equals(entry.RedirectUri, trimmedRedirectUri, StringComparison.Ordinal))
                    return false;

                var trimmedVerifier = codeVerifier.Trim();
                if (!IsValidCodeVerifier(trimmedVerifier))
                    return false;

                var computedChallenge = Base64UrlEncoder.Encode(
                    SHA256.HashData(Encoding.ASCII.GetBytes(trimmedVerifier)));

                var expectedBytes = Encoding.ASCII.GetBytes(entry.CodeChallenge);
                var computedBytes = Encoding.ASCII.GetBytes(computedChallenge);
                if (expectedBytes.Length != computedBytes.Length ||
                    !CryptographicOperations.FixedTimeEquals(expectedBytes, computedBytes))
                {
                    return false;
                }

                userId = entry.UserId;
                return true;
            }
        }

        private static bool IsValidCodeVerifier(string verifier)
        {
            if (verifier.Length < 43 || verifier.Length > 128)
                return false;

            for (var i = 0; i < verifier.Length; i++)
            {
                var ch = verifier[i];
                var isUnreserved =
                    (ch >= 'A' && ch <= 'Z') ||
                    (ch >= 'a' && ch <= 'z') ||
                    (ch >= '0' && ch <= '9') ||
                    ch == '-' || ch == '.' || ch == '_' || ch == '~';
                if (!isUnreserved)
                    return false;
            }

            return true;
        }

        private static string BuildCacheKey(string rawCode)
        {
            var hashBytes = SHA256.HashData(Encoding.UTF8.GetBytes(rawCode));
            return CacheKeyPrefix + Convert.ToHexString(hashBytes);
        }

        private sealed record AuthCodeEntry(int UserId, string RedirectUri, string CodeChallenge, DateTime ExpiresAt);
    }
}
