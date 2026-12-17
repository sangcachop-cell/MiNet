using System.Data;
using Microsoft.AspNetCore.SignalR;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Storage;
using Microsoft.Extensions.Logging;
using MiNet.Data.Dtos.Api;
using MiNet.Data.Helpers.Constants;
using MiNet.Data.Hubs;
using MiNet.Data.Models;

namespace MiNet.Data.Services
{
    public class ChatService : IChatService
    {
        private const int MaxGroupMembers = 100;
        private readonly AppDbContext _context;
        private readonly IHubContext<ChatHub> _hub;
        private readonly IChatConnectionTracker _connections;
        private readonly IChatPushQueue _pushQueue;
        private readonly ILogger<ChatService> _logger;

        public ChatService(AppDbContext context, IHubContext<ChatHub> hub, IChatConnectionTracker connections,
            IChatPushQueue pushQueue, ILogger<ChatService> logger)
        {
            _context = context;
            _hub = hub;
            _connections = connections;
            _pushQueue = pushQueue;
            _logger = logger;
        }

        private IQueryable<Conversation> ConversationsWithDetails() => _context.Conversations.AsNoTracking().AsSplitQuery()
            .Include(c => c.Members).ThenInclude(m => m.User)
            .Include(c => c.Messages.OrderByDescending(m => m.Id).Take(1)).ThenInclude(m => m.Sender);

        private static IOrderedQueryable<Conversation> OrderConversations(IQueryable<Conversation> query) =>
            query.OrderByDescending(c => c.UpdatedAt ?? c.Messages.OrderByDescending(m => m.Id)
                .Select(m => (DateTime?)m.DateSent).FirstOrDefault() ?? c.DateCreated).ThenByDescending(c => c.Id);

        public async Task<List<Conversation>> GetUserConversationsAsync(int userId)
        {
            await RequireActiveUserAsync(userId);
            return await OrderConversations(ConversationsWithDetails().Where(c => c.Members.Any(m => m.UserId == userId))).ToListAsync();
        }

        public async Task<Conversation?> GetConversationByIdAsync(int conversationId, int userId)
        {
            if (!await IsActiveMemberAsync(conversationId, userId)) return null;
            return await ConversationsWithDetails().FirstOrDefaultAsync(c => c.Id == conversationId);
        }

        public async Task<List<ConversationSummaryApiDto>> GetConversationSummariesAsync(int userId)
        {
            var conversations = await GetUserConversationsAsync(userId);
            var counts = await UnreadCountsAsync(new[] { userId });
            var total = counts.Values.Sum();
            return conversations.Select(c => ChatApiMapper.MapConversation(c, userId, counts.GetValueOrDefault((userId, c.Id)), total, _connections)).ToList();
        }

        public async Task<ChatConversationsPageApiDto> GetConversationPageAsync(int userId, int skip = 0, int take = 30, string? search = null)
        {
            await RequireActiveUserAsync(userId);
            skip = Math.Max(0, skip);
            take = take < 1 ? 30 : Math.Min(take, 100);
            var query = ConversationsWithDetails().Where(c => c.Members.Any(m => m.UserId == userId));
            search = NormalizeSearch(search);
            if (search != null)
            {
                var lowerSearch = search.ToLower();
                query = query.Where(c => (c.Title != null && c.Title.ToLower().Contains(lowerSearch)) ||
                    c.Members.Any(m => !m.User.IsDeleted && (m.User.Name.ToLower().Contains(lowerSearch) || (m.User.UserName != null && !m.User.UserName.Contains("@") && m.User.UserName != m.User.Email && m.User.UserName.ToLower().Contains(lowerSearch)))));
            }
            var totalCount = await query.CountAsync();
            var conversations = await OrderConversations(query).Skip(skip).Take(take).ToListAsync();
            var counts = await UnreadCountsAsync(new[] { userId });
            var totalUnread = counts.Values.Sum();
            return new ChatConversationsPageApiDto
            {
                Items = conversations.Select(c => ChatApiMapper.MapConversation(c, userId, counts.GetValueOrDefault((userId, c.Id)), totalUnread, _connections)).ToList(),
                Skip = skip, Take = take, TotalCount = totalCount,
                HasMore = (long)skip + conversations.Count < totalCount, TotalUnreadCount = totalUnread
            };
        }

        public async Task<ConversationSummaryApiDto?> GetConversationSummaryAsync(int conversationId, int userId)
        {
            await RequireMemberAsync(conversationId, userId);
            var conversation = await ConversationsWithDetails().FirstOrDefaultAsync(c => c.Id == conversationId);
            if (conversation == null) return null;
            var counts = await UnreadCountsAsync(new[] { userId });
            return ChatApiMapper.MapConversation(conversation, userId, counts.GetValueOrDefault((userId, conversationId)), counts.Values.Sum(), _connections);
        }

