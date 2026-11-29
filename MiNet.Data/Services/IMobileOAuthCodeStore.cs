namespace MiNet.Data.Services
{
    /// <summary>
    /// Short-lived, single-use authorization code store for mobile OAuth deep-link callbacks with PKCE S256 verification.
    /// </summary>
    public interface IMobileOAuthCodeStore
    {
        /// <summary>
        /// Mints a cryptographically random one-time code bound to the user, redirect URI, and PKCE S256 code challenge.
        /// </summary>
        string CreateCode(int userId, string redirectUri, string codeChallenge);

        /// <summary>
        /// Atomically consumes a code if present, unexpired, bound to the exact redirect URI, and matching the PKCE S256 verifier.
        /// Always invalidates a matched cache entry even when verification fails.
        /// </summary>
        bool TryConsumeCode(string code, string redirectUri, string codeVerifier, out int userId);
    }
}
