using MiNet.Data.Services;
using MiNet.Data.Helpers.Constants;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using System.Security.Claims;
using MiNet.ViewModels;

namespace MiNet.Controllers
{
    [Authorize(Roles = AppRoles.User)]
    public class FavoritesController : Controller
    {
        private readonly IPostsService _postsService;

        public FavoritesController(IPostsService postService)
        {
            _postsService = postService;
        }

        public async Task<IActionResult> Index(int page = 1)
        {
            var loggedInUserId = User.FindFirstValue(ClaimTypes.NameIdentifier);
            if (!int.TryParse(loggedInUserId, out var userId)) return Challenge();
            var pagination = PaginationVM.Create(page, "Favorites");
            var posts = await _postsService.GetFavoritedPostsPageAsync(userId, pagination.Skip, pagination.PageSize);
            pagination.TotalCount = posts.TotalCount;
            ViewBag.Pagination = pagination;

            return View(posts.Items);
        }
    }
}
