using System.ComponentModel.DataAnnotations;

namespace MiNet.Data.Models
{
    /// <summary>
    /// Durable high-water mark for a device token registration sequence.
    /// The hash-only key is retained after a device token row is removed so a delayed
    /// registration request cannot recreate an older ownership mapping.
    /// </summary>
    public sealed class DeviceTokenRegistrationFence
    {
        [Key]
        [MaxLength(64)]
        public string TokenHash { get; set; } = string.Empty;

        public long RegistrationSequence { get; set; }
    }
}
