using System.Data;
using System.Text;
using Microsoft.AspNetCore.SignalR;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Storage;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;
using MiNet.Data.Dtos.Api;
using MiNet.Data.Helpers.Options;
using MiNet.Data.Hubs;
using MiNet.Data.Models;

namespace MiNet.Data.Services
{
    public sealed class CallService : ICallService
    {
        private readonly AppDbContext _db;
        private readonly ICallSessionTracker _tracker;
        private readonly IHubContext<CallHub> _hub;
        private readonly IChatService _chat;
        private readonly CallOptions _options;
        private readonly ILogger<CallService> _logger;

        public CallService(AppDbContext db, ICallSessionTracker tracker, IHubContext<CallHub> hub,
            IChatService chat, IOptions<CallOptions> options, ILogger<CallService> logger)
        {
            _db = db;
            _tracker = tracker;
            _hub = hub;
            _chat = chat;
            _options = options.Value;
            _logger = logger;
        }

        public async Task<CallSessionApiDto> StartAsync(int conversationId, int callerId, CallKind kind, string connectionId)
        {
            if (kind is not (CallKind.Audio or CallKind.Video)) throw Error(400, "The call type is invalid.");
            if (string.IsNullOrWhiteSpace(connectionId) || !_tracker.OwnsConnection(callerId, connectionId))
                throw Error(403, "The call connection is no longer available.");
            CallSession session;
            int targetId;
            await using (var transaction = await BeginConversationAsync(conversationId))
            {
                var members = await ActivePrivateMembersAsync(conversationId);
                if (!members.Contains(callerId)) throw Error(403, "Calls require an active private conversation with exactly two active members.");
                targetId = members.Single(id => id != callerId);
                foreach (var id in members.Order()) await LockAsync($"minet:call-user:{id}");
                var busy = await _db.CallParticipants.AsNoTracking().AnyAsync(p => members.Contains(p.UserId) &&
                    (p.CallSession.Status == CallSessionStatus.Ringing || p.CallSession.Status == CallSessionStatus.Accepted || p.CallSession.Status == CallSessionStatus.Connected));
                if (busy) throw Error(409, "One of the participants is already in a call.");
                var now = DateTime.Now;
                session = new CallSession
                {
                    ConversationId = conversationId, InitiatedByUserId = callerId, Kind = kind,
                    Status = CallSessionStatus.Ringing, DateCreated = now,
                    ExpiresAt = now.AddSeconds(Math.Clamp(_options.RingTimeoutSeconds, 35, 45)),
                    Participants = new List<CallParticipant>
                    {
                        new() { UserId = callerId, Status = CallParticipantStatus.Accepted, DateCreated = now, JoinedAt = now },
                        new() { UserId = targetId, Status = CallParticipantStatus.Invited, DateCreated = now }
                    }
                };
                _db.CallSessions.Add(session);
                await _db.SaveChangesAsync();
                await transaction.CommitAsync();
            }
            _tracker.BindCall(session.Id, callerId, connectionId);
            var dto = await MapAsync(session.Id);
            await PublishAsync("IncomingCall", dto, targetId);
            await PublishAsync("CallStateChanged", dto, callerId);
            return dto;
        }

        public Task<CallSessionApiDto> AcceptAsync(int callId, int userId, string connectionId) => MutateAsync(callId, userId, CallAction.Accept, connectionId);
        public Task<CallSessionApiDto> DeclineAsync(int callId, int userId) => MutateAsync(callId, userId, CallAction.Decline);
        public Task<CallSessionApiDto> CancelAsync(int callId, int userId) => MutateAsync(callId, userId, CallAction.Cancel);
        public Task<CallSessionApiDto> EndAsync(int callId, int userId) => MutateAsync(callId, userId, CallAction.End);
        public Task<CallSessionApiDto> MarkConnectedAsync(int callId, int userId, string connectionId) => MutateAsync(callId, userId, CallAction.Connect, connectionId);

