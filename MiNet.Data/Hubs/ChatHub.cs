using System;
using System.Security.Claims;
using System.Text.RegularExpressions;
using System.Threading.Tasks;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.SignalR;
using MiNet.Data.Helpers;
using MiNet.Data.Models;
using MiNet.Data.Services;

namespace MiNet.Data.Hubs
{
    [Authorize]
    public class ChatHub : Hub
    {
        private const int MaxMessageContentLength = 4000;

        // Only allow local uploaded image paths under /attachments/chat/ or /images/{posts,stories,profilePictures,covers}/
        private static readonly Regex AllowedImageFilePath = new(
            @"^/(?:attachments/chat|images/(?:posts|stories|profilePictures|covers))/[A-Za-z0-9._-]+\.(?:jpg|jpeg|png|gif|webp)\z",
            RegexOptions.Compiled | RegexOptions.IgnoreCase);

        // Only allow local uploaded chat attachments with safe, non-executable extensions (no .html, .js, .svg, .exe)
        private static readonly Regex AllowedAttachmentFilePath = new(
            @"^/attachments/chat/[A-Za-z0-9._-]+\.(?:pdf|zip|rar|7z|txt|md|json|csv|log|doc|docx|xls|xlsx|ppt|pptx|cs|ts|css|sql|py|java|go|rs|php|rb|jpg|jpeg|png|gif|webp|mp4|mp3|wav)\z",
            RegexOptions.Compiled | RegexOptions.IgnoreCase);

        private readonly IChatService _chatService;
        private readonly IChatConnectionTracker _connectionTracker;

        public ChatHub(IChatService chatService, IChatConnectionTracker connectionTracker)
        {
            _chatService = chatService;
            _connectionTracker = connectionTracker;
        }

        public override async Task OnConnectedAsync()
        {
            if (TryGetCurrentUserId(out var userId))
            {
                _connectionTracker.AddConnection(userId, Context.ConnectionId);
            }

            await base.OnConnectedAsync();
        }

        public override async Task OnDisconnectedAsync(Exception? exception)
        {
            if (TryGetCurrentUserId(out var userId))
            {
                _connectionTracker.RemoveConnection(userId, Context.ConnectionId);
            }

            await base.OnDisconnectedAsync(exception);
        }

        public async Task JoinConversation(int conversationId)
        {
            var userId = GetCurrentUserId();
            if (!await _chatService.IsActiveMemberAsync(conversationId, userId))
                throw new HubException("You are not an active member of this conversation.");

            await Groups.AddToGroupAsync(Context.ConnectionId, $"Conversation_{conversationId}");
        }

        public async Task LeaveConversation(int conversationId)
        {
            await Groups.RemoveFromGroupAsync(Context.ConnectionId, $"Conversation_{conversationId}");
        }

        public async Task SendMessage(int conversationId, string? content, string? fileUrl, int type)
        {
            var userId = GetCurrentUserId();
            if (!await _chatService.IsActiveMemberAsync(conversationId, userId))
                throw new HubException("You are not an active member of this conversation.");

            if (!Enum.IsDefined(typeof(MessageType), type))
                throw new HubException("Invalid message type.");

            var messageType = (MessageType)type;
            var trimmedContent = (content ?? string.Empty).Trim();
            if (trimmedContent.Length > MaxMessageContentLength)
                throw new HubException("Message content exceeds the 4,000 character limit.");

            string? normalizedFileUrl = null;
            switch (messageType)
            {
                case MessageType.Text:
                    if (!string.IsNullOrWhiteSpace(fileUrl))
                        throw new HubException("Text messages cannot include a file URL.");
                    if (string.IsNullOrEmpty(trimmedContent))
                        throw new HubException("Message content is required for text messages.");
                    break;

                case MessageType.Image:
                    if (string.IsNullOrWhiteSpace(fileUrl))
                        throw new HubException("A valid fileUrl is required for image messages.");
                    normalizedFileUrl = ValidateAndNormalizeFileUrl(
                        fileUrl,
                        AllowedImageFilePath,
                        "Invalid image URL. Only local uploaded image files are allowed.");
                    break;

                case MessageType.File:
                    if (string.IsNullOrWhiteSpace(fileUrl))
                        throw new HubException("A valid fileUrl is required for file messages.");
                    normalizedFileUrl = ValidateAndNormalizeFileUrl(
                        fileUrl,
                        AllowedAttachmentFilePath,
                        "Invalid file URL. Only local uploaded chat attachments with allowed extensions are allowed.");
                    break;

                default:
                    throw new HubException("Invalid message type.");
            }

            // Store without leading slash so DB format stays consistent with FilesService and Web MVC views
            var storedFileUrl = normalizedFileUrl?.TrimStart('/');
            var message = await _chatService.SaveMessageAsync(conversationId, userId, trimmedContent, messageType, storedFileUrl);

            var isDeletedUser = message.Sender?.IsDeleted ?? true;

            // Broadcast to the group with normalized relative URLs and local-unspecified ISO timestamp
            await Clients.Group($"Conversation_{conversationId}").SendAsync("ReceiveMessage", new
            {
                id = message.Id,
                conversationId = message.ConversationId,
                senderId = message.SenderId,
                senderName = isDeletedUser ? "User unavailable" : (message.Sender!.Name ?? "User unavailable"),
                senderProfilePicture = isDeletedUser ? null : ApiUrlHelper.NormalizeRelativePath(message.Sender!.ProfilePictureUrl),
                content = message.Content,
                type = (int)message.Type,
                fileUrl = ApiUrlHelper.NormalizeRelativePath(message.FileUrl),
                dateSent = DateTime.SpecifyKind(message.DateSent, DateTimeKind.Unspecified).ToString("o"),
                isDeletedUser
            });
        }

        private bool TryGetCurrentUserId(out int userId)
        {
            var userIdString = Context.User?.FindFirstValue(ClaimTypes.NameIdentifier);
            if (!string.IsNullOrEmpty(userIdString) && int.TryParse(userIdString, out userId) && userId > 0)
                return true;

            userId = 0;
            return false;
        }

        private int GetCurrentUserId()
        {
            if (!TryGetCurrentUserId(out var userId))
                throw new HubException("Unauthorized user.");

            return userId;
        }

        private static string ValidateAndNormalizeFileUrl(string rawFileUrl, Regex allowedPattern, string errorMessage)
        {
            var trimmed = rawFileUrl.Trim();
            if (trimmed.StartsWith("http://", StringComparison.OrdinalIgnoreCase) ||
                trimmed.StartsWith("https://", StringComparison.OrdinalIgnoreCase) ||
                trimmed.StartsWith("//", StringComparison.Ordinal) ||
                trimmed.Contains('\\') ||
                trimmed.Contains("..", StringComparison.Ordinal) ||
                trimmed.Contains('?') ||
                trimmed.Contains('#') ||
                trimmed.Contains('\r') ||
                trimmed.Contains('\n'))
            {
                throw new HubException(errorMessage);
            }

            var normalized = ApiUrlHelper.NormalizeRelativePath(trimmed);
            if (string.IsNullOrEmpty(normalized) ||
                normalized.Contains("..", StringComparison.Ordinal) ||
                !allowedPattern.IsMatch(normalized))
            {
                throw new HubException(errorMessage);
            }

            return normalized;
        }
    }
}
