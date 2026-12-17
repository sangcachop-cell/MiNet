using System.ComponentModel.DataAnnotations;

namespace MiNet.Data.Dtos.Api
{
    public class MobileOAuthExchangeRequestDto
    {
        [Required]
        [MaxLength(128)]
        public string Code { get; set; } = string.Empty;

        [Required]
        [MaxLength(500)]
        public string RedirectUri { get; set; } = string.Empty;

        [Required]
        [MinLength(43)]
        [MaxLength(128)]
        public string CodeVerifier { get; set; } = string.Empty;

        [Required]
        [MinLength(22)]
        [MaxLength(256)]
        public string State { get; set; } = string.Empty;
    }
}
