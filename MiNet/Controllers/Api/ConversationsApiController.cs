using Microsoft.AspNetCore.Identity;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.SignalR;
using MiNet.Data.Dtos.Api;
using MiNet.Data.Helpers;
using MiNet.Data.Helpers.Constants;
using MiNet.Data.Hubs;
using MiNet.Data.Models;
using MiNet.Data.Services;

namespace MiNet.Controllers.Api
{
    [Route("api/conversations")]
    public class ConversationsApiController : BaseApiController
    {
        private const int MaxGroupMembers = 100;

        private readonly IChatService _chatService;
        private readonly UserManager<User> _userManager;
        private readonly IHubContext<ChatHub> _hubContext;
        private readonly IChatConnectionTracker _connectionTracker;

        public ConversationsApiController(
            IChatService chatService,
            UserManager<User> userManager,
            IHubContext<ChatHub> hubContext,
            IChatConnectionTracker connectionTracker)
        {
            _chatService = chatService;
            _userManager = userManager;
            _hubContext = hubContext;
            _connectionTracker = connectionTracker;
        }

        [HttpGet]
        public async Task<ActionResult<List<ConversationSummaryApiDto>>> GetConversations()
        {
            var userId = GetUserId();
            if (!userId.HasValue)
                return ApiProblem(StatusCodes.Status401Unauthorized, "Unauthorized", "Invalid user token.");

            var conversations = await _chatService.GetUserConversationsAsync(userId.Value);
            var items = conversations.Select(MapConversation).ToList();

            return Ok(items);
        }

        [HttpGet("{id:int}/messages")]
        public async Task<ActionResult<PagedResponseDto<ChatMessageApiDto>>> GetMessages(
            int id,
            [FromQuery] int skip = 0,
            [FromQuery] int take = 50)
        {
            var userId = GetUserId();
            if (!userId.HasValue)
                return ApiProblem(StatusCodes.Status401Unauthorized, "Unauthorized", "Invalid user token.");

            if (!await _chatService.ConversationExistsAsync(id))
                return ApiProblem(StatusCodes.Status404NotFound, "Not Found", "Conversation was not found.");

            if (!await _chatService.IsActiveMemberAsync(id, userId.Value))
                return ApiProblem(StatusCodes.Status403Forbidden, "Forbidden", "You are not a member of this conversation.");

            if (skip < 0) skip = 0;
            if (take < 1) take = 50;
            if (take > 100) take = 100;

            var totalCount = await _chatService.GetMessageCountAsync(id);
            List<ChatMessageApiDto> items;
            if (totalCount == 0 || skip >= totalCount)
            {
                items = new List<ChatMessageApiDto>();
            }
            else
            {
                var messages = await _chatService.GetMessageHistoryAsync(id, skip, take);
                items = messages.Select(MapMessage).ToList();
            }

            return Ok(new PagedResponseDto<ChatMessageApiDto>
            {
                Items = items,
                Skip = skip,
                Take = take,
                TotalCount = totalCount
            });
        }

        [HttpPost("private")]
        public async Task<ActionResult<ConversationSummaryApiDto>> StartPrivateConversation(
            [FromBody] StartPrivateChatRequestDto request)
        {
            var userId = GetUserId();
            if (!userId.HasValue)
                return ApiProblem(StatusCodes.Status401Unauthorized, "Unauthorized", "Invalid user token.");

            if (request.TargetUserId == userId.Value)
                return ApiProblem(StatusCodes.Status400BadRequest, "Bad Request", "You cannot start a private conversation with yourself.");

            var targetUser = await _userManager.FindByIdAsync(request.TargetUserId.ToString());
            if (targetUser == null || targetUser.IsDeleted || await _userManager.IsLockedOutAsync(targetUser))
                return ApiProblem(StatusCodes.Status404NotFound, "Not Found", "Target user was not found.");

            var isTargetAdmin = await _userManager.IsInRoleAsync(targetUser, AppRoles.Admin);
            var isCurrentAdmin = User.IsInRole(AppRoles.Admin);
            if (isTargetAdmin && !isCurrentAdmin)
                return ApiProblem(StatusCodes.Status403Forbidden, "Forbidden", "Regular users cannot start a conversation with an administrator.");

            var (conversation, created) = await _chatService.GetOrCreatePrivateConversationAsync(userId.Value, request.TargetUserId);
            var dto = MapConversation(conversation);
            return created
                ? StatusCode(StatusCodes.Status201Created, dto)
                : Ok(dto);
        }

