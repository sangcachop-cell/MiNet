namespace MiNet.Data.Services
{
    public interface IChatConnectionTracker
    {
        void AddConnection(int userId, string connectionId);
        void RemoveConnection(int userId, string connectionId);
        IReadOnlyCollection<string> GetConnections(int userId);
        IReadOnlyCollection<int> GetOnlineUserIds();
        bool IsOnline(int userId);
        void JoinConversation(int userId, string connectionId, int conversationId);
        void LeaveConversation(int userId, string connectionId, int conversationId);
        void RemoveUserFromConversation(int userId, int conversationId);
        IReadOnlyCollection<int> GetJoinedConversations(int userId, string connectionId);
        IReadOnlyCollection<string> GetConversationConnections(int conversationId, IEnumerable<int> activeUserIds);
        bool SetTyping(int userId, string connectionId, int conversationId, bool isTyping);
        void SetConversationActive(int userId, string connectionId, int conversationId, bool isActive);
        bool HasActiveConversation(int userId, int conversationId);
    }
}
