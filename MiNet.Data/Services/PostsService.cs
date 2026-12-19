using Microsoft.EntityFrameworkCore;
using MiNet.Data.Dtos;
using MiNet.Data.Helpers;
using MiNet.Data.Models;

namespace MiNet.Data.Services
{
    public class PostsService : IPostsService
    {
        private readonly AppDbContext _context;
        private readonly IHashtagsService _hashtagsService;

        public PostsService(AppDbContext context, IHashtagsService hashtagsService)
        {
            _context = context;
            _hashtagsService = hashtagsService;
        }

        public async Task<List<Post>> GetAllPostsAsync(int loggedInUserId, string? language = null)
        {
            return await ParityQueries.WithPostDetails(ParityQueries.VisiblePosts(_context, loggedInUserId)
                    .Where(p => language == null || p.Language == language))
                .OrderByDescending(p => p.DateCreated).ThenByDescending(p => p.Id).ToListAsync();
        }

        public async Task<PagedPostsResult> GetFeedPageAsync(int loggedInUserId, string? language = null,
            int skip = 0, int take = 20)
        {
            return await ReadPageAsync(ParityQueries.VisiblePosts(_context, loggedInUserId)
                .Where(p => language == null || p.Language == language), skip, take);
        }

        public async Task<List<PostLanguageFacet>> GetFeedLanguagesAsync(int loggedInUserId)
        {
            var rows = await ParityQueries.VisiblePosts(_context, loggedInUserId).Where(p => p.Language != null)
                .GroupBy(p => p.Language!)
                .Select(g => new { Language = g.Key, Count = g.Count() })
                .OrderByDescending(g => g.Count).ThenBy(g => g.Language).ToListAsync();
            return rows.Select(r => new PostLanguageFacet
            {
                Language = r.Language, Label = PostLanguage.Label(r.Language), Count = r.Count
            }).ToList();
        }

        public async Task<Post> GetPostByIdAsync(int postId)
        {
            var now = new DateTimeOffset(DateTime.Now);
            var activeUsers = ParityQueries.ActiveUsers(_context).Select(u => u.Id);
            var post = await _context.Posts.AsNoTracking().AsSplitQuery()
                .Include(p => p.User).Include(p => p.Likes).Include(p => p.Favorites)
                .Include(p => p.Comments.Where(c => !c.User.IsDeleted &&
                    (!c.User.LockoutEnabled || c.User.LockoutEnd == null || c.User.LockoutEnd <= now)))
                    .ThenInclude(c => c.User)
                .Include(p => p.Reports).Include(p => p.RepoShare)
                .FirstOrDefaultAsync(p => p.Id == postId && activeUsers.Contains(p.UserId));
            return post!;
        }

        public async Task<List<Post>> GetAllFavoritedPostsAsync(int loggedInUserId)
        {
            return await ParityQueries.WithPostDetails(FavoritedPosts(loggedInUserId))
                .OrderByDescending(p => _context.Favorites.Where(f => f.PostId == p.Id && f.UserId == loggedInUserId)
                    .Select(f => f.DateCreated).First())
                .ThenByDescending(p => p.Id).ToListAsync();
        }

        public async Task<PagedPostsResult> GetFavoritedPostsPageAsync(int loggedInUserId, int skip = 0, int take = 20)
        {
            (skip, take) = ParityQueries.Page(skip, take);
            var query = FavoritedPosts(loggedInUserId);
            var count = await query.CountAsync();
            return new PagedPostsResult
            {
                TotalCount = count,
                Items = skip >= count ? new List<Post>() : await ParityQueries.WithPostDetails(query)
                    .OrderByDescending(p => _context.Favorites.Where(f => f.PostId == p.Id && f.UserId == loggedInUserId)
                        .Select(f => f.DateCreated).First())
                    .ThenByDescending(p => p.Id).Skip(skip).Take(take).ToListAsync()
            };
        }

        private IQueryable<Post> FavoritedPosts(int userId) => ParityQueries.VisiblePosts(_context, userId)
            .Where(p => p.Favorites.Any(f => f.UserId == userId));

        private static async Task<PagedPostsResult> ReadPageAsync(IQueryable<Post> query, int skip, int take)
        {
            (skip, take) = ParityQueries.Page(skip, take);
            var count = await query.CountAsync();
            return new PagedPostsResult
            {
                TotalCount = count,
                Items = skip >= count ? new List<Post>() : await ParityQueries.WithPostDetails(query)
                    .OrderByDescending(p => p.DateCreated).ThenByDescending(p => p.Id)
                    .Skip(skip).Take(take).ToListAsync()
            };
        }