        [HttpPost("group")]
        public async Task<ActionResult<ConversationSummaryApiDto>> CreateGroupConversation(
            [FromBody] CreateGroupConversationRequestDto request)
        {
            var userId = GetUserId();
            if (!userId.HasValue)
                return ApiProblem(StatusCodes.Status401Unauthorized, "Unauthorized", "Invalid user token.");

            var title = request.Title?.Trim() ?? string.Empty;
            if (string.IsNullOrWhiteSpace(title))
                return ApiProblem(StatusCodes.Status400BadRequest, "Bad Request", "Group title is required.");

            if (title.Length > 100)
                return ApiProblem(StatusCodes.Status400BadRequest, "Bad Request", "Group title cannot exceed 100 characters.");

            if (request.MemberIds == null || request.MemberIds.Any(id => id <= 0))
                return ApiProblem(StatusCodes.Status400BadRequest, "Bad Request", "All member IDs must be positive integers.");

            var memberIds = request.MemberIds
                .Distinct()
                .ToList();

            if (!memberIds.Contains(userId.Value))
                memberIds.Insert(0, userId.Value);

            if (memberIds.Count < 2)
                return ApiProblem(StatusCodes.Status400BadRequest, "Bad Request", "A group conversation requires at least 2 distinct members.");

            if (memberIds.Count > MaxGroupMembers)
                return ApiProblem(StatusCodes.Status400BadRequest, "Bad Request", $"A group conversation cannot exceed {MaxGroupMembers} members.");

            var targetMemberIds = memberIds.Where(id => id != userId.Value).ToList();
            var existingActiveIds = await _chatService.GetExistingActiveUserIdsAsync(targetMemberIds);
            var existingActiveSet = existingActiveIds.ToHashSet();

            var missingId = targetMemberIds.FirstOrDefault(id => !existingActiveSet.Contains(id));
            if (missingId != 0)
                return ApiProblem(StatusCodes.Status404NotFound, "Not Found", $"User with ID {missingId} was not found.");

            var isCurrentAdmin = User.IsInRole(AppRoles.Admin);
            if (!isCurrentAdmin)
            {
                var adminUsers = await _userManager.GetUsersInRoleAsync(AppRoles.Admin);
                var adminIds = adminUsers.Select(u => u.Id).ToHashSet();
                if (targetMemberIds.Any(id => adminIds.Contains(id)))
                    return ApiProblem(StatusCodes.Status403Forbidden, "Forbidden", "Regular users cannot add an administrator to a group conversation.");
            }

            var created = await _chatService.CreateConversationAsync(memberIds, title);
            var hydrated = await _chatService.GetConversationByIdAsync(created.Id, userId.Value);
            return StatusCode(StatusCodes.Status201Created, MapConversation(hydrated ?? created));
        }

        [HttpPost("{id:int}/leave")]
        public async Task<IActionResult> LeaveConversation(int id)
        {
            var userId = GetUserId();
            if (!userId.HasValue)
                return ApiProblem(StatusCodes.Status401Unauthorized, "Unauthorized", "Invalid user token.");

            if (!await _chatService.ConversationExistsAsync(id))
                return ApiProblem(StatusCodes.Status404NotFound, "Not Found", "Conversation was not found.");

            if (!await _chatService.IsActiveMemberAsync(id, userId.Value))
                return ApiProblem(StatusCodes.Status403Forbidden, "Forbidden", "You are not a member of this conversation.");

            await _chatService.LeaveConversationAsync(userId.Value, id);

            // Evict all active SignalR connections of the leaving user from the conversation group
            var groupName = $"Conversation_{id}";
            foreach (var connId in _connectionTracker.GetConnections(userId.Value))
            {
                await _hubContext.Groups.RemoveFromGroupAsync(connId, groupName);
            }

            return NoContent();
        }

        private static ConversationSummaryApiDto MapConversation(Conversation conversation)
        {
            var lastMessage = conversation.Messages?
                .OrderByDescending(m => m.DateSent)
                .ThenByDescending(m => m.Id)
                .FirstOrDefault();

            return new ConversationSummaryApiDto
            {
                Id = conversation.Id,
                Title = conversation.Title,
                IsGroup = conversation.IsGroup,
                DateCreated = conversation.DateCreated,
                Members = (conversation.Members ?? Enumerable.Empty<ConversationMember>())
                    .OrderBy(m => m.JoinedDate)
                    .ThenBy(m => m.UserId)
                    .Select(m =>
                    {
                        var isDeleted = m.User?.IsDeleted ?? true;
                        return new ConversationMemberApiDto
                        {
                            UserId = m.UserId,
                            Name = isDeleted ? "User unavailable" : (m.User!.Name ?? "User unavailable"),
                            UserName = isDeleted ? null : m.User!.UserName,
                            ProfilePictureUrl = isDeleted ? null : ApiUrlHelper.NormalizeRelativePath(m.User!.ProfilePictureUrl),
                            IsDeleted = isDeleted,
                            JoinedDate = m.JoinedDate
                        };
                    })
                    .ToList(),
                LastMessage = lastMessage != null ? MapMessage(lastMessage) : null
            };
        }

        private static ChatMessageApiDto MapMessage(Message message)
        {
            var isDeletedUser = message.Sender?.IsDeleted ?? true;
            return new ChatMessageApiDto
            {
                Id = message.Id,
                ConversationId = message.ConversationId,
                SenderId = message.SenderId,
                SenderName = isDeletedUser ? "User unavailable" : (message.Sender!.Name ?? "User unavailable"),
                SenderProfilePicture = isDeletedUser ? null : ApiUrlHelper.NormalizeRelativePath(message.Sender!.ProfilePictureUrl),
                Content = message.Content ?? string.Empty,
                Type = (int)message.Type,
                FileUrl = ApiUrlHelper.NormalizeRelativePath(message.FileUrl),
                DateSent = message.DateSent,
                IsDeletedUser = isDeletedUser
            };
        }
    }
}