        public async Task RelaySignalAsync(int callId, int userId, string signalType, string payload, string connectionId)
        {
            if (string.IsNullOrWhiteSpace(payload) || Encoding.UTF8.GetByteCount(payload) > 16 * 1024)
                throw Error(400, "Signaling payload must be between 1 byte and 16 KB.");
            if (signalType is not ("offer" or "answer" or "ice")) throw Error(400, "Unsupported signaling type.");
            var conversationId = await ConversationIdAsync(callId, userId);
            string targetConnection;
            await using (var transaction = await BeginConversationAsync(conversationId))
            {
                var call = await LoadCurrentCallAsync(callId);
                await RequireCurrentParticipantsAsync(call, userId);
                if (call.Status is not (CallSessionStatus.Accepted or CallSessionStatus.Connected) ||
                    call.Status == CallSessionStatus.Accepted && call.ExpiresAt <= DateTime.Now)
                    throw Error(409, "Signaling is not allowed in this call state.");
                RequireRecoveryWindow(call);
                RequireMediaConnection(callId, userId, connectionId);
                if (signalType == "offer" && userId != call.InitiatedByUserId) throw Error(403, "Only the caller can send an offer.");
                if (signalType == "answer" && userId == call.InitiatedByUserId) throw Error(403, "Only the invited participant can send an answer.");
                var targetId = call.Participants.Single(p => p.UserId != userId).UserId;
                targetConnection = _tracker.GetCallConnectionId(callId, targetId)
                    ?? throw Error(409, "The other participant must resume before receiving media signals.");
                await transaction.CommitAsync();
            }
            await _hub.Clients.Client(targetConnection).SendAsync("CallSignal", new { callId, senderId = userId, signalType, payload });
        }

        public async Task HeartbeatAsync(int callId, int userId, string connectionId)
        {
            var conversationId = await ConversationIdAsync(callId, userId);
            await using (var transaction = await BeginConversationAsync(conversationId))
            {
                var call = await LoadCurrentCallAsync(callId);
                await RequireCurrentParticipantsAsync(call, userId);
                if (call.Status is not (CallSessionStatus.Accepted or CallSessionStatus.Connected) ||
                    call.Status == CallSessionStatus.Accepted && call.ExpiresAt <= DateTime.Now)
                    throw Error(409, "A media heartbeat is not allowed in this call state.");
                RequireRecoveryWindow(call);
                RequireMediaConnection(callId, userId, connectionId);
                await transaction.CommitAsync();
            }
            _tracker.HeartbeatMedia(callId, userId, connectionId);
        }

        private void RequireMediaConnection(int callId, int userId, string? connectionId)
        {
            if (string.IsNullOrWhiteSpace(connectionId) || !_tracker.OwnsCallConnection(callId, userId, connectionId))
                throw Error(403, "Resume the call on this connection before sending media signals.");
        }

        public async Task<CallHistoryPageApiDto> GetHistoryAsync(int conversationId, int userId, int skip, int take)
        {
            if (!await IsActiveMemberAsync(conversationId, userId)) throw Error(403, "You are not an active member of this conversation.");
            skip = Math.Max(0, skip);
            take = take < 1 ? 20 : Math.Min(take, 50);
            var query = _db.CallSessions.AsNoTracking().Where(c => c.ConversationId == conversationId);
            var total = await query.CountAsync();
            var calls = await query.Include(c => c.Participants).ThenInclude(p => p.User)
                .OrderByDescending(c => c.DateCreated).ThenByDescending(c => c.Id).Skip(skip).Take(take + 1).ToListAsync();
            return new CallHistoryPageApiDto
            {
                Items = calls.Take(take).Select(Map).ToList(), Skip = skip, Take = take,
                TotalCount = total, HasMore = calls.Count > take
            };
        }

        public async Task<CallSessionApiDto?> GetAsync(int callId, int userId)
        {
            var call = await _db.CallSessions.AsNoTracking().Include(c => c.Participants).ThenInclude(p => p.User).SingleOrDefaultAsync(c => c.Id == callId);
            if (call == null || call.Participants.All(p => p.UserId != userId)) return null;
            if (!await IsActiveMemberAsync(call.ConversationId, userId)) throw Error(403, "You are not an active member of this conversation.");
            return Map(call);
        }

