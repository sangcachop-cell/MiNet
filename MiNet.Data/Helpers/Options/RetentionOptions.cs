namespace MiNet.Data.Helpers.Options;

public sealed class RetentionOptions
{
    public const string SectionName = "Retention";

    public bool Enabled { get; set; } = true;
    public int SweepIntervalMinutes { get; set; } = 60;
    public int ExpiredTokenRetentionDays { get; set; } = 7;
    public int ExpiredStoryRetentionDays { get; set; } = 7;
    public int EndedCallRetentionDays { get; set; } = 90;
    public int BatchSize { get; set; } = 200;
}
