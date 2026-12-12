using Microsoft.AspNetCore.Mvc;
using MiNet.Data.Helpers;
using MiNet.Data.Services;
using System.Security.Claims;

namespace MiNet.Controllers.Base
{
    public abstract class BaseController : Controller
    {
        protected int? GetUserId()
        {
            var loggedInUserId = User.FindFirstValue(ClaimTypes.NameIdentifier);
            if (string.IsNullOrEmpty(loggedInUserId))
                return null;
            return int.TryParse(loggedInUserId, out var userId) && userId > 0 ? userId : null;
        }

        protected async Task<string> GetUserFullNameAsync(IUsersService usersService)
        {
            var userId = GetUserId();
            if (!userId.HasValue) return "Someone";
            var user = await usersService.GetUser(userId.Value);
            if (user.Id != userId.Value || user.IsDeleted) return "Someone";
            return PublicIdentity.UserName(user.Name?.Trim(), user.Email) ?? "Someone";
        }

        protected IActionResult RedirectToLogin()
        {
            return RedirectToAction("Login", "Authentication");
        }
    }
}
