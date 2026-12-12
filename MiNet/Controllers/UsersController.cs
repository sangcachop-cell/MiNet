using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using MiNet.Controllers.Base;
using MiNet.Data.Helpers.Constants;
using MiNet.Data.Dtos.Api;
using MiNet.Data.Services;
using MiNet.ViewModels;
using MiNet.ViewModels.Users;

namespace MiNet.Controllers
{
    [Authorize(Roles = AppRoles.User)]
    public class UsersController : BaseController
    {
        private readonly IUsersService _usersService;
        private readonly IProfileService _profileService;
        private readonly IFriendsService _friendsService;

        public UsersController(IUsersService usersService, IProfileService profileService, IFriendsService friendsService)
        {
            _usersService = usersService;
            _profileService = profileService;
            _friendsService = friendsService;
        }

        public IActionResult Index() => RedirectToAction("Index", "Search", new { type = "users" });

        public async Task<IActionResult> Details(int userId, int page = 1)
        {
            if (userId <= 0) return NotFound();
            var viewerId = GetUserId();
            if (!viewerId.HasValue) return RedirectToLogin();
            var profile = await _profileService.GetPublicProfileAsync(userId, viewerId.Value);
            if (profile == null) return NotFound();
            var pagination = PaginationVM.Create(page, "Users", new() { ["userId"] = userId.ToString() }, "Details");
            var posts = await _usersService.GetUserPostsPageAsync(userId, viewerId.Value, pagination.Skip, pagination.PageSize);
            pagination.TotalCount = posts.TotalCount;
            var friendships = await _friendsService.GetFriendsAsync(userId);
            var friends = friendships.Select(f => f.SenderId == userId ? f.Receiver : f.Sender)
                .Take(6).Select(u => new PublicUserSummaryApiDto { Id = u.Id, Name = u.Name, ProfilePictureUrl = u.ProfilePictureUrl }).ToList();
            return View(new GetUserProfileVM { Profile = profile, Posts = posts.Items, Pagination = pagination, Friends = friends });
        }
    }
}