        public async Task<Conversation> CreateConversationAsync(List<int> memberUserIds, string? title = null, int? creatorUserId = null)
        {
            if (memberUserIds == null || memberUserIds.Count == 0) throw Error(400, "Valid group members are required.");
            var ids = memberUserIds.Distinct().ToList();
            var creator = creatorUserId ?? ids[0];
            if (!ids.Contains(creator)) ids.Insert(0, creator);
            title = title?.Trim();
            var isGroup = !string.IsNullOrEmpty(title) || ids.Count > 2;
            if (ids.Count < 2 || ids.Count > MaxGroupMembers) throw Error(400, "A conversation requires 2 to 100 distinct members.");
            if (isGroup) title = ValidateTitle(title);
            if (!isGroup) return (await GetOrCreatePrivateConversationAsync(creator, ids.First(id => id != creator))).Conversation;

            Conversation conversation;
            await using (var transaction = await _context.Database.BeginTransactionAsync(IsolationLevel.ReadCommitted))
            {
                await RequireActiveUserAsync(creator);
                await ValidateInviteesAsync(creator, ids);
                var now = DateTime.Now;
                conversation = new Conversation
                {
                    Title = title, IsGroup = true, DateCreated = now, UpdatedAt = now,
                    Members = ids.Select(id => new ConversationMember
                    {
                        UserId = id, JoinedDate = now, Role = id == creator ? "Owner" : "Member"
                    }).ToList()
                };
                _context.Conversations.Add(conversation);
                await _context.SaveChangesAsync();
                await transaction.CommitAsync();
            }
            await PublishConversationSafelyAsync(conversation.Id);
            return await GetConversationByIdAsync(conversation.Id, creator) ?? throw Error(403, "This conversation is no longer available.");
        }

        public async Task<Conversation?> GetPrivateConversationAsync(int user1Id, int user2Id)
        {
            await RequireActiveUserAsync(user1Id);
            return await ConversationsWithDetails().Where(c => !c.IsGroup && c.Members.Any(m => m.UserId == user1Id)
                && c.Members.Any(m => m.UserId == user2Id)).OrderBy(c => c.Id).FirstOrDefaultAsync();
        }

        public async Task<(Conversation Conversation, bool Created)> GetOrCreatePrivateConversationAsync(int user1Id, int user2Id)
        {
            if (user1Id <= 0 || user2Id <= 0 || user1Id == user2Id) throw Error(400, "Two distinct valid user IDs are required.");
            var resource = $"minet:dm:{Math.Min(user1Id, user2Id)}:{Math.Max(user1Id, user2Id)}";
            Conversation conversation;
            var created = false;
            await using (var transaction = await _context.Database.BeginTransactionAsync(IsolationLevel.ReadCommitted))
            {
                await LockAsync(resource);
                await RequireActiveUserAsync(user1Id);
                await ValidateInviteesAsync(user1Id, new[] { user1Id, user2Id });
                conversation = (await ConversationsWithDetails().Where(c => !c.IsGroup && c.Members.Any(m => m.UserId == user1Id)
                    && c.Members.Any(m => m.UserId == user2Id)).OrderBy(c => c.Id).FirstOrDefaultAsync())!;
                if (conversation == null)
                {
                    var now = DateTime.Now;
                    conversation = new Conversation
                    {
                        IsGroup = false, DateCreated = now, UpdatedAt = now,
                        Members = new List<ConversationMember>
                        {
                            new() { UserId = user1Id, JoinedDate = now },
                            new() { UserId = user2Id, JoinedDate = now }
                        }
                    };
                    _context.Conversations.Add(conversation);
                    await _context.SaveChangesAsync();
                    created = true;
                }
                await transaction.CommitAsync();
            }
            if (created) await PublishConversationSafelyAsync(conversation.Id);
            return ((await GetConversationByIdAsync(conversation.Id, user1Id))!, created);
        }

        public async Task<Message> SaveMessageAsync(int conversationId, int senderId, string content, MessageType type, string? fileUrl = null)
        {
            var input = ChatMessageInput.Validate(content, fileUrl, type);
            Message message;
            await using (var transaction = await BeginConversationWriteAsync(conversationId))
            {
                await RequireMemberAsync(conversationId, senderId);
                message = new Message
                {
                    ConversationId = conversationId, SenderId = senderId, Content = input.Content,
                    Type = type, FileUrl = input.FileUrl, DateSent = DateTime.Now
                };
                _context.Messages.Add(message);
                await TouchConversationAsync(conversationId);
                await _context.SaveChangesAsync();
                await transaction.CommitAsync();
            }
            message = await LoadMessageAsync(message.Id);
            await PublishMessageSafelyAsync(message, "ReceiveMessage");
            await EnqueuePushSafelyAsync(message);
            return message;
        }

