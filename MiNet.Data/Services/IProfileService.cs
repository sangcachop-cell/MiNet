using Microsoft.AspNetCore.Http;
using MiNet.Data.Dtos.Api;

namespace MiNet.Data.Services
{
    public interface IProfileService
    {
        Task<UserProfileApiDto> GetOwnProfileAsync(int userId);
        Task<PublicUserProfileApiDto?> GetPublicProfileAsync(int userId, int viewerUserId);
        Task<UserProfileApiDto> UpdateProfileAsync(int userId, UpdateProfileRequestDto request);
        Task<UserProfileApiDto> UpdateAvatarAsync(int userId, IFormFile image, string? authenticatedStampHash = null);
        Task ChangePasswordAsync(int userId, string authenticatedStampHash, ChangePasswordRequestDto request);
        Task<UserProfileApiDto> SyncGitHubProfileAsync(int userId, string login, string? authenticatedStampHash = null);
        Task<UserProfileApiDto> RemoveGitHubProfileAsync(int userId, string? authenticatedStampHash = null);
    }

    public sealed class ProfileServiceException : Exception
    {
        public int StatusCode { get; }

        public ProfileServiceException(int statusCode, string message) : base(message)
        {
            StatusCode = statusCode;
        }
    }
}
