namespace MiNet.Data.Services
{
    public sealed class CallSessionTracker : ICallSessionTracker
    {
        private sealed record CallConnection(string? ConnectionId, DateTime? DisconnectedAt, DateTime? LastMediaHeartbeat, DateTime MediaLeaseStartedAt);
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
                    var leaseAt = current.LastMediaHeartbeat ?? current.MediaLeaseStartedAt;
                    var expired = leaseAt.AddSeconds(Math.Clamp(mediaLeaseSeconds, 10, 60)) <= DateTime.Now;
                    if (!allowExpiredTransfer || !current.DisconnectedAt.HasValue && !expired)
                        throw new CallOperationException(409, "This call is active on another connection.");
                    current = current with { ConnectionId = null, DisconnectedAt = current.DisconnectedAt ?? DateTime.Now };
                }
                // Binding a signaling socket does not renew the media lease.
                _calls[key] = current is null
                    ? new CallConnection(connectionId, null, null, DateTime.Now)
                    : current with { ConnectionId = connectionId, DisconnectedAt = null };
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
                var call = GetOrObserveCall(callId, userId, now);
                lastHeartbeat = call.LastMediaHeartbeat ?? default;
                return call.LastMediaHeartbeat.HasValue;
            }
        }

        public bool IsCallMediaLeaseExpired(int callId, int userId, DateTime now, int leaseSeconds)
        {
            lock (_gate)
            {
                var call = GetOrObserveCall(callId, userId, now);
                var leaseAt = call.LastMediaHeartbeat ?? call.MediaLeaseStartedAt;
                return leaseAt.AddSeconds(Math.Clamp(leaseSeconds, 10, 60)) <= now;
            }
        }

        public bool TryGetCallDisconnectedAt(int callId, int userId, DateTime now, out DateTime disconnectedAt)
        {
            lock (_gate)
            {
                var call = GetOrObserveCall(callId, userId, now);
                disconnectedAt = call.DisconnectedAt ?? default;
                return call.DisconnectedAt.HasValue;
            }
        }

        // Called under _gate; first observation starts one recovery grace window and one finite initial media lease.
        private CallConnection GetOrObserveCall(int callId, int userId, DateTime now)
        {
            var key = (callId, userId);
            if (!_calls.TryGetValue(key, out var call))
                _calls[key] = call = new CallConnection(null, now, null, now);
            return call;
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
