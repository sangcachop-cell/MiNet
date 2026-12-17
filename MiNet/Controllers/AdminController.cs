using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.Extensions.Logging;
using MiNet.ViewModels;
using System;
using System.Security.Claims;
using MiNet.Data.Helpers.Constants;
using MiNet.Data.Services;
using System.Threading.Tasks;

namespace MiNet.Controllers
{
    [Authorize(Roles = AppRoles.Admin)]
    public class AdminController : Controller
    {
        private readonly IAdminService _adminService;
        private readonly IGitHubService _gitHubService;
        private readonly IDigestService _digestService;
        private readonly ILogger<AdminController> _logger;

        public AdminController(IAdminService adminService,
            IGitHubService gitHubService, IDigestService digestService,
            ILogger<AdminController> logger)
        {
            _adminService = adminService;
            _gitHubService = gitHubService;
            _digestService = digestService;
            _logger = logger;
        }

        // ==================== Dashboard ====================
        public async Task<IActionResult> Index()
        {
            var dashboardStats = await _adminService.GetDashboardStatsAsync();
            return View(dashboardStats);
        }

        // ==================== Reported Posts ====================
        public async Task<IActionResult> ReportedPosts(string? q = null, int page = 1)
        {
            q = q?.Trim();
            if (q?.Length > 200) q = q[..200];
            var pagination = PaginationVM.Create(page, "Admin", new() { ["q"] = q ?? string.Empty }, "ReportedPosts");
            var result = await _adminService.GetReportedPostsPageAsync(q, pagination.Skip, pagination.PageSize);
            pagination.TotalCount = result.TotalCount;
            ViewBag.Pagination = pagination;
            ViewBag.Query = q;
            return View(result.Items);
        }

        public async Task<IActionResult> PostDetails(int postId)
        {
            var post = await _adminService.GetPostByIdAsync(postId);

            if (post == null)
                return NotFound();

            var reports = await _adminService.GetReportsForPostAsync(postId);
            ViewBag.Reports = reports;
            return View(post);
        }

        [HttpPost]
        [ValidateAntiForgeryToken]
        public async Task<IActionResult> ApproveReport(int postId)
        {
            var post = await _adminService.GetPostByIdAsync(postId);
            if (post == null)
            {
                LogAdminAction("ApproveReport", "Post", postId, "NotFound");
                return NotFound();
            }

            await _adminService.ApproveReportAsync(postId);
            LogAdminAction("ApproveReport", "Post", postId, "Succeeded");
            TempData["SuccessMessage"] = "✓ Post deleted successfully.";
            return RedirectToAction("ReportedPosts");
        }

        [HttpPost]
        [ValidateAntiForgeryToken]
        public async Task<IActionResult> RejectReport(int postId)
        {
            var post = await _adminService.GetPostByIdAsync(postId);
            if (post == null)
            {
                LogAdminAction("RejectReport", "Post", postId, "NotFound");
                return NotFound();
            }

            await _adminService.RejectReportAsync(postId);
            LogAdminAction("RejectReport", "Post", postId, "Succeeded");
            TempData["SuccessMessage"] = "✓ Report dismissed.";
            return RedirectToAction("ReportedPosts");
        }

        // ==================== User Management ====================
        public async Task<IActionResult> Users(string? q, string? status, int page = 1)
        {
            q = q?.Trim();
            if (q?.Length > 200) q = q[..200];
            status = status is "active" or "locked" or "deleted" ? status : "all";
            var pagination = PaginationVM.Create(page, "Admin", new() { ["q"] = q ?? string.Empty, ["status"] = status }, "Users");
            var result = await _adminService.GetUsersPageAsync(q, status, pagination.Skip, pagination.PageSize);
            pagination.TotalCount = result.TotalCount;
            ViewBag.Pagination = pagination;
            ViewBag.Query = q;
            ViewBag.Status = status;
            return View(result.Items);
        }

        public async Task<IActionResult> UserDetails(int userId, string? returnUrl = null)
        {
            var user = await _adminService.GetUserByIdAsync(userId);

            if (user == null)
                return NotFound();

            ViewBag.ReturnUrl = !string.IsNullOrWhiteSpace(returnUrl) && Url.IsLocalUrl(returnUrl)
                ? returnUrl : Url.Action(nameof(Users));
            return View(user);
        }

