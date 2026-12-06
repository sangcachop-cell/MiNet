using MiNet.Data.Dtos;
using MiNet.Data.Models;
using System;
using System.Collections.Generic;
using System.Linq;
using System.Text;
using System.Threading.Tasks;

namespace MiNet.Data.Services
{
    public interface IUsersService
    {
        Task<User> GetUser(int loggedInUserId);
        Task UpdateUserProfilePicture(int loggedInUserId, string profilePictureUrl);
        Task<List<Post>> GetUserPosts(int userId, int? viewerUserId = null);
        Task<PagedPostsResult> GetUserPostsPageAsync(int userId, int viewerUserId, int skip = 0, int take = 20);

        /// <summary>Languages found in the user's GitHub repos (empty when not linked).</summary>
        Task<List<UserLanguage>> GetUserLanguagesAsync(int userId);

        /// <summary>Stores the linked GitHub login and replaces the cached language list.</summary>
        Task UpdateGitHubProfileAsync(int userId, string login, long? githubId, List<GitHubUserLanguageDto> languages);

        /// <summary>Removes the GitHub link and the derived languages.</summary>
        Task UnlinkGitHubAsync(int userId);

        /// <summary>Finds the user that linked this GitHub login (null when free).</summary>
        Task<User?> GetUserByGitHubLoginAsync(string login);
    }
}
