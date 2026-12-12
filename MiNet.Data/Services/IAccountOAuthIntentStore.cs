namespace MiNet.Data.Services;

public enum AccountOAuthIntentStage
{
    Started,
    ProviderReturned,
    Completed
}

public sealed record AccountOAuthIntent(
    string IntentId,
    int UserId,
    string SecurityStampHash,
    string LoginProvider,
    string Purpose,
    string RedirectUri,
    string CodeChallenge,
    string State,
    DateTime ExpiresAt,
    AccountOAuthIntentStage Stage);

public interface IAccountOAuthIntentStore
{
    (string OpaqueSecret, AccountOAuthIntent Intent) CreateIntent(
        int userId,
        string securityStampHash,
        string loginProvider,
        string purpose,
        string redirectUri,
        string codeChallenge,
        string state,
        TimeSpan ttl);

    bool TryAdvanceToProviderReturned(string opaqueSecret, out AccountOAuthIntent? intent);
    bool TryPeek(string intentId, out AccountOAuthIntent? intent);
    bool TryComplete(string intentId, int expectedUserId, string expectedPurpose, out AccountOAuthIntent? intent);
    void Remove(string intentId);
}
