using MiNet.Data.Dtos.Api;

namespace MiNet.ViewModels.Chat
{
    public class ChatListVM
    {
        public ChatConversationsPageApiDto Page { get; set; } = new();
        public int CurrentUserId { get; set; }
        public ConversationSummaryApiDto? Conversation { get; set; }
        public ChatMessagesPageApiDto MessagePage { get; set; } = new();
    }

    public class ConversationDetailsVM : ChatListVM { }
}