        public async Task<List<Message>> GetMessageHistoryAsync(int conversationId, int skip = 0, int take = 50)
        {
            skip = Math.Max(0, skip);
            take = take < 1 ? 50 : Math.Min(take, 100);
            var page = await _context.Messages.AsNoTracking().Include(m => m.Sender).Where(m => m.ConversationId == conversationId)
                .OrderByDescending(m => m.Id).Skip(skip).Take(take).ToListAsync();
            return page.OrderBy(m => m.Id).ToList();
        }

        public async Task<ChatMessagesPageApiDto> GetMessagesPageAsync(int conversationId, int userId, int skip = 0, int take = 50,
            int? beforeId = null, int? afterId = null, string? search = null, int? throughId = null)
        {
            await RequireMemberAsync(conversationId, userId);
            if (beforeId.HasValue && afterId.HasValue) throw Error(400, "Use beforeId or afterId, not both.");
            if (beforeId is <= 0 || afterId is < 0 || throughId is < 0) throw Error(400, "Message cursors must be valid IDs.");
            skip = Math.Max(0, skip);
            take = take < 1 ? 50 : Math.Min(take, 100);
            var query = _context.Messages.AsNoTracking().Include(m => m.Sender).Where(m => m.ConversationId == conversationId);
            var latest = await query.MaxAsync(m => (int?)m.Id) ?? 0;
            search = NormalizeSearch(search);
            if (search != null)
            {
                var lowerSearch = search.ToLower();
                query = query.Where(m => !m.IsDeleted && m.Content.ToLower().Contains(lowerSearch));
            }
            var totalCount = await query.CountAsync();
            if (beforeId.HasValue) query = query.Where(m => m.Id < beforeId.Value);
            if (afterId.HasValue) query = query.Where(m => m.Id > afterId.Value);
            if (throughId.HasValue) query = query.Where(m => m.Id <= throughId.Value);
            var anchored = beforeId.HasValue || afterId.HasValue;
            var ordered = afterId.HasValue ? query.OrderBy(m => m.Id) : query.OrderByDescending(m => m.Id);
            var rows = await ordered.Skip(anchored ? 0 : skip).Take(take + 1).ToListAsync();
            var hasMore = rows.Count > take;
            var page = rows.Take(take).OrderBy(m => m.Id).ToList();
            return new ChatMessagesPageApiDto
            {
                Items = page.Select(ChatApiMapper.MapMessage).ToList(), Skip = anchored ? 0 : skip, Take = take,
                TotalCount = totalCount, HasMore = hasMore, LatestMessageId = latest,
                NextBeforeId = page.Count > 0 ? page[0].Id : beforeId,
                NextAfterId = page.Count > 0 ? page[^1].Id : afterId
            };
        }

        public async Task<ChatReadReceiptApiDto> MarkAsReadAsync(int conversationId, int userId, int? lastReadMessageId = null)
        {
            ChatReadReceiptApiDto receipt;
            await using (var transaction = await BeginConversationWriteAsync(conversationId))
            {
                await RequireMemberAsync(conversationId, userId);
                var target = lastReadMessageId ?? await _context.Messages.Where(m => m.ConversationId == conversationId).MaxAsync(m => (int?)m.Id);
                if (target.HasValue && !await _context.Messages.AnyAsync(m => m.Id == target.Value && m.ConversationId == conversationId))
                    throw Error(400, "The read cursor must belong to this conversation.");
                if (target.HasValue)
                {
                    var now = DateTime.Now;
                    await _context.ConversationMembers.Where(m => m.ConversationId == conversationId && m.UserId == userId
                        && (m.LastReadMessageId == null || m.LastReadMessageId < target.Value))
                        .ExecuteUpdateAsync(s => s.SetProperty(m => m.LastReadMessageId, target)
                            .SetProperty(m => m.LastReadAt, m => m.LastReadAt == null || m.LastReadAt < now ? (DateTime?)now : m.LastReadAt));
                }
                var member = await _context.ConversationMembers.AsNoTracking().SingleAsync(m => m.ConversationId == conversationId && m.UserId == userId);
                receipt = new ChatReadReceiptApiDto
                {
                    ConversationId = conversationId, UserId = userId, LastReadMessageId = member.LastReadMessageId,
                    LastReadAt = member.LastReadAt.HasValue ? ChatApiMapper.LocalTime(member.LastReadAt.Value) : null
                };
                await transaction.CommitAsync();
            }
            await SafelyAsync(async () =>
            {
                await SendToActiveRoomAsync(conversationId, "MessagesRead", receipt);
                // The reader's other devices may be outside this room.
                await _hub.Clients.User(userId.ToString()).SendAsync("MessagesRead", receipt);
                await PublishConversationAsync(conversationId);
            });
            return receipt;
        }