        public async Task<CallSessionApiDto> ResumeAsync(int callId, int userId, string connectionId)
        {
            if (string.IsNullOrWhiteSpace(connectionId))
                throw Error(403, "The call connection is no longer available.");
            var conversationId = await ConversationIdAsync(callId, userId);
            await using (var transaction = await BeginConversationAsync(conversationId))
            {
                var call = await LoadCurrentCallAsync(callId);
                await RequireCurrentParticipantsAsync(call, userId);
                if (!CallLifecycle.IsActive(call.Status) || call.Status != CallSessionStatus.Connected && call.ExpiresAt <= DateTime.Now)
                    throw Error(409, "This call is no longer available.");
                if (call.Status == CallSessionStatus.Ringing && call.InitiatedByUserId != userId)
                    throw Error(403, "Accept the invitation before resuming this call.");
                RequireRecoveryWindow(call);
                await transaction.CommitAsync();
            }
            _tracker.BindCall(callId, userId, connectionId, allowExpiredTransfer: true, mediaLeaseSeconds: _options.MediaLeaseSeconds);
            return await MapAsync(callId);
        }

        public async Task SweepExpiredAsync(CancellationToken cancellationToken = default)
        {
            var ids = await _db.CallSessions.AsNoTracking().Where(c => c.Status == CallSessionStatus.Ringing ||
                c.Status == CallSessionStatus.Accepted || c.Status == CallSessionStatus.Connected).Select(c => c.Id).ToListAsync(cancellationToken);
            foreach (var id in ids)
            {
                cancellationToken.ThrowIfCancellationRequested();
                try { await SweepCallAsync(id); }
                catch (CallOperationException ex) when (ex.StatusCode is 404 or 409) { }
            }
        }

        private async Task<CallSessionApiDto> MutateAsync(int callId, int userId, CallAction action, string? connectionId = null)
        {
            var conversationId = await ConversationIdAsync(callId, userId);
            bool terminal;
            await using (var transaction = await BeginConversationAsync(conversationId))
            {
                var call = await LoadCurrentCallAsync(callId);
                foreach (var id in call.Participants.Select(p => p.UserId).Order()) await LockAsync($"minet:call-user:{id}");
                await RequireCurrentParticipantsAsync(call, userId);
                if (action is not (CallAction.End or CallAction.Cancel or CallAction.Decline))
                    RequireRecoveryWindow(call);
                if (action == CallAction.Accept && (string.IsNullOrWhiteSpace(connectionId) || !_tracker.OwnsConnection(userId, connectionId)))
                    throw Error(403, "The call connection is no longer available.");
                if (action == CallAction.Connect) RequireMediaConnection(callId, userId, connectionId);
                terminal = CallLifecycle.Apply(call, userId, action, DateTime.Now, _options.SetupTimeoutSeconds);
                if (terminal) await AddCallLogAsync(call);
                await _db.SaveChangesAsync();
                await transaction.CommitAsync();
            }
            if (action == CallAction.Accept) _tracker.BindCall(callId, userId, connectionId!);
            if (action == CallAction.Connect) _tracker.HeartbeatMedia(callId, userId, connectionId!);
            return await PublishCurrentAsync(callId, terminal);
        }

        private async Task SweepCallAsync(int callId)
        {
            var conversationId = await ConversationIdAsync(callId);
            await using (var transaction = await BeginConversationAsync(conversationId))
            {
                var call = await LoadCurrentCallAsync(callId);
                if (!CallLifecycle.IsActive(call.Status)) return;
                foreach (var id in call.Participants.Select(p => p.UserId).Order()) await LockAsync($"minet:call-user:{id}");
                var now = DateTime.Now;
                var members = await CurrentActiveMemberIdsAsync(conversationId);
                string? reason = null;
                var status = CallSessionStatus.Failed;
                var privateConversation = await _db.Conversations.AsNoTracking().AnyAsync(c => c.Id == conversationId && !c.IsGroup);
                if (!privateConversation || members.Length != 2 || call.Participants.Count != 2 ||
                    call.Participants.Any(p => !members.Contains(p.UserId))) reason = "participant_unavailable";
                else if (call.Status == CallSessionStatus.Ringing && call.ExpiresAt <= now) { reason = "timeout"; status = CallSessionStatus.Missed; }
                else if (call.Status == CallSessionStatus.Accepted && call.ExpiresAt <= now) reason = "connection_timeout";
                else if (call.Status == CallSessionStatus.Connected && call.Participants.Any(p =>
                    _tracker.IsCallMediaLeaseExpired(call.Id, p.UserId, now, _options.MediaLeaseSeconds)))
                { reason = "media_timeout"; status = CallSessionStatus.Ended; }
                else if (RecoveryExpired(call, now))
                { reason = "disconnected"; status = CallSessionStatus.Ended; }
                if (reason == null) return;
                CallLifecycle.Terminate(call, status, reason, now);
                await AddCallLogAsync(call);
                await _db.SaveChangesAsync();
                await transaction.CommitAsync();
            }
            await PublishCurrentAsync(callId, terminal: true);
        }

