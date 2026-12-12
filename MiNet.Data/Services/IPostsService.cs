using MiNet.Data.Dtos;
using MiNet.Data.Models;
using Microsoft.AspNetCore.Http;
using System;
using System.Collections.Generic;
using System.Linq;
using System.Text;
using System.Threading.Tasks;

namespace MiNet.Data.Services
{
    public enum PostReportResult { Reported, AlreadyReported, PostUnavailable }

    public interface IPostsService
    {
        Task<List<Post>> GetAllPostsAsync(int loggedInUserId, string? language = null);

        /// <summary>Paginated feed using the same visibility and language rules as GetAllPostsAsync.</summary>
        Task<PagedPostsResult> GetFeedPageAsync(int loggedInUserId, string? language = null, int skip = 0, int take = 20);

        /// <summary>Languages visible in the feed with post counts, for the filter pills.</summary>
        Task<List<PostLanguageFacet>> GetFeedLanguagesAsync(int loggedInUserId);
        Task<Post> GetPostByIdAsync(int postId);
        Task<List<Post>> GetAllFavoritedPostsAsync(int loggedInUserId);
        Task<PagedPostsResult> GetFavoritedPostsPageAsync(int loggedInUserId, int skip = 0, int take = 20);
        Task<Post> CreatePostAsync(Post post);
        Task<Post?> UpdatePostContentAsync(int postId, int userId, string? content);
        Task<Post> CreateRepoSharePostAsync(int userId, GitHubRepoDto repo, string? comment);
        Task<bool> HasUserSharedRepoSinceAsync(int userId, string repoFullName, DateTime since);

        /// <summary>
        /// For each repo, how many distinct users from <paramref name="networkUserIds"/> have shared it
        /// on the feed. Used for the "N in your network" hint on Explore cards.
        /// </summary>
        Task<Dictionary<string, int>> GetRepoShareCountsAsync(IEnumerable<string> repoFullNames, IReadOnlyCollection<int> networkUserIds);
        Task<Post> RemovePostAsync(int postId);

        Task AddPostCommentAsync(Comment comment);
        Task<Comment?> GetCommentByIdAsync(int commentId);
        Task RemovePostCommentAsync(int commentId);

        Task<GetNotificationDto> TogglePostLikeAsync(int postId, int userId);
        Task<GetNotificationDto> TogglePostFavoriteAsync(int postId, int userId);
        Task TogglePostVisibilityAsync(int postId, int userId);
        Task<bool> HasUserReportedPostAsync(int postId, int userId);
        Task<PostReportResult> ReportPostAsync(int postId, int userId);
    }
}