        public async Task<ConversationSummaryApiDto> SetMuteAsync(int conversationId, int userId, bool isMuted)
        {
            await using (var transaction = await BeginConversationWriteAsync(conversationId))
            {
                await RequireMemberAsync(conversationId, userId);
                await _context.ConversationMembers.Where(m => m.ConversationId == conversationId && m.UserId == userId)
                    .ExecuteUpdateAsync(setters => setters.SetProperty(m => m.IsMuted, isMuted));
                await transaction.CommitAsync();
            }
            await PublishConversationSafelyAsync(conversationId);
            return (await GetConversationSummaryAsync(conversationId, userId))!;
        }

        public Task<Message> EditMessageAsync(int messageId, int userId, string content) => ChangeMessageAsync(messageId, userId, content, false);
        public Task<Message> DeleteMessageAsync(int messageId, int userId) => ChangeMessageAsync(messageId, userId, null, true);

        private async Task<Message> ChangeMessageAsync(int messageId, int userId, string? content, bool delete)
        {
            var conversationId = await _context.Messages.Where(m => m.Id == messageId).Select(m => (int?)m.ConversationId).FirstOrDefaultAsync();
            if (!conversationId.HasValue) throw Error(404, "Message was not found.");
            Message message;
            await using (var transaction = await BeginConversationWriteAsync(conversationId.Value))
            {
                await RequireMemberAsync(conversationId.Value, userId);
                message = await _context.Messages.SingleAsync(m => m.Id == messageId);
                if (message.SenderId != userId || message.Type is MessageType.System or MessageType.CallLog) throw Error(403, "Only the message author can change this message.");
                if (!delete && message.IsDeleted) throw Error(409, "A deleted message cannot be edited.");
                if (!delete && message.Type != MessageType.Text) throw Error(400, "Only text messages can be edited.");
                var trimmed = content?.Trim() ?? string.Empty;
                if (!delete && (trimmed.Length == 0 || trimmed.Length > 4000)) throw Error(400, "Message content must contain 1 to 4,000 characters.");
                if (delete && !message.IsDeleted)
                {
                    message.IsDeleted = true;
                    message.Content = string.Empty;
                    message.FileUrl = null;
                }
                else if (!delete && message.Content != trimmed)
                {
                    message.Content = trimmed;
                    message.DateEdited = DateTime.Now;
                }
                await _context.SaveChangesAsync();
                await transaction.CommitAsync();
            }
            message = await LoadMessageAsync(messageId);
            await PublishMessageSafelyAsync(message, delete ? "MessageDeleted" : "MessageUpdated");
            return message;
        }

        public async Task<ConversationSummaryApiDto> RenameGroupAsync(int conversationId, int userId, string title)
        {
            title = ValidateTitle(title);
            Message? system = null;
            await using (var transaction = await BeginConversationWriteAsync(conversationId))
            {
                var group = await RequireGroupOwnerAsync(conversationId, userId);
                if (group.Title != title)
                {
                    group.Title = title;
                    group.UpdatedAt = DateTime.Now;
                    system = AddSystemMessage(conversationId, $"The group was renamed to {title}.");
                }
                await _context.SaveChangesAsync();
                await transaction.CommitAsync();
            }
            if (system != null) await PublishMessageSafelyAsync(system, "ReceiveMessage");
            else await PublishConversationSafelyAsync(conversationId);
            return (await GetConversationSummaryAsync(conversationId, userId))!;
        }

        public async Task<ConversationSummaryApiDto> AddMembersAsync(int conversationId, int userId, IEnumerable<int> memberUserIds)
        {
            if (memberUserIds == null) throw Error(400, "Valid member IDs are required.");
            var ids = memberUserIds.Distinct().ToList();
            if (ids.Count == 0 || ids.Count > MaxGroupMembers || ids.Any(id => id <= 0)) throw Error(400, "Valid member IDs are required.");
            Message? system = null;
            await using (var transaction = await BeginConversationWriteAsync(conversationId))
            {
                var group = await RequireGroupOwnerAsync(conversationId, userId);
                await ValidateInviteesAsync(userId, ids);
                var existing = group.Members.Select(m => m.UserId).ToHashSet();
                var added = ids.Where(id => !existing.Contains(id)).ToList();
                if (existing.Count + added.Count > MaxGroupMembers) throw Error(400, "A group cannot exceed 100 members.");
                var latestId = await _context.Messages.Where(m => m.ConversationId == conversationId).MaxAsync(m => (int?)m.Id);
                var now = DateTime.Now;
                foreach (var id in added)
                    group.Members.Add(new ConversationMember
                    {
                        UserId = id, JoinedDate = now, Role = "Member", LastReadMessageId = latestId, LastReadAt = latestId.HasValue ? now : null
                    });
                if (added.Count > 0)
                {
                    var names = await _context.Users.Where(u => added.Contains(u.Id)).OrderBy(u => u.Id).Select(u => u.Name).ToListAsync();
                    system = AddSystemMessage(conversationId, $"{string.Join(", ", names)} joined the group.");
                    group.UpdatedAt = now;
                }
                await _context.SaveChangesAsync();
                await transaction.CommitAsync();
            }
            if (system != null) await PublishMessageSafelyAsync(system, "ReceiveMessage");
            else await PublishConversationSafelyAsync(conversationId);
            return (await GetConversationSummaryAsync(conversationId, userId))!;
        }

