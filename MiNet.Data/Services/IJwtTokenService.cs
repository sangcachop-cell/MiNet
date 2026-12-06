using MiNet.Data.Dtos.Api;

namespace MiNet.Data.Services
{
    public interface IJwtTokenService
    {
        Task<AuthResponseDto?> IssueTokensAsync(int userId, string authenticatedStampHash);
        Task<AuthResponseDto?> RefreshTokensAsync(string refreshToken);
        Task<bool> RevokeRefreshTokenAsync(string refreshToken, int? expectedUserId = null);
    }
}
