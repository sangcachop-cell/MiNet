using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading.Tasks;
using Microsoft.EntityFrameworkCore;
using MiNet.Data.Models;

namespace MiNet.Data.Services
{
    public class ChatService : IChatService
    {
        private readonly AppDbContext _context;

        public ChatService(AppDbContext context)
        {
            _context = context;
        }

        public async Task<List<Conversation>> GetUserConversationsAsync(int userId)
        {
            return await _context.Conversations
                .AsNoTracking()
                .Where(c => c.Members.Any(m => m.UserId == userId))
                .Include(c => c.Members)
                    .ThenInclude(m => m.User)
                .Include(c => c.Messages
                    .OrderByDescending(m => m.DateSent)
                    .ThenByDescending(m => m.Id)
                    .Take(1))
                    .ThenInclude(m => m.Sender)
                .OrderByDescending(c => c.Messages.Any() ? c.Messages.Max(m => m.DateSent) : c.DateCreated)
                .ThenByDescending(c => c.Id)
                .ToListAsync();
        }

        public async Task<Conversation?> GetConversationByIdAsync(int conversationId, int userId)
        {
            // Verify user is a member
            var isMember = await _context.ConversationMembers
                .AsNoTracking()
                .AnyAsync(cm => cm.ConversationId == conversationId && cm.UserId == userId);

            if (!isMember) return null;

            return await _context.Conversations
                .AsNoTracking()
                .Include(c => c.Members)
                    .ThenInclude(m => m.User)
                .Include(c => c.Messages
                    .OrderByDescending(m => m.DateSent)
                    .ThenByDescending(m => m.Id)
                    .Take(1))
                    .ThenInclude(m => m.Sender)
                .FirstOrDefaultAsync(c => c.Id == conversationId);
        }

        public async Task<Conversation> CreateConversationAsync(List<int> memberUserIds, string? title = null)
        {
            var distinctMemberIds = memberUserIds.Distinct().ToList();
            var isGroup = distinctMemberIds.Count > 2 || !string.IsNullOrEmpty(title);
            var now = DateTime.Now;

            var conversation = new Conversation
            {
                Title = title,
                IsGroup = isGroup,
                DateCreated = now,
                Members = distinctMemberIds.Select(userId => new ConversationMember
                {
                    UserId = userId,
                    JoinedDate = now
                }).ToList()
            };

            await _context.Conversations.AddAsync(conversation);
            await _context.SaveChangesAsync();

            return conversation;
        }

        public async Task<Message> SaveMessageAsync(int conversationId, int senderId, string content, MessageType type, string? fileUrl = null)
        {
            var message = new Message
            {
                ConversationId = conversationId,
                SenderId = senderId,
                Content = content,
                Type = type,
                FileUrl = fileUrl,
                DateSent = DateTime.Now
            };

            await _context.Messages.AddAsync(message);
            await _context.SaveChangesAsync();
            
            // Load sender info for UI
            await _context.Entry(message).Reference(m => m.Sender).LoadAsync();

            return message;
        }

        public async Task<List<Message>> GetMessageHistoryAsync(int conversationId, int skip = 0, int take = 50)
        {
            if (skip < 0) skip = 0;
            if (take < 1) take = 50;
            if (take > 100) take = 100;

            var page = await _context.Messages
                .AsNoTracking()
                .Include(m => m.Sender)
                .Where(m => m.ConversationId == conversationId)
                .OrderByDescending(m => m.DateSent)
                .ThenByDescending(m => m.Id)
                .Skip(skip)
                .Take(take)
                .ToListAsync();

            return page
                .OrderBy(m => m.DateSent)
                .ThenBy(m => m.Id)
                .ToList();
        }

        public async Task<bool> LeaveConversationAsync(int userId, int conversationId)
        {
            var deleted = await _context.ConversationMembers
                .Where(cm => cm.ConversationId == conversationId && cm.UserId == userId)
                .ExecuteDeleteAsync();

            if (deleted == 0)
                return false;

            // Delete the conversation only when no members remain (idempotent under concurrent leaves)
            var hasRemainingMembers = await _context.ConversationMembers
                .AsNoTracking()
                .AnyAsync(cm => cm.ConversationId == conversationId);

            if (!hasRemainingMembers)
            {
                await _context.Conversations
                    .Where(c => c.Id == conversationId && !c.Members.Any())
                    .ExecuteDeleteAsync();
            }

            return true;
        }

        public async Task<Conversation?> GetPrivateConversationAsync(int user1Id, int user2Id)
        {
            // Find a non-group conversation where both users are members
            return await _context.Conversations
                .AsNoTracking()
                .Where(c => !c.IsGroup)
                .Where(c => c.Members.Any(m => m.UserId == user1Id) && c.Members.Any(m => m.UserId == user2Id))
                .OrderBy(c => c.Id)
                .FirstOrDefaultAsync();
        }

