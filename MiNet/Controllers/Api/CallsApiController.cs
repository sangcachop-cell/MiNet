using Microsoft.AspNetCore.Mvc;
using MiNet.Data.Services;

namespace MiNet.Controllers.Api
{
    [Route("api/calls")]
    [ResponseCache(NoStore = true, Location = ResponseCacheLocation.None)]
    public sealed class CallsApiController : BaseApiController
    {
        private readonly ICallService _calls;
        private readonly IIceServerService _ice;

        public CallsApiController(ICallService calls, IIceServerService ice)
        {
            _calls = calls;
            _ice = ice;
        }

        [HttpGet("ice-servers")]
        public Task<IActionResult> IceServers() => Execute(userId =>
            Task.FromResult<IActionResult>(Ok(_ice.GetForUser(userId))));

        [HttpGet("history")]
        public Task<IActionResult> History([FromQuery] int conversationId, [FromQuery] int skip = 0, [FromQuery] int take = 20) =>
            Execute(async userId =>
            {
                if (conversationId <= 0) return ApiProblem(400, "Bad Request", "A valid conversation ID is required.");
                return Ok(await _calls.GetHistoryAsync(conversationId, userId, skip, take));
            });

        [HttpGet("{id:int}")]
        public Task<IActionResult> Get(int id) => Execute(async userId =>
        {
            var call = await _calls.GetAsync(id, userId);
            return call == null ? ApiProblem(404, "Not Found", "Call was not found.") : Ok(call);
        });

        private async Task<IActionResult> Execute(Func<int, Task<IActionResult>> action)
        {
            var userId = GetUserId();
            if (userId is null or <= 0) return ApiProblem(401, "Unauthorized", "Invalid user token.");
            try { return await action(userId.Value); }
            catch (CallOperationException ex)
            {
                var title = ex.StatusCode switch { 403 => "Forbidden", 404 => "Not Found", 409 => "Conflict", _ => "Bad Request" };
                return ApiProblem(ex.StatusCode, title, ex.Message);
            }
        }
    }
}
