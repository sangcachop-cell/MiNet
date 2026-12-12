using System.Threading.Channels;

namespace MiNet.Data.Services
{
    public sealed record ChatPushWorkItem(int ConversationId, int MessageId, int RecipientId, int SenderId, string Title, string Body);

    public interface IChatPushQueue
    {
        bool TryEnqueue(ChatPushWorkItem item);
        IAsyncEnumerable<ChatPushWorkItem> ReadAllAsync(CancellationToken cancellationToken);
    }

    public sealed class ChatPushQueue : IChatPushQueue
    {
        private readonly Channel<ChatPushWorkItem> _channel = Channel.CreateBounded<ChatPushWorkItem>(new BoundedChannelOptions(512)
        {
            SingleReader = true,
            SingleWriter = false,
            FullMode = BoundedChannelFullMode.Wait,
            AllowSynchronousContinuations = false
        });

        public bool TryEnqueue(ChatPushWorkItem item) => _channel.Writer.TryWrite(item);
        public IAsyncEnumerable<ChatPushWorkItem> ReadAllAsync(CancellationToken cancellationToken) =>
            _channel.Reader.ReadAllAsync(cancellationToken);
    }
}
