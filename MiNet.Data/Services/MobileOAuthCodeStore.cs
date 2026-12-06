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

        public string CreateCode(MobileOAuthGrant grant)
        {
            ArgumentNullException.ThrowIfNull(grant);
            if (grant.UserId <= 0)
                throw new ArgumentOutOfRangeException(nameof(grant), "User ID must be positive.");
            if (string.IsNullOrWhiteSpace(grant.SecurityStampHash))
                throw new ArgumentException("Security stamp hash is required.", nameof(grant));
            if (string.IsNullOrWhiteSpace(grant.LoginProvider) || string.IsNullOrWhiteSpace(grant.ProviderKey))
                throw new ArgumentException("Login provider and immutable key are required.", nameof(grant));
            if (string.IsNullOrWhiteSpace(grant.Purpose))
                throw new ArgumentException("OAuth grant purpose is required.", nameof(grant));
            if (string.IsNullOrWhiteSpace(grant.RedirectUri))
                throw new ArgumentException("Redirect URI is required.", nameof(grant));
            if (string.IsNullOrWhiteSpace(grant.CodeChallenge) || !IsValidS256Challenge(grant.CodeChallenge.Trim()))
                throw new ArgumentException("PKCE S256 code challenge must be a 43-character base64url string.", nameof(grant));

            var ttlMinutes = _options.AuthCodeMinutes > 0
                ? _options.AuthCodeMinutes
                : DefaultAuthCodeMinutes;

            var expiresAt = grant.ExpiresAt == default ? DateTime.Now.AddMinutes(ttlMinutes) : grant.ExpiresAt;
            var normalizedGrant = grant with
            {
                RedirectUri = grant.RedirectUri.Trim(),
                CodeChallenge = grant.CodeChallenge.Trim(),
                State = grant.State ?? string.Empty,
                ExpiresAt = expiresAt
            };

            var rawBytes = RandomNumberGenerator.GetBytes(32);
            var rawCode = Base64UrlEncoder.Encode(rawBytes);
            var cacheKey = BuildCacheKey(rawCode);

            lock (_lock)
            {
                _cache.Set(cacheKey, normalizedGrant, new MemoryCacheEntryOptions
                {
                    AbsoluteExpirationRelativeToNow = TimeSpan.FromMinutes(Math.Max(1, ttlMinutes))
                });
            }

            return rawCode;
        }

        public bool TryConsumeCode(
            string code,
            string redirectUri,
            string codeVerifier,
            string expectedPurpose,
            string? expectedState,
            out MobileOAuthGrant? grant)
        {
            grant = null;

            if (string.IsNullOrWhiteSpace(code) || string.IsNullOrWhiteSpace(expectedPurpose))
                return false;

            var cacheKey = BuildCacheKey(code.Trim());

            lock (_lock)
            {
                if (!_cache.TryGetValue(cacheKey, out MobileOAuthGrant? entry) || entry == null)
                    return false;

                // Remove immediately before validation to enforce strict single-use and prevent probing.
                _cache.Remove(cacheKey);

                if (DateTime.Now >= entry.ExpiresAt)
                    return false;

                if (!string.Equals(entry.Purpose, expectedPurpose, StringComparison.Ordinal))
                    return false;

                if (!string.IsNullOrEmpty(entry.State) || !string.IsNullOrEmpty(expectedState))
                {
                    if (!string.Equals(entry.State, expectedState ?? string.Empty, StringComparison.Ordinal))
                        return false;
                }

                if (string.IsNullOrWhiteSpace(redirectUri) || string.IsNullOrWhiteSpace(codeVerifier))
                    return false;

                if (!string.Equals(entry.RedirectUri, redirectUri.Trim(), StringComparison.Ordinal))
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

                grant = entry;
                return true;
            }
        }

        public static bool IsValidS256Challenge(string challenge)
        {
            if (challenge.Length != 43)
                return false;

            for (var i = 0; i < challenge.Length; i++)
            {
                var ch = challenge[i];
                var valid = (ch >= 'A' && ch <= 'Z') ||
                            (ch >= 'a' && ch <= 'z') ||
                            (ch >= '0' && ch <= '9') ||
                            ch == '-' || ch == '_';
                if (!valid)
                    return false;
            }
            return true;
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
            var hash = SHA256.HashData(Encoding.UTF8.GetBytes(rawCode));
            return CacheKeyPrefix + Convert.ToHexString(hash);
        }
    }
}