        public async Task<bool> RemoveMemberAsync(int conversationId, int userId, int memberUserId)
        {
            if (memberUserId == userId) throw Error(400, "Use leave to leave this group.");
            Message system;
            await using (var transaction = await BeginConversationWriteAsync(conversationId))
            {
                var group = await RequireGroupOwnerAsync(conversationId, userId);
                var member = group.Members.FirstOrDefault(m => m.UserId == memberUserId);
                if (member == null) throw Error(404, "The user is not a member of this group.");
                if (member.Role == "Owner") throw Error(403, "The group owner cannot be removed.");
                _context.ConversationMembers.Remove(member);
                group.UpdatedAt = DateTime.Now;
                system = AddSystemMessage(conversationId, $"{(member.User.IsDeleted ? "User unavailable" : member.User.Name)} was removed from the group.");
                await _context.SaveChangesAsync();
                await transaction.CommitAsync();
            }
            await EvictMemberSafelyAsync(conversationId, memberUserId);
            await PublishMessageSafelyAsync(system, "ReceiveMessage");
            return true;
        }

        public async Task<bool> LeaveConversationAsync(int userId, int conversationId)
        {
            Message? system = null;
            var deleted = false;
            await using (var transaction = await BeginConversationWriteAsync(conversationId))
            {
                await RequireMemberAsync(conversationId, userId);
                var group = await _context.Conversations.Include(c => c.Members).ThenInclude(m => m.User).SingleAsync(c => c.Id == conversationId);
                if (!group.IsGroup)
                    throw Error(400, "Cannot leave a direct message conversation.");
                var member = group.Members.Single(m => m.UserId == userId);
                group.Members.Remove(member);
                _context.ConversationMembers.Remove(member);
                if (group.Members.Count == 0)
                {
                    await _context.Messages
                        .Where(m => m.ConversationId == conversationId && m.CallSessionId != null)
                        .ExecuteUpdateAsync(s => s.SetProperty(m => m.CallSessionId, (int?)null));
                    _context.Conversations.Remove(group);
                    deleted = true;
                }
                else if (group.IsGroup)
                {
                    NormalizeOwner(group);
                    group.UpdatedAt = DateTime.Now;
                    system = AddSystemMessage(conversationId, $"{member.User.Name} left the group.");
                }
                await _context.SaveChangesAsync();
                await transaction.CommitAsync();
            }
            await EvictMemberSafelyAsync(conversationId, userId);
            if (system != null) await PublishMessageSafelyAsync(system, "ReceiveMessage");
            else if (!deleted) await PublishConversationSafelyAsync(conversationId);
            return true;
        }

        public async Task<ConversationSummaryApiDto> TransferOwnershipAsync(int conversationId, int userId, int newOwnerUserId)
        {
            Message? system = null;
            await using (var transaction = await BeginConversationWriteAsync(conversationId))
            {
                var group = await RequireGroupOwnerAsync(conversationId, userId);
                var successor = group.Members.FirstOrDefault(m => m.UserId == newOwnerUserId);
                if (successor == null || !IsActive(successor.User)) throw Error(400, "The new owner must be an active group member.");
                if (newOwnerUserId != userId)
                {
                    foreach (var member in group.Members) member.Role = member.UserId == newOwnerUserId ? "Owner" : "Member";
                    group.UpdatedAt = DateTime.Now;
                    system = AddSystemMessage(conversationId, $"{successor.User.Name} is now the group owner.");
                }
                await _context.SaveChangesAsync();
                await transaction.CommitAsync();
            }
            if (system != null) await PublishMessageSafelyAsync(system, "ReceiveMessage");
            else await PublishConversationSafelyAsync(conversationId);
            return (await GetConversationSummaryAsync(conversationId, userId))!;
        }

