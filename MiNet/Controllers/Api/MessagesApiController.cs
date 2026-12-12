using Microsoft.AspNetCore.Mvc;
using MiNet.Data.Dtos.Api;
using MiNet.Data.Services;

namespace MiNet.Controllers.Api
{
    [Route("api/messages")]
    public class MessagesApiController : BaseApiController
    {
        private readonly IChatService _chat;
        public MessagesApiController(IChatService chatService) => _chat = chatService;

        [HttpPut("{id:int}")]
        public Task<IActionResult> Edit(int id, [FromBody] EditChatMessageRequestDto request) =>
            Execute(async userId => Ok(ChatApiMapper.MapMessage(await _chat.EditMessageAsync(id, userId, request.Content))));

        [HttpDelete("{id:int}")]
        public Task<IActionResult> Delete(int id) =>
            Execute(async userId => Ok(ChatApiMapper.MapMessage(await _chat.DeleteMessageAsync(id, userId))));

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
