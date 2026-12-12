using MiNet.Data.Dtos.Api;
using MiNet.Data.Models;

namespace MiNet.ViewModels.Users
{
    public class GetUserProfileVM
    {
        public PublicUserProfileApiDto Profile { get; set; } = new();
        public List<Post> Posts { get; set; } = new();
        public List<PublicUserSummaryApiDto> Friends { get; set; } = new();
        public PaginationVM Pagination { get; set; } = new();
    }
}
