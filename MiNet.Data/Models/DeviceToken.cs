using System.ComponentModel.DataAnnotations;

namespace MiNet.Data.Models
{
    /// <summary>
    /// Mobile/client push notification registration token (e.g., FCM token for Android/iOS).
    /// Unique per Token so switching accounts on the same device reassigns ownership cleanly.
    /// </summary>
    public class DeviceToken
    {
        [Key]
        public int Id { get; set; }

        public int UserId { get; set; }

        [Required]
        [MaxLength(512)]
        public string Token { get; set; } = string.Empty;

        [Required]
        [MaxLength(20)]
        public string Platform { get; set; } = "android";

        [MaxLength(120)]
        public string? DeviceName { get; set; }

        public DateTime DateCreated { get; set; }
        public DateTime LastUsedAt { get; set; }

        /// <summary>Monotonic client-issued fencing sequence for this installation token.</summary>
        public long RegistrationSequence { get; set; }

        // Navigation property
        public User User { get; set; } = null!;
    }
}
