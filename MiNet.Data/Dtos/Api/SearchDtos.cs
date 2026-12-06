namespace MiNet.Data.Dtos.Api
{
    public class SearchResponseApiDto
    {
        public string Query { get; set; } = string.Empty;
        public string? Hashtag { get; set; }
        public PagedResponseDto<PostApiDto> Posts { get; set; } = new();
        public PagedResponseDto<PublicUserSummaryApiDto> Users { get; set; } = new();
    }
}