        private async Task AddCallLogAsync(CallSession call)
        {
            _db.Messages.Add(new Message
            {
                ConversationId = call.ConversationId, SenderId = call.InitiatedByUserId, CallSessionId = call.Id,
                Content = $"{call.Kind} call {call.Status.ToString().ToLowerInvariant()}", Type = MessageType.CallLog, DateSent = call.EndedAt!.Value
            });
            await _db.Conversations.Where(c => c.Id == call.ConversationId)
                .ExecuteUpdateAsync(s => s.SetProperty(c => c.UpdatedAt, call.EndedAt));
        }

        private async Task<int> ConversationIdAsync(int callId, int? userId = null)
        {
            var id = await _db.CallSessions.AsNoTracking().Where(c => c.Id == callId &&
                (!userId.HasValue || c.Participants.Any(p => p.UserId == userId.Value))).Select(c => (int?)c.ConversationId).SingleOrDefaultAsync();
            return id ?? throw Error(404, "Call was not found.");
        }

        private async Task<CallSession> LoadCurrentCallAsync(int callId)
        {
            // The same worker scope may revisit a call after another request committed a transition.
            foreach (var entry in _db.ChangeTracker.Entries<CallParticipant>().Where(e => e.Entity.CallSessionId == callId).ToArray()) entry.State = EntityState.Detached;
            foreach (var entry in _db.ChangeTracker.Entries<CallSession>().Where(e => e.Entity.Id == callId).ToArray()) entry.State = EntityState.Detached;
            return await _db.CallSessions.Include(c => c.Participants).SingleOrDefaultAsync(c => c.Id == callId)
                ?? throw Error(404, "Call was not found.");
        }

        private async Task<int[]> ActivePrivateMembersAsync(int conversationId)
        {
            var conversation = await _db.Conversations.AsNoTracking().Where(c => c.Id == conversationId).Select(c => new { c.IsGroup }).SingleOrDefaultAsync();
            if (conversation == null) throw Error(404, "Conversation was not found.");
            var all = await _db.ConversationMembers.AsNoTracking().Where(m => m.ConversationId == conversationId).Select(m => m.UserId).ToArrayAsync();
            var active = await CurrentActiveMemberIdsAsync(conversationId);
            if (conversation.IsGroup || all.Length != 2 || active.Length != 2 || all.Distinct().Count() != 2)
                throw Error(403, "Calls require an active private conversation with exactly two active members.");
            return active;
        }

        private async Task RequireCurrentParticipantsAsync(CallSession call, int userId)
        {
            if (call.Participants.All(p => p.UserId != userId)) throw Error(404, "Call was not found.");
            var members = await ActivePrivateMembersAsync(call.ConversationId);
            if (call.Participants.Count != 2 || call.Participants.Any(p => !members.Contains(p.UserId)))
                throw Error(403, "A call participant is no longer an active conversation member.");
        }

        private Task<int[]> CurrentActiveMemberIdsAsync(int conversationId)
        {
            var now = DateTimeOffset.Now;
            return _db.ConversationMembers.AsNoTracking().Where(m => m.ConversationId == conversationId && !m.User.IsDeleted &&
                (m.User.LockoutEnd == null || m.User.LockoutEnd <= now)).Select(m => m.UserId).ToArrayAsync();
        }

        private Task<bool> IsActiveMemberAsync(int conversationId, int userId)
        {
            var now = DateTimeOffset.Now;
            return _db.ConversationMembers.AsNoTracking().AnyAsync(m => m.ConversationId == conversationId && m.UserId == userId &&
                !m.User.IsDeleted && (m.User.LockoutEnd == null || m.User.LockoutEnd <= now));
        }

