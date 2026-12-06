using MiNet.Data.Dtos;
using MiNet.Data.Models;

namespace MiNet.Data.Services
{
    public interface IUsersService
    {
        Task<User> GetUser(int loggedInUserId);
        Task<bool> UpdateUserProfilePicture(int loggedInUserId, string profilePictureUrl, string? expectedStampHash = null);
        Task<List<Post>> GetUserPosts(int userId, int? viewerUserId = null);
        Task<PagedPostsResult> GetUserPostsPageAsync(int userId, int viewerUserId, int skip = 0, int take = 20);

        /// <summary>Languages found in the user's GitHub repos (empty when not linked).</summary>
        Task<List<UserLanguage>> GetUserLanguagesAsync(int userId);

        /// <summary>Stores the linked GitHub login and replaces the cached language list.</summary>
        Task<bool> UpdateGitHubProfileAsync(int userId, string login, long? githubId, List<GitHubUserLanguageDto> languages, string? expectedStampHash = null);

        /// <summary>Removes the GitHub link and the derived languages.</summary>
        Task<bool> UnlinkGitHubAsync(int userId, string? expectedStampHash = null);

        /// <summary>Finds the user that linked this GitHub login (null when free).</summary>
        Task<User?> GetUserByGitHubLoginAsync(string login);
    }
}
