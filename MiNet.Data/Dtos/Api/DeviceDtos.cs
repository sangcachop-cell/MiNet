using System.ComponentModel.DataAnnotations;

namespace MiNet.Data.Dtos.Api
{
    public class RegisterDeviceRequestDto
    {
        [Required]
        [MaxLength(512)]
        public string Token { get; set; } = string.Empty;

        [Required]
        [MaxLength(20)]
        public string Platform { get; set; } = "android";

        [MaxLength(120)]
        public string? DeviceName { get; set; }
    }

    public class UnregisterDeviceRequestDto
    {
        [Required]
        [MaxLength(512)]
        public string Token { get; set; } = string.Empty;
    }

    public class DeviceTokenApiDto
    {
        public int Id { get; set; }
        public string Platform { get; set; } = string.Empty;
        public string? DeviceName { get; set; }
        public string TokenSuffix { get; set; } = string.Empty;
        public DateTime DateCreated { get; set; }
        public DateTime LastUsedAt { get; set; }
    }
}