        public Task<bool> ConversationExistsAsync(int conversationId) => _context.Conversations.AsNoTracking().AnyAsync(c => c.Id == conversationId);
        public Task<bool> IsMemberAsync(int conversationId, int userId) => _context.ConversationMembers.AsNoTracking()
            .AnyAsync(m => m.ConversationId == conversationId && m.UserId == userId);

        public Task<bool> IsActiveMemberAsync(int conversationId, int userId)
        {
            var now = DateTimeOffset.Now;
            return _context.ConversationMembers.AsNoTracking().AnyAsync(m => m.ConversationId == conversationId && m.UserId == userId
                && !m.User.IsDeleted && (m.User.LockoutEnd == null || m.User.LockoutEnd <= now));
        }

        public Task<bool> IsActiveUserAsync(int userId)
        {
            var now = DateTimeOffset.Now;
            return _context.Users.AsNoTracking().AnyAsync(u => u.Id == userId && !u.IsDeleted && (u.LockoutEnd == null || u.LockoutEnd <= now));
        }

        public Task<List<int>> GetExistingActiveUserIdsAsync(IEnumerable<int> userIds)
        {
            var ids = userIds.Distinct().Where(id => id > 0).ToList();
            var now = DateTimeOffset.Now;
            return _context.Users.AsNoTracking().Where(u => ids.Contains(u.Id) && !u.IsDeleted && (u.LockoutEnd == null || u.LockoutEnd <= now))
                .Select(u => u.Id).ToListAsync();
        }

        public Task<int> GetMessageCountAsync(int conversationId) => _context.Messages.AsNoTracking().CountAsync(m => m.ConversationId == conversationId);

        public Task RefreshAccountChatStateAsync(int userId) => SafelyAsync(async () =>
        {
            var rooms = await _context.ConversationMembers.AsNoTracking().Where(m => m.UserId == userId)
                .Select(m => m.ConversationId).Distinct().ToListAsync();
            var active = await IsActiveUserAsync(userId);
            if (!active)
            {
                foreach (var room in rooms) await EvictMemberSafelyAsync(room, userId);
                foreach (var connection in _connections.GetConnections(userId))
                    _connections.RemoveConnection(userId, connection);
            }
            foreach (var room in rooms) await PublishConversationAsync(room);
            await PublishPresenceAsync(userId, active && _connections.IsOnline(userId));
        });

        public async Task PublishPresenceAsync(int userId, bool isOnline)
        {
            await SafelyAsync(async () =>
            {
                if (isOnline && !await IsActiveUserAsync(userId)) return;
                var peerIds = await _context.ConversationMembers.AsNoTracking().Where(m => m.UserId != userId &&
                    m.Conversation.Members.Any(peer => peer.UserId == userId)).Select(m => m.UserId).ToListAsync();
                var friendIds = await _context.Friendships.AsNoTracking().Where(f => f.SenderId == userId || f.ReceiverId == userId)
                    .Select(f => f.SenderId == userId ? f.ReceiverId : f.SenderId).ToListAsync();
                var active = await GetExistingActiveUserIdsAsync(peerIds.Concat(friendIds));
                await _hub.Clients.Users(active.Select(id => id.ToString()).ToList()).SendAsync("UserPresenceChanged", new { userId, isOnline });
            });
        }

        public async Task PublishTypingAsync(int conversationId, int userId, bool isTyping)
        {
            await RequireMemberAsync(conversationId, userId);
            var name = await _context.Users.Where(u => u.Id == userId).Select(u => u.Name).SingleAsync();
            await SendToActiveRoomAsync(conversationId, "UserTyping", new
            {
                conversationId, userId, userName = name, isTyping,
                expiresAt = ChatApiMapper.LocalTime(DateTime.Now.AddSeconds(isTyping ? 6 : 0))
            });
        }

        public async Task<bool> CanDeliverPushAsync(int conversationId, int messageId, int recipientId)
        {
            if (_connections.HasActiveConversation(recipientId, conversationId)) return false;
            var now = DateTimeOffset.Now;
            return await _context.ConversationMembers.AsNoTracking().AnyAsync(m => m.ConversationId == conversationId && m.UserId == recipientId
                && !m.IsMuted && !m.User.IsDeleted && (m.User.LockoutEnd == null || m.User.LockoutEnd <= now)
                && (m.LastReadMessageId == null || m.LastReadMessageId < messageId)
                && m.Conversation.Messages.Any(msg => msg.Id == messageId && !msg.IsDeleted && msg.Type != MessageType.System && msg.SenderId != recipientId
                    && msg.Sender != null && !msg.Sender.IsDeleted && (msg.Sender.LockoutEnd == null || msg.Sender.LockoutEnd <= now)));
        }

        private async Task RequireActiveUserAsync(int userId)
        {
            if (!await IsActiveUserAsync(userId)) throw Error(403, "This account is no longer active.");
        }