        public async Task<(Conversation Conversation, bool Created)> GetOrCreatePrivateConversationAsync(int user1Id, int user2Id)
        {
            if (user1Id <= 0 || user2Id <= 0 || user1Id == user2Id)
                throw new ArgumentException("Two distinct valid user IDs are required for a private conversation.");

            var lockResource = $"minet:dm:{Math.Min(user1Id, user2Id)}:{Math.Max(user1Id, user2Id)}";

            await using var transaction = await _context.Database.BeginTransactionAsync();

            await _context.Database.ExecuteSqlInterpolatedAsync(
                $"DECLARE @lockResult INT; EXEC @lockResult = sp_getapplock @Resource = {lockResource}, @LockMode = 'Exclusive', @LockOwner = 'Transaction', @LockTimeout = 5000; IF @lockResult < 0 THROW 50001, 'Failed to acquire private conversation lock.', 1;");

            var existing = await _context.Conversations
                .AsNoTracking()
                .Where(c => !c.IsGroup)
                .Where(c => c.Members.Any(m => m.UserId == user1Id) && c.Members.Any(m => m.UserId == user2Id))
                .OrderBy(c => c.Id)
                .Include(c => c.Members)
                    .ThenInclude(m => m.User)
                .Include(c => c.Messages
                    .OrderByDescending(m => m.DateSent)
                    .ThenByDescending(m => m.Id)
                    .Take(1))
                    .ThenInclude(m => m.Sender)
                .FirstOrDefaultAsync();

            if (existing != null)
            {
                await transaction.CommitAsync();
                return (existing, false);
            }

            var now = DateTime.Now;
            var conversation = new Conversation
            {
                Title = null,
                IsGroup = false,
                DateCreated = now,
                Members = new List<ConversationMember>
                {
                    new() { UserId = user1Id, JoinedDate = now },
                    new() { UserId = user2Id, JoinedDate = now }
                }
            };

            await _context.Conversations.AddAsync(conversation);
            await _context.SaveChangesAsync();

            var created = await _context.Conversations
                .AsNoTracking()
                .Include(c => c.Members)
                    .ThenInclude(m => m.User)
                .Include(c => c.Messages
                    .OrderByDescending(m => m.DateSent)
                    .ThenByDescending(m => m.Id)
                    .Take(1))
                    .ThenInclude(m => m.Sender)
                .FirstAsync(c => c.Id == conversation.Id);

            await transaction.CommitAsync();
            return (created, true);
        }

        public async Task<bool> ConversationExistsAsync(int conversationId)
        {
            if (conversationId <= 0) return false;

            return await _context.Conversations
                .AsNoTracking()
                .AnyAsync(c => c.Id == conversationId);
        }

        public async Task<bool> IsMemberAsync(int conversationId, int userId)
        {
            if (conversationId <= 0 || userId <= 0) return false;

            return await _context.ConversationMembers
                .AsNoTracking()
                .AnyAsync(cm => cm.ConversationId == conversationId && cm.UserId == userId);
        }

        public async Task<bool> IsActiveMemberAsync(int conversationId, int userId)
        {
            if (conversationId <= 0 || userId <= 0) return false;

            var nowUtc = DateTimeOffset.UtcNow;
            return await _context.ConversationMembers
                .AsNoTracking()
                .AnyAsync(cm =>
                    cm.ConversationId == conversationId &&
                    cm.UserId == userId &&
                    !cm.User.IsDeleted &&
                    (cm.User.LockoutEnd == null || cm.User.LockoutEnd <= nowUtc));
        }

        public async Task<List<int>> GetExistingActiveUserIdsAsync(IEnumerable<int> userIds)
        {
            var distinctIds = userIds
                .Where(id => id > 0)
                .Distinct()
                .ToList();

            if (distinctIds.Count == 0)
                return new List<int>();

            var nowUtc = DateTimeOffset.UtcNow;
            return await _context.Users
                .AsNoTracking()
                .Where(u =>
                    distinctIds.Contains(u.Id) &&
                    !u.IsDeleted &&
                    (u.LockoutEnd == null || u.LockoutEnd <= nowUtc))
                .Select(u => u.Id)
                .ToListAsync();
        }

        public async Task<int> GetMessageCountAsync(int conversationId)
        {
            if (conversationId <= 0) return 0;

            return await _context.Messages
                .AsNoTracking()
                .CountAsync(m => m.ConversationId == conversationId);
        }
    }
}
