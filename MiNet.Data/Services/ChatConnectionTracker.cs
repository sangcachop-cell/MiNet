using System;
using System.Collections.Concurrent;
using System.Collections.Generic;
using System.Linq;

namespace MiNet.Data.Services
{
    public class ChatConnectionTracker : IChatConnectionTracker
    {
        private readonly ConcurrentDictionary<int, ConcurrentDictionary<string, byte>> _connections = new();

        public void AddConnection(int userId, string connectionId)
        {
            if (userId <= 0 || string.IsNullOrWhiteSpace(connectionId))
                return;

            while (true)
            {
                var userConnections = _connections.GetOrAdd(
                    userId,
                    static _ => new ConcurrentDictionary<string, byte>(StringComparer.Ordinal));

                lock (userConnections)
                {
                    if (_connections.TryGetValue(userId, out var current) && ReferenceEquals(current, userConnections))
                    {
                        userConnections[connectionId] = 0;
                        return;
                    }
                }
            }
        }

        public void RemoveConnection(int userId, string connectionId)
        {
            if (userId <= 0 || string.IsNullOrWhiteSpace(connectionId))
                return;

            if (!_connections.TryGetValue(userId, out var userConnections))
                return;

            lock (userConnections)
            {
                userConnections.TryRemove(connectionId, out _);
                if (userConnections.IsEmpty)
                {
                    _connections.TryRemove(
                        new KeyValuePair<int, ConcurrentDictionary<string, byte>>(userId, userConnections));
                }
            }
        }

        public IReadOnlyCollection<string> GetConnections(int userId)
        {
            if (userId <= 0)
                return Array.Empty<string>();

            if (_connections.TryGetValue(userId, out var userConnections))
                return userConnections.Keys.ToArray();

            return Array.Empty<string>();
        }
    }
}