        private async Task RequireMemberAsync(int conversationId, int userId)
        {
            await RequireActiveUserAsync(userId);
            if (!await IsActiveMemberAsync(conversationId, userId))
            {
                if (!await ConversationExistsAsync(conversationId)) throw Error(404, "Conversation was not found.");
                throw Error(403, "You are not an active member of this conversation.");
            }
        }

        private async Task ValidateInviteesAsync(int actorId, IEnumerable<int> ids)
        {
            var targets = ids.Distinct().ToList();
            if (targets.Any(id => id <= 0) || (await GetExistingActiveUserIdsAsync(targets)).Count != targets.Count)
                throw Error(404, "One or more users are unavailable.");
            var adminRoleId = await _context.Roles.Where(r => r.Name == AppRoles.Admin).Select(r => (int?)r.Id).FirstOrDefaultAsync();
            if (adminRoleId.HasValue && !await _context.UserRoles.AnyAsync(r => r.UserId == actorId && r.RoleId == adminRoleId.Value)
                && await _context.UserRoles.AnyAsync(r => targets.Contains(r.UserId) && r.RoleId == adminRoleId.Value))
                throw Error(403, "Regular users cannot invite an administrator.");
        }

        private async Task<Conversation> RequireGroupOwnerAsync(int conversationId, int userId)
        {
            await RequireMemberAsync(conversationId, userId);
            var group = await _context.Conversations.Include(c => c.Members).ThenInclude(m => m.User).SingleAsync(c => c.Id == conversationId);
            if (!group.IsGroup) throw Error(400, "This action requires a group conversation.");
            NormalizeOwner(group);
            if (group.Members.Single(m => m.UserId == userId).Role != "Owner") throw Error(403, "Only the group owner can manage this group.");
            return group;
        }

        private static bool IsActive(User user) => !user.IsDeleted && (user.LockoutEnd == null || user.LockoutEnd <= DateTimeOffset.Now);

        internal static ConversationMember? GetEffectiveOwner(Conversation group)
        {
            var ordered = group.Members.Where(m => m.User != null && IsActive(m.User))
                .OrderBy(m => m.JoinedDate).ThenBy(m => m.Id).ToList();
            return ordered.FirstOrDefault(m => m.Role == "Owner") ?? ordered.FirstOrDefault()
                ?? group.Members.OrderBy(m => m.JoinedDate).ThenBy(m => m.Id).FirstOrDefault();
        }

        private static void NormalizeOwner(Conversation group)
        {
            var owner = GetEffectiveOwner(group);
            foreach (var member in group.Members) member.Role = member == owner ? "Owner" : "Member";
        }

        private async Task<IDbContextTransaction> BeginConversationWriteAsync(int conversationId)
        {
            var transaction = await _context.Database.BeginTransactionAsync(IsolationLevel.ReadCommitted);
            try
            {
                await LockAsync($"minet:conversation:{conversationId}");
                return transaction;
            }
            catch
            {
                await transaction.DisposeAsync();
                throw;
            }
        }

        private Task LockAsync(string resource) => ParityQueries.LockAsync(_context, resource, timeoutSeconds: 5);

        private Task<int> TouchConversationAsync(int conversationId)
        {
            var now = DateTime.Now;
            return _context.Conversations.Where(c => c.Id == conversationId).ExecuteUpdateAsync(s => s.SetProperty(c => c.UpdatedAt, (DateTime?)now));
        }

        private Message AddSystemMessage(int conversationId, string content)
        {
            var message = new Message { ConversationId = conversationId, Type = MessageType.System, Content = content, DateSent = DateTime.Now };
            _context.Messages.Add(message);
            return message;
        }

        private Task<Message> LoadMessageAsync(int id) => _context.Messages.AsNoTracking().Include(m => m.Sender).SingleAsync(m => m.Id == id);

        private async Task<Dictionary<(int UserId, int ConversationId), int>> UnreadCountsAsync(IEnumerable<int> userIds)
        {
            var ids = userIds.Distinct().ToList();
            var rows = await _context.ConversationMembers.AsNoTracking().Where(m => ids.Contains(m.UserId)).Select(m => new
            {
                m.UserId, m.ConversationId,
                Count = m.Conversation.Messages.Count(msg => !msg.IsDeleted && msg.Type != MessageType.System && msg.SenderId != m.UserId
                    && msg.Id > (m.LastReadMessageId ?? 0))
            }).ToListAsync();
            return rows.ToDictionary(r => (r.UserId, r.ConversationId), r => r.Count);
        }

        private async Task<List<int>> ActiveMemberIdsAsync(int conversationId)
        {
            var now = DateTimeOffset.Now;
            return await _context.ConversationMembers.AsNoTracking().Where(m => m.ConversationId == conversationId && !m.User.IsDeleted
                && (m.User.LockoutEnd == null || m.User.LockoutEnd <= now)).Select(m => m.UserId).ToListAsync();
        }

