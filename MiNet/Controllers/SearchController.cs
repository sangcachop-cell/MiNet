using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using MiNet.Controllers.Base;
using MiNet.Data.Helpers.Constants;
using MiNet.Data.Services;
using MiNet.ViewModels;

namespace MiNet.Controllers
{
    [Authorize(Roles = AppRoles.User)]
    public class SearchController : BaseController
    {
        private readonly ISearchService _searchService;

        public SearchController(ISearchService searchService) => _searchService = searchService;

        public async Task<IActionResult> Index(string? q, string? hashtag, string? type, int page = 1, int usersPage = 1)
        {
            var viewerId = GetUserId();
            if (!viewerId.HasValue) return RedirectToLogin();
            var model = new SearchVM { Type = type?.Trim().ToLowerInvariant() ?? "all" };
            try
            {
                if (model.Type is not ("all" or "posts" or "users" or "hashtags"))
                    throw new ArgumentException("Choose posts, users, or all results.");
                if (model.Type == "hashtags") { hashtag ??= q; q = null; model.Type = "posts"; }
                (model.Query, model.Hashtag) = SearchService.NormalizeFilters(q, hashtag);
                var filters = new Dictionary<string, string> { ["q"] = model.Query, ["type"] = model.Type };
                if (model.Hashtag != null) filters["hashtag"] = model.Hashtag;
                model.PostsPagination = PaginationVM.Create(page, "Search", new(filters) { ["usersPage"] = Math.Max(1, usersPage).ToString() });
                model.UsersPagination = PaginationVM.Create(usersPage, "Search", new(filters) { ["page"] = model.PostsPagination.Page.ToString() });
                model.UsersPagination.PageParameter = "usersPage";
                if (model.HasFilters && model.Type != "users")
                {
                    var posts = await _searchService.SearchPostsAsync(viewerId.Value, model.Query, model.Hashtag, model.PostsPagination.Skip, model.PostsPagination.PageSize);
                    model.Posts = posts.Items;
                    model.PostsPagination.TotalCount = posts.TotalCount;
                }
                if (model.Query.Length > 0 && model.Hashtag == null && model.Type != "posts")
                {
                    var users = await _searchService.SearchUsersAsync(model.Query, model.UsersPagination.Skip, model.UsersPagination.PageSize);
                    model.Users = users.Items;
                    model.UsersPagination.TotalCount = users.TotalCount;
                }
            }
            catch (ArgumentException ex) { model.Error = ex.Message; }
            return View(model);
        }
    }
}
