using MiNet.Data.Services;

namespace MiNet.Services
{
    public sealed class ChatPushWorker : BackgroundService
    {
        private readonly IChatPushQueue _queue;
        private readonly IServiceScopeFactory _scopeFactory;
        private readonly ILogger<ChatPushWorker> _logger;

        public ChatPushWorker(IChatPushQueue queue, IServiceScopeFactory scopeFactory, ILogger<ChatPushWorker> logger)
        {
            _queue = queue;
            _scopeFactory = scopeFactory;
            _logger = logger;
        }

        protected override async Task ExecuteAsync(CancellationToken stoppingToken)
        {
            try
            {
                await foreach (var item in _queue.ReadAllAsync(stoppingToken))
                {
                    for (var attempt = 0; attempt < 2; attempt++)
                    {
                        try
                        {
                            await using var scope = _scopeFactory.CreateAsyncScope();
                            var chat = scope.ServiceProvider.GetRequiredService<IChatService>();
                            if (!await chat.CanDeliverPushAsync(item.ConversationId, item.MessageId, item.RecipientId)) break;
                            var push = scope.ServiceProvider.GetRequiredService<IPushNotificationService>();
                            using var timeout = CancellationTokenSource.CreateLinkedTokenSource(stoppingToken);
                            timeout.CancelAfter(TimeSpan.FromSeconds(10));
                            await push.SendToUserAsync(item.RecipientId, item.Title, item.Body, new Dictionary<string, string>
                            {
                                ["type"] = "ChatMessage",
                                ["conversationId"] = item.ConversationId.ToString(),
                                ["messageId"] = item.MessageId.ToString(),
                                ["senderId"] = item.SenderId.ToString()
                            }, timeout.Token);
                            break;
                        }
                        catch (OperationCanceledException) when (stoppingToken.IsCancellationRequested)
                        {
                            return;
                        }
                        catch (Exception ex)
                        {
                            _logger.LogWarning(ex, "Chat push attempt {Attempt} failed for message {MessageId} and user {UserId}.",
                                attempt + 1, item.MessageId, item.RecipientId);
                            if (attempt == 0)
                                await Task.Delay(TimeSpan.FromSeconds(1), stoppingToken);
                        }
                    }
                }
            }
            catch (OperationCanceledException) when (stoppingToken.IsCancellationRequested)
            {
                // Host shutdown cancels the bounded in-memory queue reader.
            }
        }
    }
}