        private bool RecoveryExpired(CallSession call, DateTime now) => call.Participants.Where(p => p.Status != CallParticipantStatus.Invited).Any(p =>
            _tracker.TryGetCallDisconnectedAt(call.Id, p.UserId, now, out var at) && at.AddSeconds(Math.Clamp(_options.DisconnectGraceSeconds, 5, 30)) <= now);

        private void RequireRecoveryWindow(CallSession call)
        {
            var now = DateTime.Now;
            if (CallLifecycle.IsActive(call.Status) && RecoveryExpired(call, now))
                throw Error(409, "The call recovery window has expired.");
            if (call.Status == CallSessionStatus.Connected && call.Participants.Any(p =>
                _tracker.IsCallMediaLeaseExpired(call.Id, p.UserId, now, _options.MediaLeaseSeconds)))
                throw Error(409, "The call media lease has expired.");
        }

        private async Task<IDbContextTransaction> BeginConversationAsync(int conversationId)
        {
            var transaction = await _db.Database.BeginTransactionAsync(IsolationLevel.ReadCommitted);
            try { await LockAsync($"minet:conversation:{conversationId}"); return transaction; }
            catch { await transaction.DisposeAsync(); throw; }
        }

        private Task<int> LockAsync(string resource) => _db.Database.ExecuteSqlInterpolatedAsync(
            $"DECLARE @lockResult INT; EXEC @lockResult = sp_getapplock @Resource = {resource}, @LockMode = 'Exclusive', @LockOwner = 'Transaction', @LockTimeout = 5000; IF @lockResult < 0 THROW 50002, 'Failed to acquire call lock.', 1;");

        private async Task<CallSessionApiDto> MapAsync(int id) => Map(await _db.CallSessions.AsNoTracking()
            .Include(c => c.Participants).ThenInclude(p => p.User).SingleAsync(c => c.Id == id));

        private static CallSessionApiDto Map(CallSession call) => new()
        {
            Id = call.Id, ConversationId = call.ConversationId, InitiatedByUserId = call.InitiatedByUserId,
            Kind = call.Kind, Status = call.Status, DateCreated = ChatApiMapper.LocalTime(call.DateCreated), ExpiresAt = ChatApiMapper.LocalTime(call.ExpiresAt),
            ConnectedAt = call.ConnectedAt.HasValue ? ChatApiMapper.LocalTime(call.ConnectedAt.Value) : null,
            EndedAt = call.EndedAt.HasValue ? ChatApiMapper.LocalTime(call.EndedAt.Value) : null, EndReason = call.EndReason,
            Participants = call.Participants.OrderBy(p => p.Id).Select(p => new CallParticipantApiDto
            {
                UserId = p.UserId, Name = p.User.IsDeleted ? "User unavailable" : p.User.Name,
                Status = p.Status, JoinedAt = p.JoinedAt.HasValue ? ChatApiMapper.LocalTime(p.JoinedAt.Value) : null,
                LeftAt = p.LeftAt.HasValue ? ChatApiMapper.LocalTime(p.LeftAt.Value) : null
            }).ToList()
        };

        private async Task<CallSessionApiDto> PublishCurrentAsync(int callId, bool terminal)
        {
            var dto = await MapAsync(callId);
            var recipients = await CurrentActiveMemberIdsAsync(dto.ConversationId);
            await PublishAsync("CallStateChanged", dto, dto.Participants.Select(p => p.UserId).Intersect(recipients).ToArray());
            if (terminal)
            {
                _tracker.ReleaseCall(callId);
                try { await _chat.PublishCallLogAsync(callId); }
                catch (Exception ex) { _logger.LogWarning(ex, "Call log delivery failed for call {CallId}; clients can resynchronize.", callId); }
            }
            return dto;
        }

        private async Task PublishAsync(string eventName, CallSessionApiDto dto, params int[] userIds)
        {
            try { await _hub.Clients.Users(userIds.Distinct().Select(id => id.ToString()).ToArray()).SendAsync(eventName, dto); }
            catch (Exception ex) { _logger.LogWarning(ex, "Call state delivery failed for call {CallId}; persistence remains authoritative.", dto.Id); }
        }

        private static CallOperationException Error(int status, string message) => new(status, message);
    }
}
