namespace MiNet.Data.Services
{
    public static class MobileOAuthPurposes
    {
        public const string SignIn = "SignIn";
        public const string LinkGitHub = "LinkGitHub";
        public const string ReauthenticateDeleteAccount = "Reauthenticate:DeleteAccount";
        public const string ReauthenticateUnlinkGitHub = "Reauthenticate:UnlinkGitHub";
        public const string ReauthenticateLinkGitHub = "Reauthenticate:LinkGitHub";
    }

    public sealed record MobileOAuthGrant(
        int UserId,
        string SecurityStampHash,
        string LoginProvider,
        string ProviderKey,
        string Purpose,
        string RedirectUri,
        string CodeChallenge,
        string State,
        DateTime ExpiresAt);

    public interface IMobileOAuthCodeStore
    {
        string CreateCode(MobileOAuthGrant grant);

        bool TryConsumeCode(
            string code,
            string redirectUri,
            string codeVerifier,
            string expectedPurpose,
            string? expectedState,
            out MobileOAuthGrant? grant);
    }
}
