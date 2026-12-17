using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Authorization;
using Microsoft.EntityFrameworkCore;
using MiNet.Controllers.Base;
using MiNet.Data.Helpers.Constants;
using MiNet.Data.Helpers;
using MiNet.Data.Helpers.Enums;
using MiNet.Data.Models;
using MiNet.ViewModels.Home;
using MiNet.ViewModels;
using MiNet.Data.Services;

namespace MiNet.Controllers
{
    [Authorize(Roles = AppRoles.User)]
    public class HomeController : BaseController
    {
        private readonly IPostsService _postsService;
        private readonly IHashtagsService _hashtagsService;
        private readonly IFilesService _filesService;
        private readonly INotificationsService _notificationsService;
        private readonly IUsersService _usersService;

        public HomeController(
            IPostsService postsService,
            IHashtagsService hashtagsService,
            IFilesService filesService,
            INotificationsService notificationsService,
            IUsersService usersService)
        {
            _postsService = postsService;
            _hashtagsService = hashtagsService;
            _filesService = filesService;
            _notificationsService = notificationsService;
            _usersService = usersService;
        }

        public async Task<IActionResult> Index(string? language, int page = 1)
        {
            //get the loggedin User Id
            var loggedInUserId = GetUserId();
            if (loggedInUserId == null) return RedirectToLogin();

            // Unknown/empty values fall back to "All"
            var selectedLanguage = PostLanguage.Normalize(language);

            var pagination = PaginationVM.Create(page, "Home");
            if (selectedLanguage != null) pagination.Filters["language"] = selectedLanguage;
            var posts = await _postsService.GetFeedPageAsync(loggedInUserId.Value, selectedLanguage, pagination.Skip, pagination.PageSize);
            pagination.TotalCount = posts.TotalCount;
            ViewBag.Pagination = pagination;

            ViewBag.Languages = await _postsService.GetFeedLanguagesAsync(loggedInUserId.Value);
            ViewBag.SelectedLanguage = selectedLanguage;

            return View(posts.Items);
        }

        public async Task<IActionResult> Details(int postId)
        {
            var loggedInUserId = GetUserId();
            if (loggedInUserId == null) return RedirectToLogin();

            var post = await _postsService.GetPostByIdAsync(postId);
            if (post == null || post.IsDeleted || post.Reports.Count >= 5)
                return NotFound();

            if (post.IsPrivate && post.UserId != loggedInUserId.Value)
                return Forbid();

            return View(post);
        }

        [HttpPost]
        [ValidateAntiForgeryToken]
        [RequestSizeLimit(12 * 1024 * 1024)]
        public async Task<IActionResult> CreatePost(PostVM post)
        {
            var loggedInUserId = GetUserId();
            if (loggedInUserId == null) return RedirectToLogin();

            var trimmedContent = post.Content?.Trim() ?? string.Empty;
            var hasImage = post.Image != null && post.Image.Length > 0;

            if (trimmedContent.Length > 10000)
            {
                TempData["FeedError"] = "Post content cannot exceed 10,000 characters.";
                return RedirectToAction("Index");
            }

            if (string.IsNullOrWhiteSpace(trimmedContent) && !hasImage)
            {
                TempData["FeedError"] = "Post content or an image is required.";
                return RedirectToAction("Index");
            }

            string? imageUploadPath = null;
            if (hasImage)
            {
                try
                {
                    imageUploadPath = await _filesService.UploadImageAsync(post.Image!, ImageFileType.PostImage);
                }
                catch (ArgumentException ex)
                {
                    TempData["FeedError"] = ex.Message;
                    return RedirectToAction("Index");
                }
            }

            if (string.IsNullOrWhiteSpace(trimmedContent) && string.IsNullOrWhiteSpace(imageUploadPath))
            {
                TempData["FeedError"] = "Post content or an image is required.";
                return RedirectToAction("Index");
            }

            var now = DateTime.Now;
            var newPost = new Post
            {
                Content = trimmedContent,
                DateCreated = now,
                DateUpdate = now,
                ImageUrl = string.IsNullOrWhiteSpace(imageUploadPath) ? null : imageUploadPath,
                NrOfReports = 0,
                UserId = loggedInUserId.Value
            };

            await _postsService.CreatePostAsync(newPost);

            if (!string.IsNullOrWhiteSpace(trimmedContent))
                await _hashtagsService.ProcessHashtagsForNewPostAsync(trimmedContent);

            return RedirectToAction("Index");
        }

