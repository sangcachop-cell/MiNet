using MiNet.Data.Services;
using MiNet.Services;
using Microsoft.Extensions.Options;

namespace MiNet.Services
{
    /// <summary>
    /// Runs the weekly digest every Monday at 08:00 local time (DateTime.Now — the app never uses UTC).
    /// It wakes up every 30 minutes instead of sleeping a whole week, so a restart, a redeploy or a
    /// laptop waking up late cannot make the digest miss its slot: the next tick inside 08:xx still
    /// sends it, and DigestService skips users who already got one in the last 6 days.
    /// Schedule comes from WeeklyDigestOptions (config/env overridable for testing).
    /// </summary>
    public class WeeklyDigestWorker : BackgroundService
    {
        private readonly IServiceScopeFactory _scopeFactory;
        private readonly ILogger<WeeklyDigestWorker> _logger;
        private readonly WeeklyDigestOptions _options;

        public WeeklyDigestWorker(IServiceScopeFactory scopeFactory, ILogger<WeeklyDigestWorker> logger,
            IOptions<WeeklyDigestOptions> options)
        {
            _scopeFactory = scopeFactory;
            _logger = logger;
            _options = options.Value;
        }

        protected override async Task ExecuteAsync(CancellationToken stoppingToken)
        {
            var tick = TimeSpan.FromMinutes(Math.Max(1, _options.TickMinutes));

            while (!stoppingToken.IsCancellationRequested)
            {
                try
                {
                    var now = DateTime.Now;
                    if (IsDigestSlot(now))
                        await SendAsync(stoppingToken);
                }
                catch (OperationCanceledException) when (stoppingToken.IsCancellationRequested)
                {
                    break;
                }
                catch (Exception ex)
                {
                    // Never let one bad run kill the worker
                    _logger.LogError(ex, "Weekly digest run failed");
                }

                try
                {
                    await Task.Delay(tick, stoppingToken);
                }
                catch (OperationCanceledException)
                {
                    break;
                }
            }
        }

        private bool IsDigestSlot(DateTime now) =>
            now.DayOfWeek == _options.Day && now.Hour == _options.Hour;

        private async Task SendAsync(CancellationToken cancellationToken)
        {
            using var scope = _scopeFactory.CreateScope();
            var digestService = scope.ServiceProvider.GetRequiredService<IDigestService>();

            var sent = await digestService.SendWeeklyDigestsAsync(DateTime.Now, cancellationToken);

            _logger.LogInformation("Weekly digest sent to {Count} user(s)", sent);
        }
    }
}
