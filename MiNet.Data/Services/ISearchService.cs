using MiNet.Data.Dtos;
using MiNet.Data.Dtos.Api;

namespace MiNet.Data.Services
{
    public interface ISearchService
    {
        Task<PagedPostsResult> SearchPostsAsync(int viewerUserId, string? query = null, string? hashtag = null,
            int skip = 0, int take = 20);
        Task<PagedResponseDto<PublicUserSummaryApiDto>> SearchUsersAsync(string? query, int skip = 0, int take = 20);
    }
}
