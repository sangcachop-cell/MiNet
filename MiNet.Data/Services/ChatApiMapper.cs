using MiNet.Data.Dtos.Api;
using MiNet.Data.Helpers;
using MiNet.Data.Models;

namespace MiNet.Data.Services
{
    public static class ChatApiMapper
    {
        public static DateTime LocalTime(DateTime value) => DateTime.SpecifyKind(value, DateTimeKind.Unspecified);

        public static ChatMessageApiDto MapMessage(Message message)
        {
            var unavailable = message.Type != MessageType.System && (message.Sender?.IsDeleted ?? true);
            return new ChatMessageApiDto
            {
                Id = message.Id,
                ConversationId = message.ConversationId,
                SenderId = message.SenderId,
                SenderName = message.Type == MessageType.System ? "System" : unavailable ? "User unavailable" : message.Sender!.Name,
                SenderProfilePicture = unavailable ? null : ApiUrlHelper.NormalizeRelativePath(message.Sender?.ProfilePictureUrl),
                Content = message.IsDeleted ? string.Empty : message.Content,
                Type = (int)message.Type,
                FileUrl = message.IsDeleted ? null : ApiUrlHelper.NormalizeRelativePath(message.FileUrl),
                DateSent = LocalTime(message.DateSent),
                IsDeletedUser = unavailable,
                IsDeleted = message.IsDeleted,
                DateEdited = message.DateEdited.HasValue ? LocalTime(message.DateEdited.Value) : null
            };
        }

        public static ConversationSummaryApiDto MapConversation(
            Conversation conversation, int viewerId, int unreadCount, int totalUnreadCount,
            IChatConnectionTracker connectionTracker)
        {
            var viewer = conversation.Members.First(m => m.UserId == viewerId);
            var owner = conversation.IsGroup ? ChatService.GetEffectiveOwner(conversation) : null;
            string RoleOf(ConversationMember member) => conversation.IsGroup
                ? (member == owner ? "Owner" : "Member") : member.Role;
            return new ConversationSummaryApiDto
            {
                Id = conversation.Id,
                Title = conversation.Title,
                IsGroup = conversation.IsGroup,
                DateCreated = LocalTime(conversation.DateCreated),
                UpdatedAt = LocalTime(conversation.UpdatedAt ?? conversation.Messages.MaxBy(m => m.Id)?.DateSent ?? conversation.DateCreated),
                Members = conversation.Members.OrderBy(m => m.JoinedDate).ThenBy(m => m.Id).Select(m =>
                {
                    var unavailable = m.User?.IsDeleted ?? true;
                    return new ConversationMemberApiDto
                    {
                        UserId = m.UserId,
                        Name = unavailable ? "User unavailable" : m.User!.Name,
                        UserName = unavailable ? null : PublicIdentity.UserName(m.User!.UserName, m.User.Email),
                        ProfilePictureUrl = unavailable ? null : ApiUrlHelper.NormalizeRelativePath(m.User!.ProfilePictureUrl),
                        IsDeleted = unavailable,
                        JoinedDate = LocalTime(m.JoinedDate),
                        Role = RoleOf(m),
                        LastReadMessageId = m.LastReadMessageId,
                        LastReadAt = m.LastReadAt.HasValue ? LocalTime(m.LastReadAt.Value) : null,
                        IsOnline = !unavailable && (m.User!.LockoutEnd == null || m.User.LockoutEnd <= DateTimeOffset.Now) && connectionTracker.IsOnline(m.UserId)
                    };
                }).ToList(),
                LastMessage = conversation.Messages.MaxBy(m => m.Id) is { } last ? MapMessage(last) : null,
                UnreadCount = unreadCount,
                TotalUnreadCount = totalUnreadCount,
                IsMuted = viewer.IsMuted,
                LastReadMessageId = viewer.LastReadMessageId,
                LastReadAt = viewer.LastReadAt.HasValue ? LocalTime(viewer.LastReadAt.Value) : null,
                MyRole = RoleOf(viewer)
            };
        }
    }
}
