using System.Security.Claims;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.SignalR;
using MiNet.Data.Dtos.Api;
using MiNet.Data.Models;
using MiNet.Data.Services;

namespace MiNet.Data.Hubs
{
    [Authorize]
    public class ChatHub : Hub
    {
        private readonly IChatService _chat;
        private readonly IChatConnectionTracker _connections;

        public ChatHub(IChatService chatService, IChatConnectionTracker connectionTracker)
        {
            _chat = chatService;
            _connections = connectionTracker;
        }

        public override async Task OnConnectedAsync()
        {
            var userId = GetCurrentUserId();
            if (!await _chat.IsActiveUserAsync(userId))
            {
                Context.Abort();
                return;
            }
            var wasOnline = _connections.IsOnline(userId);
            _connections.AddConnection(userId, Context.ConnectionId);
            if (!wasOnline) await _chat.PublishPresenceAsync(userId, true);
            await base.OnConnectedAsync();
        }

        public override async Task OnDisconnectedAsync(Exception? exception)
        {
            if (TryGetCurrentUserId(out var userId))
            {
                var rooms = _connections.GetJoinedConversations(userId, Context.ConnectionId);
                _connections.RemoveConnection(userId, Context.ConnectionId);
                if (!_connections.IsOnline(userId)) await _chat.PublishPresenceAsync(userId, false);
                if (await _chat.IsActiveUserAsync(userId))
                    foreach (var room in rooms)
                        if (await _chat.IsActiveMemberAsync(room, userId))
                            await _chat.PublishTypingAsync(room, userId, _connections.SetTyping(userId, Context.ConnectionId, room, false));
            }
            await base.OnDisconnectedAsync(exception);
        }

        public Task JoinConversation(int conversationId) => Execute(async () =>
        {
            var userId = GetCurrentUserId();
            await RequireMember(conversationId, userId);
            _connections.JoinConversation(userId, Context.ConnectionId, conversationId);
            await Groups.AddToGroupAsync(Context.ConnectionId, $"Conversation_{conversationId}");
        });

        public Task LeaveConversation(int conversationId) => Execute(async () =>
        {
            var userId = GetCurrentUserId();
            _connections.LeaveConversation(userId, Context.ConnectionId, conversationId);
            await Groups.RemoveFromGroupAsync(Context.ConnectionId, $"Conversation_{conversationId}");
            if (await _chat.IsActiveMemberAsync(conversationId, userId))
                await _chat.PublishTypingAsync(conversationId, userId, _connections.SetTyping(userId, Context.ConnectionId, conversationId, false));
        });

        public Task<ChatMessageApiDto> SendMessage(int conversationId, string? content, string? fileUrl, int type) => Execute(async () =>
            ChatApiMapper.MapMessage(await _chat.SaveMessageAsync(conversationId, GetCurrentUserId(), content ?? string.Empty, (MessageType)type, fileUrl)));

        public Task<ChatReadReceiptApiDto> MarkAsRead(int conversationId, int? lastReadMessageId = null) =>
            Execute(() => _chat.MarkAsReadAsync(conversationId, GetCurrentUserId(), lastReadMessageId));

        public Task SendTyping(int conversationId, bool isTyping) => Execute(async () =>
        {
            var userId = GetCurrentUserId();
            await RequireMember(conversationId, userId);
            var typing = _connections.SetTyping(userId, Context.ConnectionId, conversationId, isTyping);
            await _chat.PublishTypingAsync(conversationId, userId, typing);
        });

        public Task SetActiveConversation(int conversationId, bool isActive) => Execute(async () =>
        {
            var userId = GetCurrentUserId();
            await RequireMember(conversationId, userId);
            _connections.SetConversationActive(userId, Context.ConnectionId, conversationId, isActive);
        });

        public Task<ChatMessageApiDto> EditMessage(int messageId, string content) => Execute(async () =>
            ChatApiMapper.MapMessage(await _chat.EditMessageAsync(messageId, GetCurrentUserId(), content)));
        public Task<ChatMessageApiDto> DeleteMessage(int messageId) => Execute(async () =>
            ChatApiMapper.MapMessage(await _chat.DeleteMessageAsync(messageId, GetCurrentUserId())));
        public Task<ConversationSummaryApiDto> SetMute(int conversationId, bool isMuted) =>
            Execute(() => _chat.SetMuteAsync(conversationId, GetCurrentUserId(), isMuted));
        public Task<ConversationSummaryApiDto> RenameGroup(int conversationId, string title) =>
            Execute(() => _chat.RenameGroupAsync(conversationId, GetCurrentUserId(), title));
        public Task<ConversationSummaryApiDto> AddMembers(int conversationId, int[] memberIds) =>
            Execute(() => _chat.AddMembersAsync(conversationId, GetCurrentUserId(), memberIds));
        public Task<bool> RemoveMember(int conversationId, int userId) =>
            Execute(() => _chat.RemoveMemberAsync(conversationId, GetCurrentUserId(), userId));
        public Task<ConversationSummaryApiDto> TransferOwnership(int conversationId, int newOwnerUserId) =>
            Execute(() => _chat.TransferOwnershipAsync(conversationId, GetCurrentUserId(), newOwnerUserId));

        private async Task RequireMember(int conversationId, int userId)
        {
            if (!await _chat.IsActiveMemberAsync(conversationId, userId))
                throw new HubException("You are not an active member of this conversation.");
        }

        private bool TryGetCurrentUserId(out int userId) =>
            int.TryParse(Context.User?.FindFirstValue(ClaimTypes.NameIdentifier), out userId) && userId > 0;

        private int GetCurrentUserId() => TryGetCurrentUserId(out var userId) ? userId : throw new HubException("Unauthorized user.");

        private static async Task Execute(Func<Task> action)
        {
            try { await action(); }
            catch (ChatOperationException ex) { throw new HubException(ex.Message); }
        }

        private static async Task<T> Execute<T>(Func<Task<T>> action)
        {
            try { return await action(); }
            catch (ChatOperationException ex) { throw new HubException(ex.Message); }
        }
    }
}
