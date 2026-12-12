namespace MiNet.Data.Services
{
    // State is local to one server instance; distributed hosting needs a backplane.
    public sealed class ChatConnectionTracker : IChatConnectionTracker
    {
        private sealed class ConnectionState
        {
            public HashSet<int> Conversations { get; } = new();
            public Dictionary<int, DateTime> TypingUntil { get; } = new();
            public Dictionary<int, DateTime> ActiveUntil { get; } = new();
        }

        private readonly object _gate = new();
        private readonly Dictionary<int, Dictionary<string, ConnectionState>> _connections = new();

        public void AddConnection(int userId, string connectionId)
        {
            if (userId <= 0 || string.IsNullOrWhiteSpace(connectionId)) return;
            lock (_gate)
            {
                if (!_connections.TryGetValue(userId, out var connections))
                    _connections[userId] = connections = new(StringComparer.Ordinal);
                connections.TryAdd(connectionId, new());
            }
        }

        public void RemoveConnection(int userId, string connectionId)
        {
            lock (_gate)
            {
                if (!_connections.TryGetValue(userId, out var connections)) return;
                connections.Remove(connectionId);
                if (connections.Count == 0) _connections.Remove(userId);
            }
        }

        public IReadOnlyCollection<string> GetConnections(int userId)
        {
            lock (_gate)
                return _connections.TryGetValue(userId, out var connections) ? connections.Keys.ToArray() : Array.Empty<string>();
        }

        public IReadOnlyCollection<int> GetOnlineUserIds()
        {
            lock (_gate) return _connections.Keys.ToArray();
        }

        public bool IsOnline(int userId)
        {
            lock (_gate) return _connections.ContainsKey(userId);
        }

        public void JoinConversation(int userId, string connectionId, int conversationId)
        {
            lock (_gate)
                if (TryConnection(userId, connectionId, out var state)) state.Conversations.Add(conversationId);
        }

        public void LeaveConversation(int userId, string connectionId, int conversationId)
        {
            lock (_gate)
            {
                if (!TryConnection(userId, connectionId, out var state)) return;
                state.Conversations.Remove(conversationId);
                state.TypingUntil.Remove(conversationId);
                state.ActiveUntil.Remove(conversationId);
            }
        }

        public void RemoveUserFromConversation(int userId, int conversationId)
        {
            lock (_gate)
            {
                if (!_connections.TryGetValue(userId, out var connections)) return;
                foreach (var state in connections.Values)
                {
                    state.Conversations.Remove(conversationId);
                    state.TypingUntil.Remove(conversationId);
                    state.ActiveUntil.Remove(conversationId);
                }
            }
        }

        public IReadOnlyCollection<int> GetJoinedConversations(int userId, string connectionId)
        {
            lock (_gate) return TryConnection(userId, connectionId, out var state) ? state.Conversations.ToArray() : Array.Empty<int>();
        }

        public IReadOnlyCollection<string> GetConversationConnections(int conversationId, IEnumerable<int> activeUserIds)
        {
            lock (_gate)
            {
                return activeUserIds.Distinct().Where(_connections.ContainsKey)
                    .SelectMany(id => _connections[id].Where(c => c.Value.Conversations.Contains(conversationId)).Select(c => c.Key))
                    .ToArray();
            }
        }

        public bool SetTyping(int userId, string connectionId, int conversationId, bool isTyping)
        {
            lock (_gate)
            {
                if (TryConnection(userId, connectionId, out var state) && state.Conversations.Contains(conversationId))
                {
                    if (isTyping) state.TypingUntil[conversationId] = DateTime.Now.AddSeconds(6);
                    else state.TypingUntil.Remove(conversationId);
                }
                return _connections.TryGetValue(userId, out var connections) && connections.Values.Any(c =>
                    c.TypingUntil.TryGetValue(conversationId, out var expires) && expires > DateTime.Now);
            }
        }

        public void SetConversationActive(int userId, string connectionId, int conversationId, bool isActive)
        {
            lock (_gate)
            {
                if (!TryConnection(userId, connectionId, out var state) || !state.Conversations.Contains(conversationId)) return;
                if (isActive) state.ActiveUntil[conversationId] = DateTime.Now.AddSeconds(45);
                else state.ActiveUntil.Remove(conversationId);
            }
        }

        public bool HasActiveConversation(int userId, int conversationId)
        {
            lock (_gate)
                return _connections.TryGetValue(userId, out var connections) && connections.Values.Any(c =>
                    c.Conversations.Contains(conversationId) && c.ActiveUntil.TryGetValue(conversationId, out var expires) && expires > DateTime.Now);
        }

        private bool TryConnection(int userId, string connectionId, out ConnectionState state)
        {
            state = null!;
            return _connections.TryGetValue(userId, out var connections) && connections.TryGetValue(connectionId, out state!);
        }
    }
}
