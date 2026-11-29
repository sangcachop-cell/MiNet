using MiNet.Data.Dtos.Api;
using MiNet.Data.Models;

namespace MiNet.Data.Services
{
    public interface IJwtTokenService
    {
        Task<AuthResponseDto> IssueTokensAsync(User user, IList<string> roles);
        Task<AuthResponseDto?> RefreshTokensAsync(string refreshToken);
        Task<bool> RevokeRefreshTokenAsync(string refreshToken, int? expectedUserId = null);
    }
}
