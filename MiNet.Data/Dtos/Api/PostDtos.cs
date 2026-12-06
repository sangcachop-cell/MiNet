using System.ComponentModel.DataAnnotations;

namespace MiNet.Data.Dtos.Api
{
    public class CreatePostRequestDto
    {
        [MaxLength(10000)]
        public string? Content { get; set; }

        [MaxLength(500)]
        public string? ImageUrl { get; set; }
    }

    public class UpdatePostRequestDto
    {
        [Required]
        [MaxLength(10000)]
        public string Content { get; set; } = string.Empty;
    }

    public class CreateCommentRequestDto
    {
        [Required]
        [MaxLength(2000)]
        public string Content { get; set; } = string.Empty;
    }

    public class ToggleResultDto
    {
        public bool IsActive { get; set; }
        public int Count { get; set; }
    }
}
