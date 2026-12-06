using MiNet.Data.Dtos.Api;
using MiNet.Data.Models;

namespace MiNet.Data.Services
{
    public interface ICallService
    {
        Task<CallSessionApiDto> StartAsync(int conversationId, int callerId, CallKind kind, string? connectionId = null);
        Task<CallSessionApiDto> AcceptAsync(int callId, int userId, string? connectionId = null);
        Task<CallSessionApiDto> DeclineAsync(int callId, int userId);
        Task<CallSessionApiDto> CancelAsync(int callId, int userId);
        Task<CallSessionApiDto> EndAsync(int callId, int userId);
        Task<CallSessionApiDto> MarkConnectedAsync(int callId, int userId, string? connectionId = null);
        Task RelaySignalAsync(int callId, int userId, string signalType, string payload, string? connectionId = null);
        Task HeartbeatAsync(int callId, int userId, string connectionId);
        Task<CallHistoryPageApiDto> GetHistoryAsync(int conversationId, int userId, int skip, int take);
        Task<CallSessionApiDto?> GetAsync(int callId, int userId);
        Task<CallSessionApiDto> ResumeAsync(int callId, int userId, string? connectionId = null);
        Task SweepExpiredAsync(CancellationToken cancellationToken = default);
    }
}
