using Microsoft.Extensions.Options;
using MiNet.Data.Helpers.Options;
using MiNet.Data.Services;

namespace MiNet.Services;

public sealed class RetentionCleanupWorker : BackgroundService
{
    private readonly IServiceScopeFactory _scopeFactory;
    private readonly RetentionOptions _options;
    private readonly ILogger<RetentionCleanupWorker> _logger;

    public RetentionCleanupWorker(
        IServiceScopeFactory scopeFactory,
        IOptions<RetentionOptions> options,
        ILogger<RetentionCleanupWorker> logger)
    {
        _scopeFactory = scopeFactory;
        _options = options.Value;
        _logger = logger;
    }

    protected override async Task ExecuteAsync(CancellationToken stoppingToken)
    {
        if (!_options.Enabled)
            return;

        var interval = TimeSpan.FromMinutes(Math.Clamp(_options.SweepIntervalMinutes, 1, 1440));
        using var timer = new PeriodicTimer(interval);
        try
        {
            while (await timer.WaitForNextTickAsync(stoppingToken))
            {
                try
                {
                    await using var scope = _scopeFactory.CreateAsyncScope();
                    var cleanup = scope.ServiceProvider.GetRequiredService<IRetentionCleanupService>();
                    var result = await cleanup.RunCleanupAsync(DateTime.Now, stoppingToken);
                    if (result.DeletedRefreshTokens + result.PurgedStories + result.DeletedCallSessions > 0)
                    {
                        _logger.LogInformation(
                            "Retention cleanup removed {Tokens} tokens, {Stories} stories ({Files} files), {Calls} calls.",
                            result.DeletedRefreshTokens, result.PurgedStories, result.DeletedStoryFiles, result.DeletedCallSessions);
                    }
                }
                catch (OperationCanceledException) when (stoppingToken.IsCancellationRequested)
                {
                    return;
                }
                catch (Exception ex)
                {
                    _logger.LogWarning(ex, "Retention cleanup sweep failed; next tick will retry.");
                }
            }
        }
        catch (OperationCanceledException) when (stoppingToken.IsCancellationRequested)
        {
        }
    }
}
