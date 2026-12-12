using MiNet.Data.Dtos.Api;
using MiNet.Data.Models;

namespace MiNet.ViewModels
{
    public class SearchVM
    {
        public string Query { get; set; } = string.Empty;
        public string? Hashtag { get; set; }
        public string Type { get; set; } = "all";
        public string? Error { get; set; }
        public List<Post> Posts { get; set; } = new();
        public List<PublicUserSummaryApiDto> Users { get; set; } = new();
        public PaginationVM PostsPagination { get; set; } = new();
        public PaginationVM UsersPagination { get; set; } = new();
        public bool HasFilters => Query.Length > 0 || Hashtag != null;
    }
}