        public async Task<Post> CreatePostAsync(Post post)
        {
            post.Language = PostLanguage.DetectFromContent(post.Content);
            _context.Posts.Add(post);
            await _context.SaveChangesAsync();
            return post;
        }

        public async Task<Post?> UpdatePostContentAsync(int postId, int userId, string? content)
        {
            var newContent = content?.Trim() ?? string.Empty;
            if (newContent.Length > 10000)
                throw new ArgumentException("Post content cannot exceed 10,000 characters.");
            await using var tx = await _context.Database.BeginTransactionAsync();
            await ParityQueries.LockAsync(_context, $"minet:post:{postId}");
            var post = await ParityQueries.VisiblePosts(_context, userId).Include(p => p.RepoShare)
                .FirstOrDefaultAsync(p => p.Id == postId && p.UserId == userId);
            if (post == null)
                return null;
            // A controller may have loaded this entity before the lock was acquired.
            await _context.Entry(post).ReloadAsync();
            if (post.Content == newContent)
            {
                await tx.CommitAsync();
                return await GetPostByIdAsync(postId);
            }
            if (newContent.Length == 0 && string.IsNullOrWhiteSpace(post.ImageUrl) && post.RepoShare == null)
                throw new ArgumentException("Post content, an image, or a repository is required.");

            var oldContent = post.Content ?? string.Empty;
            post.Content = newContent;
            post.Language = PostLanguage.DetectFromContent(newContent) ?? PostLanguage.Normalize(post.RepoShare?.Language);
            post.DateUpdate = DateTime.Now;
            if (!post.IsPrivate)
                await _hashtagsService.ProcessHashtagsForUpdatedPostAsync(oldContent, newContent);
            await _context.SaveChangesAsync();
            await tx.CommitAsync();
            return await GetPostByIdAsync(postId);
        }

        public async Task<Dictionary<string, int>> GetRepoShareCountsAsync(IEnumerable<string> repoFullNames,
            IReadOnlyCollection<int> networkUserIds)
        {
            var names = repoFullNames.Where(n => !string.IsNullOrWhiteSpace(n))
                .Distinct(StringComparer.OrdinalIgnoreCase).ToList();
            if (names.Count == 0 || networkUserIds.Count == 0)
                return new Dictionary<string, int>();
            var ids = networkUserIds.Distinct().ToList();
            var publicPostIds = ParityQueries.VisiblePosts(_context, 0).Select(p => p.Id);

            if (ids.Count <= 500 && names.Count <= 500)
            {
                return await _context.PostRepoShares
                    .Where(r => names.Contains(r.RepoFullName) && ids.Contains(r.Post.UserId) && publicPostIds.Contains(r.PostId))
                    .GroupBy(r => r.RepoFullName)
                    .Select(g => new { Repo = g.Key, Count = g.Select(r => r.Post.UserId).Distinct().Count() })
                    .ToDictionaryAsync(r => r.Repo, r => r.Count);
            }

            // Chunk large friend/repo lists to stay safely below Oracle's 1,000-expression IN-list limit.
            var sharersByRepo = new Dictionary<string, HashSet<int>>(StringComparer.OrdinalIgnoreCase);
            foreach (var nameChunk in names.Chunk(500))
            {
                var nameBatch = nameChunk.ToList();
                foreach (var idChunk in ids.Chunk(500))
                {
                    var idBatch = idChunk.ToList();
                    var pairs = await _context.PostRepoShares.AsNoTracking()
                        .Where(r => nameBatch.Contains(r.RepoFullName) && idBatch.Contains(r.Post.UserId) && publicPostIds.Contains(r.PostId))
                        .Select(r => new { r.RepoFullName, r.Post.UserId })
                        .Distinct()
                        .ToListAsync();
                    foreach (var pair in pairs)
                    {
                        if (!sharersByRepo.TryGetValue(pair.RepoFullName, out var set))
                        {
                            set = new HashSet<int>();
                            sharersByRepo[pair.RepoFullName] = set;
                        }
                        set.Add(pair.UserId);
                    }
                }
            }
            return sharersByRepo.ToDictionary(kv => kv.Key, kv => kv.Value.Count);
        }

        public async Task<Post> CreateRepoSharePostAsync(int userId, GitHubRepoDto repo, string? comment)
        {
            var now = DateTime.Now;
            var content = comment?.Trim() ?? string.Empty;
            var post = new Post
            {
                Content = content,
                Language = PostLanguage.DetectFromContent(content) ?? PostLanguage.Normalize(repo.Language),
                DateCreated = now,
                DateUpdate = now,
                UserId = userId,
                RepoShare = new PostRepoShare
                {
                    RepoFullName = repo.FullName,
                    RepoHtmlUrl = repo.HtmlUrl,
                    OwnerAvatarUrl = repo.OwnerAvatarUrl,
                    Description = Truncate(repo.Description, 1000),
                    Language = repo.Language,
                    Stars = repo.Stars,
                    Forks = repo.Forks,
                    DateCreated = now
                }
            };
            await using var tx = await _context.Database.BeginTransactionAsync();
            _context.Posts.Add(post);
            await _hashtagsService.ProcessHashtagsForNewPostAsync(content);
            await _context.SaveChangesAsync();
            await tx.CommitAsync();
            return post;
        }

