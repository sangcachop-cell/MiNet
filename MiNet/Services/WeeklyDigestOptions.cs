namespace MiNet.Services
{
    /// <summary>
    /// Schedule of the weekly digest. Defaults: Monday 08:00 local time, wake up every 30 minutes.
    /// Overridable from configuration (section "WeeklyDigest") or environment variables
    /// (WeeklyDigest__Hour, WeeklyDigest__Day, WeeklyDigest__TickMinutes) for manual testing.
    /// </summary>
    public class WeeklyDigestOptions
    {
        public const string SectionName = "WeeklyDigest";

        public DayOfWeek Day { get; set; } = DayOfWeek.Monday;

        // Local hour (0-23) at which the digest is sent
        public int Hour { get; set; } = 8;

        // How often the worker wakes up to check the clock
        public int TickMinutes { get; set; } = 30;
    }
}
