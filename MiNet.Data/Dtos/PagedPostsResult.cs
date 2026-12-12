using MiNet.Data.Models;

namespace MiNet.Data.Dtos
{
    /// <summary>
    /// Internal service result carrying a page of Post entities and total visible count.
    /// Mapped to API DTOs by the API controller before returning JSON.
    /// </summary>
    public class PagedPostsResult
    {
        public List<Post> Items { get; set; } = new();
        public int TotalCount { get; set; }
    }
}
