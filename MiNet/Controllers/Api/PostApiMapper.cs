using MiNet.Data.Dtos.Api;
using MiNet.Data.Helpers;
using MiNet.Data.Models;

namespace MiNet.Controllers.Api
{
    internal static class PostApiMapper
    {
        public static PostApiDto ToDto(Post post, int currentUserId, bool includeComments = true)
        {
            return new PostApiDto
            {
                Id = post.Id,
                Content = post.Content ?? string.Empty,
                ImageUrl = ApiUrlHelper.NormalizeRelativePath(post.ImageUrl),
                Language = post.Language,
                LanguageLabel = post.Language != null ? PostLanguage.Label(post.Language) : null,
                IsPrivate = post.IsPrivate,
                IsEdited = (post.DateUpdate - post.DateCreated) > TimeSpan.FromSeconds(1),
                DateCreated = post.DateCreated,
                DateUpdate = post.DateUpdate,
                LikesCount = post.Likes.Count,
                CommentsCount = post.Comments.Count,
                FavoritesCount = post.Favorites.Count,
                IsLikedByMe = post.Likes.Any(l => l.UserId == currentUserId),
                IsFavoritedByMe = post.Favorites.Any(f => f.UserId == currentUserId),
                IsOwner = post.UserId == currentUserId,
                Author = new PostAuthorApiDto
                {
                    Id = post.User?.Id ?? post.UserId,
                    Name = post.User?.Name ?? string.Empty,
                    UserName = PublicUserApiMapper.UserName(post.User?.UserName, post.User?.Email),
                    ProfilePictureUrl = ApiUrlHelper.NormalizeRelativePath(post.User?.ProfilePictureUrl)
                },
                RepoShare = post.RepoShare == null
                    ? null
                    : new PostRepoShareApiDto
                    {
                        RepoFullName = post.RepoShare.RepoFullName,
                        RepoHtmlUrl = post.RepoShare.RepoHtmlUrl,
                        OwnerAvatarUrl = ApiUrlHelper.NormalizeRelativePath(post.RepoShare.OwnerAvatarUrl),
                        Description = post.RepoShare.Description,
                        Language = post.RepoShare.Language,
                        Stars = post.RepoShare.Stars,
                        Forks = post.RepoShare.Forks,
                        DateCreated = post.RepoShare.DateCreated
                    },
                Comments = includeComments
                    ? post.Comments
                        .OrderBy(c => c.DateCreated)
                        .Select(ToCommentDto)
                        .ToList()
                    : new List<PostCommentApiDto>()
            };
        }

        public static PostCommentApiDto ToCommentDto(Comment comment)
        {
            return new PostCommentApiDto
            {
                Id = comment.Id,
                Content = comment.Content ?? string.Empty,
                DateCreated = comment.DateCreated,
                DateUpdated = comment.DateUpdated,
                Author = new PostAuthorApiDto
                {
                    Id = comment.User?.Id ?? comment.UserId,
                    Name = comment.User?.Name ?? string.Empty,
                    UserName = PublicUserApiMapper.UserName(comment.User?.UserName, comment.User?.Email),
                    ProfilePictureUrl = ApiUrlHelper.NormalizeRelativePath(comment.User?.ProfilePictureUrl)
                }
            };
        }
    }
}
