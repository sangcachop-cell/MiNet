using MiNet.Data.Services;

namespace MiNet.Services
{
    public sealed class CallTimeoutWorker : BackgroundService
    {
        private readonly IServiceScopeFactory _scopes;
        private readonly ILogger<CallTimeoutWorker> _logger;

        public CallTimeoutWorker(IServiceScopeFactory scopes, ILogger<CallTimeoutWorker> logger)
        {
            _scopes = scopes;
            _logger = logger;
        }

        protected override async Task ExecuteAsync(CancellationToken stoppingToken)
        {
            using var timer = new PeriodicTimer(TimeSpan.FromSeconds(2));
            try
            {
                while (await timer.WaitForNextTickAsync(stoppingToken))
                {
                    try
                    {
                        await using var scope = _scopes.CreateAsyncScope();
                        await scope.ServiceProvider.GetRequiredService<ICallService>().SweepExpiredAsync(stoppingToken);
                    }
                    catch (OperationCanceledException) when (stoppingToken.IsCancellationRequested) { return; }
                    catch (Exception ex) { _logger.LogWarning(ex, "Call timeout sweep failed; the next tick will retry."); }
                }
            }
            catch (OperationCanceledException) when (stoppingToken.IsCancellationRequested)
            {
                // Shutdown stops the timer and any pending sweep.
            }
        }
    }
}