        [HttpPost]
        [ValidateAntiForgeryToken]
        public async Task<IActionResult> LockUser(int userId, string? returnUrl = null)
        {
            var blockedResult = await ValidateUserMutationTargetAsync(userId, "LockUser");
            if (blockedResult != null) return blockedResult;

            await _adminService.LockUserAsync(userId);
            LogAdminAction("LockUser", "User", userId, "Succeeded");
            return RedirectAfterUserMutation(returnUrl, userId);
        }

        [HttpPost]
        [ValidateAntiForgeryToken]
        public async Task<IActionResult> UnlockUser(int userId, string? returnUrl = null)
        {
            var targetUser = await _adminService.GetUserByIdAsync(userId);
            if (targetUser == null)
            {
                LogAdminAction("UnlockUser", "User", userId, "NotFound");
                return NotFound();
            }

            await _adminService.UnlockUserAsync(userId);
            LogAdminAction("UnlockUser", "User", userId, "Succeeded");
            return RedirectAfterUserMutation(returnUrl, userId);
        }

        [HttpPost]
        [ValidateAntiForgeryToken]
        public async Task<IActionResult> DeleteUser(int userId, string? returnUrl = null)
        {
            var blockedResult = await ValidateUserMutationTargetAsync(userId, "DeleteUser");
            if (blockedResult != null) return blockedResult;

            await _adminService.DeleteUserAsync(userId);
            LogAdminAction("DeleteUser", "User", userId, "Succeeded");
            TempData["SuccessMessage"] = "✓ User account deleted.";
            return RedirectAfterUserMutation(returnUrl);
        }

        private IActionResult RedirectAfterUserMutation(string? returnUrl, int? userId = null)
        {
            if (!string.IsNullOrWhiteSpace(returnUrl) && Url.IsLocalUrl(returnUrl))
                return LocalRedirect(returnUrl);
            return userId.HasValue
                ? RedirectToAction(nameof(UserDetails), new { userId = userId.Value })
                : RedirectToAction(nameof(Users));
        }

        private async Task<IActionResult?> ValidateUserMutationTargetAsync(int targetUserId, string actionName)
        {
            if (!int.TryParse(User.FindFirstValue(ClaimTypes.NameIdentifier), out var currentAdminId))
            {
                LogAdminAction(actionName, "User", targetUserId, "Forbidden_MissingActor");
                return Forbid();
            }

            if (currentAdminId == targetUserId)
            {
                LogAdminAction(actionName, "User", targetUserId, "Forbidden_SelfTarget");
                return Forbid();
            }

            var targetUser = await _adminService.GetUserByIdAsync(targetUserId);
            if (targetUser == null)
            {
                LogAdminAction(actionName, "User", targetUserId, "NotFound");
                return NotFound();
            }

            if (await _adminService.IsAdministratorAsync(targetUserId))
            {
                LogAdminAction(actionName, "User", targetUserId, "Forbidden_AdminTarget");
                return Forbid();
            }

            return null;
        }

        private void LogAdminAction(string action, string targetType, int targetId, string result)
        {
            var actorId = User?.FindFirstValue(ClaimTypes.NameIdentifier) ?? "unknown";
            _logger.LogInformation(
                "AdminAudit ActorId={ActorId} Action={Action} TargetType={TargetType} TargetId={TargetId} Timestamp={Timestamp} Result={Result}",
                actorId, action, targetType, targetId, DateTime.Now, result);
        }

        // ==================== Analytics ====================
        public async Task<IActionResult> Analytics()
        {
            var stats = await _adminService.GetDashboardStatsAsync(topPostsCount: 10);
            ViewBag.Languages = await _gitHubService.GetLanguageMomentumAsync(DateTime.Today);
            return View(stats);
        }

        /// <summary>
        /// Manual trigger for the weekly digest (the same code the background worker runs on Monday
        /// 08:00). Users who already received a digest in the last 6 days are skipped.
        /// </summary>
        [HttpPost]
        [ValidateAntiForgeryToken]
        public async Task<IActionResult> SendWeeklyDigest()
        {
            var sent = await _digestService.SendWeeklyDigestsAsync(DateTime.Now);
            LogAdminAction("SendWeeklyDigest", "Digest", sent, "Succeeded");

            TempData["SuccessMessage"] = sent == 0
                ? "Weekly digest: nobody is due right now (everyone already received one this week)."
                : $"Weekly digest sent to {sent} user(s).";

            return RedirectToAction(nameof(Analytics));
        }

    }
}