        [HttpPost]
        [ValidateAntiForgeryToken]
        public async Task<IActionResult> TogglePostLike(PostLikeVM postLikeVM)
        {
            var userId = GetUserId();
            if (userId == null) return RedirectToLogin();

            var existingPost = await _postsService.GetPostByIdAsync(postLikeVM.PostId);
            if (existingPost == null || existingPost.IsDeleted || existingPost.Reports.Count >= 5)
                return NotFound();

            if (existingPost.IsPrivate && existingPost.UserId != userId.Value)
                return Forbid();

            var sendNotification = false;
            try
            {
                var result = await _postsService.TogglePostLikeAsync(postLikeVM.PostId, userId.Value);
                sendNotification = result.SendNotification;
            }
            catch (DbUpdateException)
            {
                // Concurrent double-submit on composite key (PostId, UserId) — return refreshed state.
            }

            var post = await _postsService.GetPostByIdAsync(postLikeVM.PostId);
            if (post == null || post.IsDeleted || post.Reports.Count >= 5)
                return NotFound();
            if (post.IsPrivate && post.UserId != userId.Value)
                return Forbid();

            if (sendNotification && userId.Value != post.UserId)
            {
                var userName = await GetUserFullNameAsync(_usersService);
                await _notificationsService.AddNewNotificationAsync(post.UserId, NotificationType.Like, userName, postLikeVM.PostId);
            }

            return PostPartial(post);
        }

        [HttpPost]
        [ValidateAntiForgeryToken]
        public async Task<IActionResult> TogglePostFavorite(PostFavoriteVM postFavoriteVM)
        {
            var userId = GetUserId();
            if (userId == null) return RedirectToLogin();

            var existingPost = await _postsService.GetPostByIdAsync(postFavoriteVM.PostId);
            if (existingPost == null || existingPost.IsDeleted || existingPost.Reports.Count >= 5)
                return NotFound();

            if (existingPost.IsPrivate && existingPost.UserId != userId.Value)
                return Forbid();

            var sendNotification = false;
            try
            {
                var result = await _postsService.TogglePostFavoriteAsync(postFavoriteVM.PostId, userId.Value);
                sendNotification = result.SendNotification;
            }
            catch (DbUpdateException)
            {
                // Concurrent double-submit on composite key (PostId, UserId) — return refreshed state.
            }

            var post = await _postsService.GetPostByIdAsync(postFavoriteVM.PostId);
            if (post == null || post.IsDeleted || post.Reports.Count >= 5)
                return NotFound();
            if (post.IsPrivate && post.UserId != userId.Value)
                return Forbid();

            if (sendNotification && userId.Value != post.UserId)
            {
                var userName = await GetUserFullNameAsync(_usersService);
                await _notificationsService.AddNewNotificationAsync(post.UserId, NotificationType.Favorite, userName, postFavoriteVM.PostId);
            }

            return PostPartial(post);
        }

        [HttpPost]
        [ValidateAntiForgeryToken]
        public async Task<IActionResult> TogglePostVisibility(PostVisibilityVM postVisibilityVM)
        {
            var loggedInUserId = GetUserId();
            if (loggedInUserId == null) return RedirectToLogin();

            var post = await _postsService.GetPostByIdAsync(postVisibilityVM.PostId);
            if (post == null || post.IsDeleted)
                return NotFound();

            if (post.UserId != loggedInUserId.Value)
                return Forbid();

            await _postsService.TogglePostVisibilityAsync(postVisibilityVM.PostId, loggedInUserId.Value);

            return RedirectAfterPost(postVisibilityVM.ReturnUrl);
        }

        [HttpPost]
        [ValidateAntiForgeryToken]
        public async Task<IActionResult> AddPostComment(PostCommentVM postCommentVM)
        {
            var userId = GetUserId();
            if (userId == null) return RedirectToLogin();

            var existingPost = await _postsService.GetPostByIdAsync(postCommentVM.PostId);
            if (existingPost == null || existingPost.IsDeleted || existingPost.Reports.Count >= 5)
                return NotFound();

            if (existingPost.IsPrivate && existingPost.UserId != userId.Value)
                return Forbid();

            var content = postCommentVM.Content?.Trim();
            if (string.IsNullOrWhiteSpace(content))
                return PostPartial(existingPost);
            if (content.Length > 2000)
                return BadRequest("Comment cannot exceed 2,000 characters.");

            var now = DateTime.Now;
            var newComment = new Comment()
            {
                UserId = userId.Value,
                PostId = postCommentVM.PostId,
                Content = content,
                DateCreated = now,
                DateUpdated = now
            };

            await _postsService.AddPostCommentAsync(newComment);

            var post = await _postsService.GetPostByIdAsync(postCommentVM.PostId);
            if (post == null || post.IsDeleted || post.Reports.Count >= 5)
                return NotFound();
            if (post.IsPrivate && post.UserId != userId.Value)
                return Forbid();

            if (userId.Value != post.UserId)
            {
                var userName = await GetUserFullNameAsync(_usersService);
                await _notificationsService.AddNewNotificationAsync(post.UserId, NotificationType.Comment, userName, postCommentVM.PostId);
            }

            return PostPartial(post);
        }

