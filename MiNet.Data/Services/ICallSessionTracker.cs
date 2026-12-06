namespace MiNet.Data.Services
{
    public interface ICallSessionTracker
    {
        void Connected(int userId, string connectionId);
        DateTime? Disconnected(int userId, string connectionId);
        void BindCall(int callId, int userId, string connectionId, bool allowExpiredTransfer = false, int mediaLeaseSeconds = 30);
        bool OwnsConnection(int userId, string connectionId);
        string? GetCallConnectionId(int callId, int userId);
        bool OwnsCallConnection(int callId, int userId, string connectionId);
        void HeartbeatMedia(int callId, int userId, string connectionId);
        bool TryGetCallMediaHeartbeat(int callId, int userId, DateTime now, out DateTime lastHeartbeat);
        bool IsCallMediaLeaseExpired(int callId, int userId, DateTime now, int leaseSeconds);
        bool TryGetCallDisconnectedAt(int callId, int userId, DateTime now, out DateTime disconnectedAt);
        void ReleaseCall(int callId);
        bool IsOnline(int userId);
    }
}
