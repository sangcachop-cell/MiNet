using MiNet.Data.Dtos.Api;
using MiNet.Data.Models;

namespace MiNet.Data.Services
{
    public interface IChatService
    {
        Task<List<Conversation>> GetUserConversationsAsync(int userId);
        Task<Conversation?> GetConversationByIdAsync(int conversationId, int userId);
        Task<Conversation> CreateConversationAsync(List<int> memberUserIds, string? title = null, int? creatorUserId = null);
        Task<Message> SaveMessageAsync(int conversationId, int senderId, string content, MessageType type, string? fileUrl = null);
        Task<List<Message>> GetMessageHistoryAsync(int conversationId, int skip = 0, int take = 50);
        Task<bool> LeaveConversationAsync(int userId, int conversationId);
        Task<Conversation?> GetPrivateConversationAsync(int user1Id, int user2Id);
        Task<(Conversation Conversation, bool Created)> GetOrCreatePrivateConversationAsync(int user1Id, int user2Id);
        Task<bool> ConversationExistsAsync(int conversationId);
        Task<bool> IsMemberAsync(int conversationId, int userId);
        Task<bool> IsActiveMemberAsync(int conversationId, int userId);
        Task<bool> IsActiveUserAsync(int userId);
        Task<List<int>> GetExistingActiveUserIdsAsync(IEnumerable<int> userIds);
        Task<int> GetMessageCountAsync(int conversationId);
        Task<List<ConversationSummaryApiDto>> GetConversationSummariesAsync(int userId);
        Task<ConversationSummaryApiDto?> GetConversationSummaryAsync(int conversationId, int userId);
        Task<ChatConversationsPageApiDto> GetConversationPageAsync(int userId, int skip = 0, int take = 30, string? search = null);
        Task<ChatMessagesPageApiDto> GetMessagesPageAsync(int conversationId, int userId, int skip = 0, int take = 50,
            int? beforeId = null, int? afterId = null, string? search = null, int? throughId = null);
        Task<ChatReadReceiptApiDto> MarkAsReadAsync(int conversationId, int userId, int? lastReadMessageId = null);
        Task<ConversationSummaryApiDto> SetMuteAsync(int conversationId, int userId, bool isMuted);
        Task<Message> EditMessageAsync(int messageId, int userId, string content);
        Task<Message> DeleteMessageAsync(int messageId, int userId);
        Task<ConversationSummaryApiDto> RenameGroupAsync(int conversationId, int userId, string title);
        Task<ConversationSummaryApiDto> AddMembersAsync(int conversationId, int userId, IEnumerable<int> memberUserIds);
        Task<bool> RemoveMemberAsync(int conversationId, int userId, int memberUserId);
        Task<ConversationSummaryApiDto> TransferOwnershipAsync(int conversationId, int userId, int newOwnerUserId);
        Task RefreshAccountChatStateAsync(int userId);
        Task PublishPresenceAsync(int userId, bool isOnline);
        Task PublishTypingAsync(int conversationId, int userId, bool isTyping);
        Task<bool> CanDeliverPushAsync(int conversationId, int messageId, int recipientId);
        Task PublishCallLogAsync(int callId);
    }
}
