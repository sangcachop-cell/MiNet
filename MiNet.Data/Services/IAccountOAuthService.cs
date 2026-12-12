using MiNet.Data.Dtos.Api;

namespace MiNet.Data.Services;

public interface IUsableExternalSchemesProvider
{
    Task<IReadOnlySet<string>> GetUsableSchemesAsync();
}

public interface IAccountOAuthService
{
    Task<LoginMethodsApiDto> GetLoginMethodsAsync(int userId, string authenticatedStampHash);

    Task<StartAuthenticatedOAuthResponseDto> StartGitHubLinkAsync(
        int userId,
        string authenticatedStampHash,
        StartAuthenticatedOAuthRequestDto request,
        Func<string, string> buildBrowserStartUrl);

    Task CompleteGitHubLinkAsync(
        int userId,
        string authenticatedStampHash,
        CompleteAuthenticatedOAuthRequestDto request);

    Task UnlinkGitHubAsync(
        int userId,
        string authenticatedStampHash,
        ReauthenticationRequestDto request);

    Task<StartAuthenticatedOAuthResponseDto> StartGitHubReauthAsync(
        int userId,
        string authenticatedStampHash,
        string purpose,
        StartAuthenticatedOAuthRequestDto request,
        Func<string, string> buildBrowserStartUrl);

    Task<ReauthenticationCodeResponseDto> CompleteGitHubReauthAsync(
        int userId,
        string authenticatedStampHash,
        string purpose,
        CompleteAuthenticatedOAuthRequestDto request);

    Task<(int UserId, string StampHash)?> ResolveOrCreateMobileSignInUserAsync(
        string provider,
        string providerKey,
        string login,
        string displayName,
        string? verifiedEmail);
}
