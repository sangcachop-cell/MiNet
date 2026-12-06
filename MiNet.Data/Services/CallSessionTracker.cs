namespace MiNet.Data.Services
{
    public sealed class CallSessionTracker : ICallSessionTracker
    {
        private sealed record CallConnection(string? ConnectionId, DateTime? DisconnectedAt, DateTime? LastMediaHeartbeat);
        private readonly Dictionary<string, int> _connections = new(StringComparer.Ordinal);
        private readonly Dictionary<(int CallId, int UserId), CallConnection> _calls = new();
        private readonly object _gate = new();

        public void Connected(int userId, string connectionId)
        {
            lock (_gate) _connections[connectionId] = userId;
        }

        public DateTime? Disconnected(int userId, string connectionId)
        {
            lock (_gate)
            {
                if (!_connections.TryGetValue(connectionId, out var owner) || owner != userId) return null;
                _connections.Remove(connectionId);
                var now = DateTime.Now;
                foreach (var key in _calls.Where(p => p.Key.UserId == userId && p.Value.ConnectionId == connectionId).Select(p => p.Key).ToArray())
                {
                    var current = _calls[key];
                    _calls[key] = current with { ConnectionId = null, DisconnectedAt = now };
                }
                return now;
            }
        }

        public void BindCall(int callId, int userId, string connectionId, bool allowExpiredTransfer = false, int mediaLeaseSeconds = 30)
        {
            lock (_gate)
            {
                if (!_connections.TryGetValue(connectionId, out var owner) || owner != userId)
                    throw new CallOperationException(403, "The call connection is no longer available.");
                var key = (callId, userId);
                if (_calls.TryGetValue(key, out var current) && current.ConnectionId != null && current.ConnectionId != connectionId)
                {
                    var expired = current.LastMediaHeartbeat.HasValue &&
                        current.LastMediaHeartbeat.Value.AddSeconds(Math.Clamp(mediaLeaseSeconds, 10, 60)) <= DateTime.Now;
                    if (!allowExpiredTransfer || !current.DisconnectedAt.HasValue && !expired)
                        throw new CallOperationException(409, "This call is active on another connection.");
                    current = current with { ConnectionId = null, DisconnectedAt = current.DisconnectedAt ?? DateTime.Now };
                }
                _calls[key] = current is null
                    ? new CallConnection(connectionId, null, null)
                    : current with { ConnectionId = connectionId, DisconnectedAt = null, LastMediaHeartbeat = current.LastMediaHeartbeat.HasValue ? DateTime.Now : null };
            }
        }

        public bool OwnsConnection(int userId, string connectionId)
        {
            lock (_gate) return _connections.TryGetValue(connectionId, out var owner) && owner == userId;
        }

        public string? GetCallConnectionId(int callId, int userId)
        {
            lock (_gate) return _calls.TryGetValue((callId, userId), out var call) && call.ConnectionId != null &&
                _connections.TryGetValue(call.ConnectionId, out var owner) && owner == userId ? call.ConnectionId : null;
        }

        public bool OwnsCallConnection(int callId, int userId, string connectionId)
        {
            lock (_gate) return _calls.TryGetValue((callId, userId), out var call) && call.ConnectionId == connectionId
                && _connections.TryGetValue(connectionId, out var owner) && owner == userId;
        }

        public void HeartbeatMedia(int callId, int userId, string connectionId)
        {
            lock (_gate)
            {
                var key = (callId, userId);
                if (!_calls.TryGetValue(key, out var call) || call.ConnectionId != connectionId ||
                    !_connections.TryGetValue(connectionId, out var owner) || owner != userId)
                    throw new CallOperationException(403, "The call media connection is no longer active.");
                _calls[key] = call with { DisconnectedAt = null, LastMediaHeartbeat = DateTime.Now };
            }
        }

        public bool TryGetCallMediaHeartbeat(int callId, int userId, DateTime now, out DateTime lastHeartbeat)
        {
            lock (_gate)
            {
                var key = (callId, userId);
                if (!_calls.TryGetValue(key, out var call))
                {
                    // A newly observed persisted call receives one restart recovery grace window.
                    _calls[key] = new CallConnection(null, now, null);
                    lastHeartbeat = default;
                    return false;
                }
                lastHeartbeat = call.LastMediaHeartbeat ?? default;
                return call.LastMediaHeartbeat.HasValue;
            }
        }

        public bool IsCallMediaLeaseExpired(int callId, int userId, DateTime now, int leaseSeconds) =>
            TryGetCallMediaHeartbeat(callId, userId, now, out var lastHeartbeat) &&
            lastHeartbeat.AddSeconds(Math.Clamp(leaseSeconds, 10, 60)) <= now;

        public bool TryGetCallDisconnectedAt(int callId, int userId, DateTime now, out DateTime disconnectedAt)
        {
            lock (_gate)
            {
                var key = (callId, userId);
                if (!_calls.TryGetValue(key, out var call))
                {
                    // A persisted call first seen after a single-instance restart receives one recovery grace window.
                    call = new CallConnection(null, now, null);
                    _calls[key] = call;
                }
                disconnectedAt = call.DisconnectedAt ?? default;
                return call.DisconnectedAt.HasValue;
            }
        }

        public void ReleaseCall(int callId)
        {
            lock (_gate)
                foreach (var key in _calls.Keys.Where(k => k.CallId == callId).ToArray()) _calls.Remove(key);
        }

        public bool IsOnline(int userId)
        {
            lock (_gate) return _connections.Values.Contains(userId);
        }
    }
}