        [HttpPost]
        [ValidateAntiForgeryToken]
        public async Task<IActionResult> AddPostReport(PostReportVM postReportVM)
        {
            var loggedInUserId = GetUserId();
            if (loggedInUserId == null) return RedirectToLogin();

            var post = await _postsService.GetPostByIdAsync(postReportVM.PostId);
            if (post == null || post.IsDeleted || post.Reports.Count >= 5)
                return NotFound();

            if (post.IsPrivate && post.UserId != loggedInUserId.Value)
                return Forbid();

            if (post.UserId == loggedInUserId.Value)
                return Forbid();

            try
            {
                if (!await _postsService.HasUserReportedPostAsync(postReportVM.PostId, loggedInUserId.Value))
                    await _postsService.ReportPostAsync(postReportVM.PostId, loggedInUserId.Value);
            }
            catch (DbUpdateException)
            {
                // Already reported concurrently.
            }

            var refreshed = await _postsService.GetPostByIdAsync(postReportVM.PostId);
            var postBecameHidden = refreshed == null || refreshed.IsDeleted || refreshed.Reports.Count >= 5;
            return RedirectAfterPost(postReportVM.ReturnUrl, avoidDetailsRedirect: postBecameHidden);
        }

        [HttpPost]
        [ValidateAntiForgeryToken]
        public async Task<IActionResult> RemovePostComment(RemoveCommentVM removeCommentVM)
        {
            var loggedInUserId = GetUserId();
            if (loggedInUserId == null) return RedirectToLogin();

            var comment = await _postsService.GetCommentByIdAsync(removeCommentVM.CommentId);
            if (comment == null)
                return NotFound();

            var post = await _postsService.GetPostByIdAsync(comment.PostId);
            if (post == null || post.IsDeleted || post.Reports.Count >= 5)
                return NotFound();

            if (post.IsPrivate && post.UserId != loggedInUserId.Value)
                return Forbid();

            if (comment.UserId != loggedInUserId.Value && post.UserId != loggedInUserId.Value && !User.IsInRole(AppRoles.Admin))
                return Forbid();

            await _postsService.RemovePostCommentAsync(removeCommentVM.CommentId);

            var updatedPost = await _postsService.GetPostByIdAsync(comment.PostId);
            if (updatedPost == null || updatedPost.IsDeleted || updatedPost.Reports.Count >= 5)
                return NotFound();

            if (updatedPost.IsPrivate && updatedPost.UserId != loggedInUserId.Value)
                return Forbid();

            return PostPartial(updatedPost);
        }

        [HttpPost]
        [ValidateAntiForgeryToken]
        public async Task<IActionResult> EditPost(PostEditVM postEditVM)
        {
            var userId = GetUserId();
            if (userId == null) return RedirectToLogin();

            var existing = await _postsService.GetPostByIdAsync(postEditVM.PostId);
            if (existing == null || existing.IsDeleted || existing.Reports.Count >= 5)
                return NotFound();
            if (existing.UserId != userId.Value)
                return Forbid();

            Post? updatedPost;
            try { updatedPost = await _postsService.UpdatePostContentAsync(postEditVM.PostId, userId.Value, postEditVM.Content); }
            catch (ArgumentException ex) { return BadRequest(ex.Message); }
            if (updatedPost == null) return NotFound();

            return PostPartial(updatedPost);
        }

        [HttpPost]
        [ValidateAntiForgeryToken]
        public async Task<IActionResult> PostRemove(PostRemoveVM postRemoveVM)
        {
            var loggedInUserId = GetUserId();
            if (loggedInUserId == null) return RedirectToLogin();

            var post = await _postsService.GetPostByIdAsync(postRemoveVM.PostId);
            if (post == null || post.IsDeleted)
                return NotFound();

            if (post.UserId != loggedInUserId.Value)
                return Forbid();

            var postRemoved = await _postsService.RemovePostAsync(postRemoveVM.PostId);
            if (!string.IsNullOrWhiteSpace(postRemoved?.Content) && !postRemoved.IsPrivate)
                await _hashtagsService.ProcessHashtagsForRemovedPostAsync(postRemoved.Content);

            return RedirectAfterPost(postRemoveVM.ReturnUrl, avoidDetailsRedirect: true);
        }

        private IActionResult RedirectAfterPost(string? returnUrl, bool avoidDetailsRedirect = false)
        {
            if (!string.IsNullOrWhiteSpace(returnUrl) && Url.IsLocalUrl(returnUrl))
            {
                if (avoidDetailsRedirect && returnUrl.StartsWith("/Home/Details", StringComparison.OrdinalIgnoreCase))
                    return RedirectToAction(nameof(Index));
                return LocalRedirect(returnUrl);
            }
            return RedirectToAction(nameof(Index));
        }

        private PartialViewResult PostPartial(Post post)
        {
            var returnUrl = Request.HasFormContentType ? Request.Form["returnUrl"].ToString() : null;
            ViewData["PostReturnUrl"] = !string.IsNullOrWhiteSpace(returnUrl) && Url.IsLocalUrl(returnUrl)
                ? returnUrl : Url.Action(nameof(Index), "Home");

            if (Request.HasFormContentType)
            {
                if (bool.TryParse(Request.Form["showAllComments"], out var showAllComments))
                    ViewData["ShowAllComment"] = showAllComments;
                if (bool.TryParse(Request.Form["showDetails"], out var showDetails))
                    ViewData["ShowDetails"] = showDetails;
            }

            return PartialView("Home/_Post", post);
        }

        [AllowAnonymous]
        [ResponseCache(Duration = 0, Location = ResponseCacheLocation.None, NoStore = true)]
        public IActionResult Error()
        {
            return View();
        }
    }
}
