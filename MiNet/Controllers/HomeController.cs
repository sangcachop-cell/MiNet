using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.SignalR;
using MiNet.Controllers.Base;
using MiNet.Data.Helpers.Constants;
using MiNet.Data.Helpers;
using MiNet.Data.Helpers.Enums;
using MiNet.Data.Models;
using MiNet.ViewModels.Home;
using MiNet.Data.Services;

namespace MiNet.Controllers
{
    [Authorize(Roles = AppRoles.User)]
    public class HomeController : BaseController
    {
        private readonly ILogger<HomeController> _logger;
        private readonly IPostsService _postsService;
        private readonly IHashtagsService _hashtagsService;
        private readonly IFilesService _filesService;
        private readonly INotificationsService _notificationsService;

        public HomeController(ILogger<HomeController> logger,
            IPostsService postsService,
            IHashtagsService hashtagsService,
            IFilesService filesService,
            INotificationsService notificationsService)
        {
            _logger = logger;
            _postsService = postsService;
            _hashtagsService = hashtagsService;
            _filesService = filesService;
            _notificationsService = notificationsService;
        }

        public async Task<IActionResult> Index(string? language)
        {
            //get the loggedin User Id
            var loggedInUserId = GetUserId();
            if (loggedInUserId == null) return RedirectToLogin();

            // Unknown/empty values fall back to "All"
            var selectedLanguage = PostLanguage.Normalize(language);

            var allPosts = await _postsService.GetAllPostsAsync(loggedInUserId.Value, selectedLanguage);

            ViewBag.Languages = await _postsService.GetFeedLanguagesAsync(loggedInUserId.Value);
            ViewBag.SelectedLanguage = selectedLanguage;

            return View(allPosts);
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
        public async Task<IActionResult> CreatePost(PostVM post)
        {
            var loggedInUserId = GetUserId();
            if (loggedInUserId == null) return RedirectToLogin();

            var trimmedContent = post.Content?.Trim() ?? string.Empty;
            var hasImage = post.Image != null && post.Image.Length > 0;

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
            var userName = GetUserFullName() ?? "Someone";
            if (userId == null) return RedirectToLogin();

            var existingPost = await _postsService.GetPostByIdAsync(postLikeVM.PostId);
            if (existingPost == null || existingPost.IsDeleted || existingPost.Reports.Count >= 5)
                return NotFound();

            if (existingPost.IsPrivate && existingPost.UserId != userId.Value)
                return Forbid();

            var result = await _postsService.TogglePostLikeAsync(postLikeVM.PostId, userId.Value);

            var post = await _postsService.GetPostByIdAsync(postLikeVM.PostId);
            if (post == null || post.IsDeleted)
                return NotFound();

            if (result.SendNotification && userId.Value != post.UserId)
                await _notificationsService.AddNewNotificationAsync(post.UserId, NotificationType.Like, userName, postLikeVM.PostId);

            return PartialView("Home/_Post", post);
        }

        [HttpPost]
        [ValidateAntiForgeryToken]
        public async Task<IActionResult> TogglePostFavorite(PostFavoriteVM postFavoriteVM)
        {
            var userId = GetUserId();
            var userName = GetUserFullName() ?? "Someone";
            if (userId == null) return RedirectToLogin();

            var existingPost = await _postsService.GetPostByIdAsync(postFavoriteVM.PostId);
            if (existingPost == null || existingPost.IsDeleted || existingPost.Reports.Count >= 5)
                return NotFound();

            if (existingPost.IsPrivate && existingPost.UserId != userId.Value)
                return Forbid();

            var result = await _postsService.TogglePostFavoriteAsync(postFavoriteVM.PostId, userId.Value);

            var post = await _postsService.GetPostByIdAsync(postFavoriteVM.PostId);
            if (post == null || post.IsDeleted)
                return NotFound();

            if (result.SendNotification && userId.Value != post.UserId)
                await _notificationsService.AddNewNotificationAsync(post.UserId, NotificationType.Favorite, userName, postFavoriteVM.PostId);

            return PartialView("Home/_Post", post);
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

            return RedirectToAction("Index");
        }

        [HttpPost]
        [ValidateAntiForgeryToken]
        public async Task<IActionResult> AddPostComment(PostCommentVM postCommentVM)
        {
            var userId = GetUserId();
            var userName = GetUserFullName() ?? "Someone";
            if (userId == null) return RedirectToLogin();

            var existingPost = await _postsService.GetPostByIdAsync(postCommentVM.PostId);
            if (existingPost == null || existingPost.IsDeleted || existingPost.Reports.Count >= 5)
                return NotFound();

            if (existingPost.IsPrivate && existingPost.UserId != userId.Value)
                return Forbid();

            var content = postCommentVM.Content?.Trim();
            if (string.IsNullOrWhiteSpace(content))
                return PartialView("Home/_Post", existingPost);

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
            if (post == null || post.IsDeleted)
                return NotFound();

            if (userId.Value != post.UserId)
                await _notificationsService.AddNewNotificationAsync(post.UserId, NotificationType.Comment, userName, postCommentVM.PostId);

            return PartialView("Home/_Post", post);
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

            if (!await _postsService.HasUserReportedPostAsync(postReportVM.PostId, loggedInUserId.Value))
                await _postsService.ReportPostAsync(postReportVM.PostId, loggedInUserId.Value);

            return RedirectToAction("Index");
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
            if (post == null || post.IsDeleted)
                return NotFound();

            if (comment.UserId != loggedInUserId.Value && post.UserId != loggedInUserId.Value)
                return Forbid();

            await _postsService.RemovePostCommentAsync(removeCommentVM.CommentId);

            var updatedPost = await _postsService.GetPostByIdAsync(comment.PostId);
            if (updatedPost == null || updatedPost.IsDeleted)
                return NotFound();

            return PartialView("Home/_Post", updatedPost);
        }

        [HttpPost]
        [ValidateAntiForgeryToken]
        public async Task<IActionResult> EditPost(PostEditVM postEditVM)
        {
            var userId = GetUserId();
            if (userId == null) return RedirectToLogin();

            var updatedPost = await _postsService.UpdatePostContentAsync(postEditVM.PostId, userId.Value, postEditVM.Content);
            if (updatedPost == null) return Forbid();

            return PartialView("Home/_Post", updatedPost);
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
            if (!string.IsNullOrWhiteSpace(postRemoved?.Content))
                await _hashtagsService.ProcessHashtagsForRemovedPostAsync(postRemoved.Content);

            return RedirectToAction("Index");
        }

        [AllowAnonymous]
        [ResponseCache(Duration = 0, Location = ResponseCacheLocation.None, NoStore = true)]
        public IActionResult Error()
        {
            return View();
        }
    }
}