        public async Task<bool> HasUserSharedRepoSinceAsync(int userId, string repoFullName, DateTime since) =>
            await _context.PostRepoShares.AnyAsync(r => r.RepoFullName == repoFullName && r.DateCreated >= since &&
                r.Post.UserId == userId && !r.Post.IsDeleted);

        public async Task<Post> RemovePostAsync(int postId)
        {
            var post = await _context.Posts.FirstOrDefaultAsync(p => p.Id == postId && !p.IsDeleted);
            if (post != null)
            {
                post.IsDeleted = true;
                await _context.SaveChangesAsync();
            }
            return post!;
        }

        public async Task<bool> HasUserReportedPostAsync(int postId, int userId) =>
            await _context.Reports.AnyAsync(r => r.PostId == postId && r.UserId == userId);

        public async Task<PostReportResult> ReportPostAsync(int postId, int userId)
        {
            await using var tx = await _context.Database.BeginTransactionAsync();
            await ParityQueries.LockAsync(_context, $"minet:post:{postId}");
            var post = await _context.Posts.FirstOrDefaultAsync(p => p.Id == postId && !p.IsDeleted);
            if (post == null)
                return PostReportResult.PostUnavailable;

            var reportCount = await _context.Reports.CountAsync(r => r.PostId == postId);
            if (reportCount >= 5)
                return PostReportResult.PostUnavailable;
            if (await HasUserReportedPostAsync(postId, userId))
                return PostReportResult.AlreadyReported;

            _context.Reports.Add(new Report { PostId = postId, UserId = userId, DateCreated = DateTime.Now });
            post.NrOfReports = reportCount + 1;
            await _context.SaveChangesAsync();
            await tx.CommitAsync();
            return PostReportResult.Reported;
        }

        public async Task<Comment?> GetCommentByIdAsync(int commentId) => await _context.Comments
            .Include(c => c.User).Include(c => c.Post).FirstOrDefaultAsync(c => c.Id == commentId);

        public async Task RemovePostCommentAsync(int commentId)
        {
            var comment = await _context.Comments.FirstOrDefaultAsync(c => c.Id == commentId);
            if (comment != null)
            {
                _context.Comments.Remove(comment);
                await _context.SaveChangesAsync();
            }
        }

        public async Task AddPostCommentAsync(Comment comment)
        {
            _context.Comments.Add(comment);
            await _context.SaveChangesAsync();
        }

        public async Task<GetNotificationDto> TogglePostLikeAsync(int postId, int userId)
        {
            var like = await _context.Likes.FirstOrDefaultAsync(l => l.PostId == postId && l.UserId == userId);
            if (like != null)
                _context.Likes.Remove(like);
            else
                _context.Likes.Add(new Like { PostId = postId, UserId = userId });
            await _context.SaveChangesAsync();
            return new GetNotificationDto { Success = true, SendNotification = like == null };
        }

        public async Task<GetNotificationDto> TogglePostFavoriteAsync(int postId, int userId)
        {
            var favorite = await _context.Favorites.FirstOrDefaultAsync(f => f.PostId == postId && f.UserId == userId);
            if (favorite != null)
                _context.Favorites.Remove(favorite);
            else
                _context.Favorites.Add(new Favorite { PostId = postId, UserId = userId, DateCreated = DateTime.Now });
            await _context.SaveChangesAsync();
            return new GetNotificationDto { Success = true, SendNotification = favorite == null };
        }

        public async Task TogglePostVisibilityAsync(int postId, int userId)
        {
            var post = await _context.Posts.FirstOrDefaultAsync(p => p.Id == postId && p.UserId == userId && !p.IsDeleted);
            if (post != null)
            {
                var becomingPrivate = !post.IsPrivate;
                post.IsPrivate = becomingPrivate;
                if (!string.IsNullOrWhiteSpace(post.Content))
                {
                    if (becomingPrivate)
                        await _hashtagsService.ProcessHashtagsForRemovedPostAsync(post.Content);
                    else
                        await _hashtagsService.ProcessHashtagsForNewPostAsync(post.Content);
                }
                await _context.SaveChangesAsync();
            }
        }

        private static string? Truncate(string? value, int maxLength) =>
            value?.Length > maxLength ? value[..maxLength] : value;
    }
}