        private async Task SendToActiveRoomAsync(int conversationId, string eventName, object payload)
        {
            var ids = await ActiveMemberIdsAsync(conversationId);
            var recipients = _connections.GetConversationConnections(conversationId, ids).ToList();
            if (recipients.Count > 0) await _hub.Clients.Clients(recipients).SendAsync(eventName, payload);
        }

        private async Task PublishConversationAsync(int conversationId)
        {
            var conversation = await ConversationsWithDetails().FirstOrDefaultAsync(c => c.Id == conversationId);
            if (conversation == null) return;
            var recipients = await ActiveMemberIdsAsync(conversationId);
            var counts = await UnreadCountsAsync(recipients);
            var totals = counts.GroupBy(c => c.Key.UserId).ToDictionary(g => g.Key, g => g.Sum(c => c.Value));
            foreach (var id in recipients)
            {
                var dto = ChatApiMapper.MapConversation(conversation, id, counts.GetValueOrDefault((id, conversationId)), totals.GetValueOrDefault(id), _connections);
                await _hub.Clients.User(id.ToString()).SendAsync("ConversationUpdated", dto);
            }
        }

        public async Task PublishCallLogAsync(int callId)
        {
            var message = await _context.Messages.AsNoTracking().Include(m => m.Sender)
                .SingleOrDefaultAsync(m => m.CallSessionId == callId && m.Type == MessageType.CallLog);
            if (message != null) await PublishMessageSafelyAsync(message, "ReceiveMessage");
        }

        private Task PublishConversationSafelyAsync(int conversationId) => SafelyAsync(() => PublishConversationAsync(conversationId));
        private Task PublishMessageSafelyAsync(Message message, string eventName) => SafelyAsync(async () =>
        {
            await SendToActiveRoomAsync(message.ConversationId, eventName, ChatApiMapper.MapMessage(message));
            await PublishConversationAsync(message.ConversationId);
        });

        private Task EvictMemberSafelyAsync(int conversationId, int userId) => SafelyAsync(async () =>
        {
            _connections.RemoveUserFromConversation(userId, conversationId);
            foreach (var connectionId in _connections.GetConnections(userId))
                await _hub.Groups.RemoveFromGroupAsync(connectionId, $"Conversation_{conversationId}");
            if (await IsActiveUserAsync(userId))
            {
                var counts = await UnreadCountsAsync(new[] { userId });
                await _hub.Clients.User(userId.ToString()).SendAsync("ConversationRemoved", new { conversationId, totalUnreadCount = counts.Values.Sum() });
            }
        });

        private Task EnqueuePushSafelyAsync(Message message) => SafelyAsync(async () =>
        {
            var now = DateTimeOffset.Now;
            var recipients = await _context.ConversationMembers.AsNoTracking().Where(m => m.ConversationId == message.ConversationId
                && m.UserId != message.SenderId && !m.IsMuted && !m.User.IsDeleted && (m.User.LockoutEnd == null || m.User.LockoutEnd <= now)
                && (m.LastReadMessageId == null || m.LastReadMessageId < message.Id)).Select(m => m.UserId).ToListAsync();
            var title = message.Sender?.Name ?? "New message";
            var body = message.Type == MessageType.Image ? "Sent an image" : message.Type == MessageType.File ? "Sent an attachment" : message.Content;
            if (body.Length > 160) body = body[..160] + "…";
            foreach (var id in recipients)
            {
                if (!_connections.HasActiveConversation(id, message.ConversationId) &&
                    !_pushQueue.TryEnqueue(new ChatPushWorkItem(message.ConversationId, message.Id, id, message.SenderId ?? 0, title, body)))
                    _logger.LogWarning("Chat push queue is full; message {MessageId} for user {UserId} was not queued.", message.Id, id);
            }
        });

        private async Task SafelyAsync(Func<Task> action)
        {
            try { await action(); }
            catch (Exception ex) { _logger.LogWarning(ex, "Chat delivery failed after persistence; clients can resynchronize using message IDs."); }
        }

        private static string? NormalizeSearch(string? value)
        {
            value = value?.Trim();
            if (value?.Length > 100) throw Error(400, "Search text cannot exceed 100 characters.");
            return string.IsNullOrEmpty(value) ? null : value;
        }

        private static string ValidateTitle(string? value)
        {
            value = value?.Trim();
            if (string.IsNullOrEmpty(value) || value.Length > 100) throw Error(400, "Group title must contain 1 to 100 characters.");
            return value;
        }

        private static ChatOperationException Error(int status, string message) => new(status, message);
    }
}
