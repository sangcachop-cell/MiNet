using Microsoft.AspNetCore.Mvc;
using MiNet.Data.Dtos.Api;
using MiNet.Data.Services;

namespace MiNet.Controllers.Api
{
    [Route("api/conversations")]
    public class ConversationsApiController : BaseApiController
    {
        private readonly IChatService _chat;

        public ConversationsApiController(IChatService chatService) => _chat = chatService;

        // The original route keeps its list response for existing clients.
        [HttpGet]
        public Task<IActionResult> GetConversations() => Execute(async userId => Ok(await _chat.GetConversationSummariesAsync(userId)));

        [HttpGet("paged")]
        public Task<IActionResult> GetPagedConversations([FromQuery] int skip = 0, [FromQuery] int take = 30, [FromQuery] string? q = null) =>
            Execute(async userId => Ok(await _chat.GetConversationPageAsync(userId, skip, take, q)));

        [HttpGet("{id:int}")]
        public Task<IActionResult> GetConversation(int id) => Execute(async userId =>
        {
            var conversation = await _chat.GetConversationSummaryAsync(id, userId);
            return conversation == null ? ApiProblem(404, "Not Found", "Conversation was not found.") : Ok(conversation);
        });

        [HttpGet("{id:int}/messages")]
        public Task<IActionResult> GetMessages(int id, [FromQuery] int skip = 0, [FromQuery] int take = 50,
            [FromQuery] int? beforeId = null, [FromQuery] int? afterId = null, [FromQuery] string? q = null, [FromQuery] int? throughId = null) =>
            Execute(async userId => Ok(await _chat.GetMessagesPageAsync(id, userId, skip, take, beforeId, afterId, q, throughId)));

        [HttpPost("private")]
        public Task<IActionResult> StartPrivateConversation([FromBody] StartPrivateChatRequestDto request) => Execute(async userId =>
        {
            var (conversation, created) = await _chat.GetOrCreatePrivateConversationAsync(userId, request.TargetUserId);
            var dto = await _chat.GetConversationSummaryAsync(conversation.Id, userId);
            return created ? StatusCode(StatusCodes.Status201Created, dto) : Ok(dto);
        });

        [HttpPost("group")]
        public Task<IActionResult> CreateGroupConversation([FromBody] CreateGroupConversationRequestDto request) => Execute(async userId =>
        {
            if (request.MemberIds == null || request.MemberIds.Any(id => id <= 0))
                return ApiProblem(400, "Bad Request", "Valid member IDs are required.");
            if (string.IsNullOrWhiteSpace(request.Title)) return ApiProblem(400, "Bad Request", "Group title is required.");
            var conversation = await _chat.CreateConversationAsync(request.MemberIds, request.Title, userId);
            return StatusCode(StatusCodes.Status201Created, await _chat.GetConversationSummaryAsync(conversation.Id, userId));
        });

        [HttpPost("{id:int}/read")]
        public Task<IActionResult> MarkAsRead(int id, [FromBody] MarkChatReadRequestDto request) =>
            Execute(async userId => Ok(await _chat.MarkAsReadAsync(id, userId, request.LastReadMessageId)));

        [HttpPost("{id:int}/mute")]
        public Task<IActionResult> SetMute(int id, [FromBody] MuteConversationRequestDto request) =>
            Execute(async userId => Ok(await _chat.SetMuteAsync(id, userId, request.IsMuted)));

        [HttpPut("{id:int}")]
        public Task<IActionResult> RenameGroup(int id, [FromBody] RenameGroupRequestDto request) =>
            Execute(async userId => Ok(await _chat.RenameGroupAsync(id, userId, request.Title)));

        [HttpPost("{id:int}/members")]
        public Task<IActionResult> AddMembers(int id, [FromBody] AddConversationMembersRequestDto request) =>
            Execute(async userId => Ok(await _chat.AddMembersAsync(id, userId, request.MemberIds)));

        [HttpDelete("{id:int}/members/{memberUserId:int}")]
        public Task<IActionResult> RemoveMember(int id, int memberUserId) => Execute(async userId =>
        {
            await _chat.RemoveMemberAsync(id, userId, memberUserId);
            return NoContent();
        });

        [HttpPut("{id:int}/owner")]
        public Task<IActionResult> TransferOwnership(int id, [FromBody] TransferChatOwnershipRequestDto request) =>
            Execute(async userId => Ok(await _chat.TransferOwnershipAsync(id, userId, request.UserId)));

        [HttpPost("{id:int}/leave")]
        public Task<IActionResult> LeaveConversation(int id) => Execute(async userId =>
        {
            await _chat.LeaveConversationAsync(userId, id);
            return NoContent();
        });

        private async Task<IActionResult> Execute(Func<int, Task<IActionResult>> action)
        {
            var userId = GetUserId();
            if (!userId.HasValue || userId.Value <= 0) return ApiProblem(401, "Unauthorized", "Invalid user token.");
            try { return await action(userId.Value); }
            catch (ChatOperationException ex)
            {
                var title = ex.StatusCode switch { 403 => "Forbidden", 404 => "Not Found", 409 => "Conflict", _ => "Bad Request" };
                return ApiProblem(ex.StatusCode, title, ex.Message);
            }
        }
    }
}
