namespace MiNet.Data.Services;

public sealed class RetentionCleanupResult
{
    public int DeletedRefreshTokens { get; init; }
    public int PurgedStories { get; init; }
    public int DeletedStoryFiles { get; init; }
    public int DeletedCallSessions { get; init; }
}

public interface IRetentionCleanupService
{
    Task<RetentionCleanupResult> RunCleanupAsync(DateTime now, CancellationToken cancellationToken = default);
}
