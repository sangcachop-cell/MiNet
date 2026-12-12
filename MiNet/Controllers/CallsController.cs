using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using MiNet.Controllers.Base;
using MiNet.Data.Helpers.Constants;
using MiNet.Data.Services;

namespace MiNet.Controllers
{
    [Authorize(Roles = AppRoles.User)]
    [Route("Calls")]
    [ResponseCache(NoStore = true, Location = ResponseCacheLocation.None)]
    public sealed class CallsController : BaseController
    {
        private readonly IIceServerService _iceServers;

        public CallsController(IIceServerService iceServers) => _iceServers = iceServers;

        [HttpGet("IceServers")]
        public IActionResult IceServers()
        {
            var userId = GetUserId();
            return userId.HasValue ? Json(_iceServers.GetForUser(userId.Value)) : Unauthorized();
        }
    }
}
