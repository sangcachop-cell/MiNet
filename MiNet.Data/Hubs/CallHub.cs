using System.Security.Claims;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.SignalR;
using MiNet.Data.Dtos.Api;
using MiNet.Data.Models;
using MiNet.Data.Services;

namespace MiNet.Data.Hubs
{
    [Authorize]
    public sealed class CallHub : Hub
    {
        private readonly ICallService _calls;
        private readonly ICallSessionTracker _tracker;
        private readonly IChatService _chat;

        public CallHub(ICallService calls, ICallSessionTracker tracker, IChatService chat)
        {
            _calls = calls;
            _tracker = tracker;
            _chat = chat;
        }

        public override async Task OnConnectedAsync()
        {
            var userId = CurrentUserId();
            if (!await _chat.IsActiveUserAsync(userId))
            {
                Context.Abort();
                return;
            }
            _tracker.Connected(userId, Context.ConnectionId);
            await base.OnConnectedAsync();
        }

        public override async Task OnDisconnectedAsync(Exception? exception)
        {
            if (TryGetUserId(out var userId)) _tracker.Disconnected(userId, Context.ConnectionId);
            await base.OnDisconnectedAsync(exception);
        }

        public Task<CallSessionApiDto> StartCall(int conversationId, CallKind kind) =>
            Execute(() => _calls.StartAsync(conversationId, CurrentUserId(), kind, Context.ConnectionId));

        public Task<CallSessionApiDto> AcceptCall(int callId) => Execute(() => _calls.AcceptAsync(callId, CurrentUserId(), Context.ConnectionId));
        public Task<CallSessionApiDto> ResumeCall(int callId) => Execute(() => _calls.ResumeAsync(callId, CurrentUserId(), Context.ConnectionId));
        public Task<CallSessionApiDto> DeclineCall(int callId) => Execute(() => _calls.DeclineAsync(callId, CurrentUserId()));
        public Task<CallSessionApiDto> CancelCall(int callId) => Execute(() => _calls.CancelAsync(callId, CurrentUserId()));
        public Task<CallSessionApiDto> EndCall(int callId) => Execute(() => _calls.EndAsync(callId, CurrentUserId()));
        public Task<CallSessionApiDto> MarkCallConnected(int callId) => Execute(() =>
            _calls.MarkConnectedAsync(callId, CurrentUserId(), Context.ConnectionId));
        public Task RelayCallSignal(int callId, string signalType, string payload) => Execute(() =>
            _calls.RelaySignalAsync(callId, CurrentUserId(), signalType, payload, Context.ConnectionId));
        public Task HeartbeatCall(int callId) => Execute(() =>
            _calls.HeartbeatAsync(callId, CurrentUserId(), Context.ConnectionId));

        private int CurrentUserId() => TryGetUserId(out var id) ? id : throw new HubException("Unauthorized user.");

        private bool TryGetUserId(out int id) =>
            int.TryParse(Context.User?.FindFirstValue(ClaimTypes.NameIdentifier), out id) && id > 0;

        private static async Task Execute(Func<Task> action)
        {
            try { await action(); }
            catch (CallOperationException ex) { throw new HubException(ex.Message); }
        }

        private static async Task<T> Execute<T>(Func<Task<T>> action)
        {
            try { return await action(); }
            catch (CallOperationException ex) { throw new HubException(ex.Message); }
        }
    }
}
