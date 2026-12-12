using System.Text.RegularExpressions;
using Microsoft.EntityFrameworkCore;
using MiNet.Data.Dtos;
using MiNet.Data.Dtos.Api;
using MiNet.Data.Helpers;
using MiNet.Data.Models;

namespace MiNet.Data.Services
{
    public class SearchService : ISearchService
    {
        private readonly AppDbContext _context;

        public SearchService(AppDbContext context)
        {
            _context = context;
        }

        public static (string Query, string? Hashtag) NormalizeFilters(string? query, string? hashtag)
        {
            query = query?.Trim() ?? string.Empty;
            if (query.Length > 200)
                throw new ArgumentException("Search query cannot exceed 200 characters.");
            hashtag = string.IsNullOrWhiteSpace(hashtag) ? null : hashtag.Trim();
            if (hashtag == null && query.StartsWith('#'))
            {
                hashtag = query;
                query = string.Empty;
            }
            if (hashtag != null)
            {
                if (!Regex.IsMatch(hashtag, @"\A#?\w{1,100}\z"))
                    throw new ArgumentException("Hashtag must contain between 1 and 100 letters, digits, or underscores.");
                hashtag = "#" + hashtag.TrimStart('#').ToLowerInvariant();
            }
            return (query, hashtag);
        }

        public async Task<PagedPostsResult> SearchPostsAsync(int viewerUserId, string? query = null,
            string? hashtag = null, int skip = 0, int take = 20)
        {
            (skip, take) = ParityQueries.Page(skip, take);
            var filters = NormalizeFilters(query, hashtag);
            query = filters.Query;
            hashtag = filters.Hashtag;
            if (query.Length == 0 && hashtag == null)
                return new PagedPostsResult();

            var posts = ParityQueries.VisiblePosts(_context, viewerUserId);
            if (query.Length > 0)
            {
                var lower = query.ToLowerInvariant();
                posts = posts.Where(p => p.Content.ToLower().Contains(lower) ||
                    (p.RepoShare != null && p.RepoShare.RepoFullName.ToLower().Contains(lower)));
            }

            int totalCount;
            List<Post> items;
            if (hashtag != null)
            {
                // The legacy schema has no post/hashtag relation. Filter candidates in SQL, then
                // apply the same token parser as writes so #c never matches #csharp or #c_1.
                var candidates = posts.Where(p => p.Content.ToLower().Contains(hashtag))
                    .OrderByDescending(p => p.DateCreated).ThenByDescending(p => p.Id)
                    .Select(p => new { p.Id, p.Content }).AsAsyncEnumerable();
                var pageIds = new List<int>(take);
                totalCount = 0;
                await foreach (var candidate in candidates)
                {
                    if (!HashtagHelper.GetHashtags(candidate.Content ?? string.Empty)
                        .Contains(hashtag, StringComparer.OrdinalIgnoreCase)) continue;
                    if (totalCount >= skip && pageIds.Count < take) pageIds.Add(candidate.Id);
                    totalCount++;
                }
                items = pageIds.Count == 0 ? new List<Post>() : await ParityQueries.WithPostDetails(
                        posts.Where(p => pageIds.Contains(p.Id)))
                    .OrderByDescending(p => p.DateCreated).ThenByDescending(p => p.Id).ToListAsync();
            }
            else
            {
                totalCount = await posts.CountAsync();
                items = skip >= totalCount ? new List<Post>() : await ParityQueries.WithPostDetails(posts)
                    .OrderByDescending(p => p.DateCreated).ThenByDescending(p => p.Id)
                    .Skip(skip).Take(take).ToListAsync();
            }
            return new PagedPostsResult { Items = items, TotalCount = totalCount };
        }

        public async Task<PagedResponseDto<PublicUserSummaryApiDto>> SearchUsersAsync(string? query,
            int skip = 0, int take = 20)
        {
            (skip, take) = ParityQueries.Page(skip, take);
            var filters = NormalizeFilters(query, null);
            var result = new PagedResponseDto<PublicUserSummaryApiDto> { Skip = skip, Take = take };
            if (filters.Query.Length == 0 || filters.Hashtag != null)
                return result;
            var lower = filters.Query.ToLowerInvariant();
            var users = ParityQueries.PublicUsers(_context).AsNoTracking().Where(u =>
                u.Name.ToLower().Contains(lower) || (u.UserName != null && !u.UserName.Contains("@") && u.UserName != u.Email && u.UserName.ToLower().Contains(lower)) ||
                (u.GitHubLogin != null && u.GitHubLogin.ToLower().Contains(lower)));
            result.TotalCount = await users.CountAsync();
            if (skip >= result.TotalCount)
                return result;
            var page = await users.Include(u => u.Languages).AsSplitQuery()
                .OrderBy(u => u.Name).ThenBy(u => u.Id).Skip(skip).Take(take).ToListAsync();
            result.Items = page.Select(u => new PublicUserSummaryApiDto
            {
                Id = u.Id,
                Name = u.Name ?? string.Empty,
                UserName = PublicIdentity.UserName(u.UserName, u.Email),
                ProfilePictureUrl = ApiUrlHelper.NormalizeRelativePath(u.ProfilePictureUrl),
                Bio = u.Bio,
                GitHubLogin = u.GitHubLogin,
                Languages = u.Languages.OrderByDescending(l => l.RepoCount).ThenBy(l => l.Id)
                    .Select(l => new UserLanguageItemDto { Language = l.Language, RepoCount = l.RepoCount }).ToList()
            }).ToList();
            return result;
        }
    }
}
