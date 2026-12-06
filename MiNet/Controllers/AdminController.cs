using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using MiNet.ViewModels;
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

        public AdminController(IAdminService adminService,
            IGitHubService gitHubService, IDigestService digestService)
        {
            _adminService = adminService;
            _gitHubService = gitHubService;
            _digestService = digestService;
        }

        // ==================== Dashboard ====================
        public async Task<IActionResult> Index()
        {
            var dashboardStats = await _adminService.GetDashboardStatsAsync();
            return View(dashboardStats);
        }

        // ==================== Reported Posts ====================
        public async Task<IActionResult> ReportedPosts()
        {
            var reportedPosts = await _adminService.GetReportedPostsAsync();
            return View(reportedPosts);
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
            await _adminService.ApproveReportAsync(postId);
            TempData["SuccessMessage"] = "✓ Post deleted successfully.";
            return RedirectToAction("ReportedPosts");
        }

        [HttpPost]
        [ValidateAntiForgeryToken]
        public async Task<IActionResult> RejectReport(int postId)
        {
            await _adminService.RejectReportAsync(postId);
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
            var blockedResult = await ValidateUserMutationTargetAsync(userId);
            if (blockedResult != null) return blockedResult;

            await _adminService.LockUserAsync(userId);
            return RedirectAfterUserMutation(returnUrl, userId);
        }

        [HttpPost]
        [ValidateAntiForgeryToken]
        public async Task<IActionResult> UnlockUser(int userId, string? returnUrl = null)
        {
            await _adminService.UnlockUserAsync(userId);
            return RedirectAfterUserMutation(returnUrl, userId);
        }

        [HttpPost]
        [ValidateAntiForgeryToken]
        public async Task<IActionResult> DeleteUser(int userId, string? returnUrl = null)
        {
            var blockedResult = await ValidateUserMutationTargetAsync(userId);
            if (blockedResult != null) return blockedResult;

            await _adminService.DeleteUserAsync(userId);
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

        private async Task<IActionResult?> ValidateUserMutationTargetAsync(int targetUserId)
        {
            if (!int.TryParse(User.FindFirstValue(ClaimTypes.NameIdentifier), out var currentAdminId))
                return Forbid();

            if (currentAdminId == targetUserId)
                return Forbid();

            var targetUser = await _adminService.GetUserByIdAsync(targetUserId);
            if (targetUser == null)
                return NotFound();

            if (await _adminService.IsAdministratorAsync(targetUserId))
                return Forbid();

            return null;
        }

        // ==================== Analytics ====================
        public async Task<IActionResult> Analytics()
        {
            var stats = await _adminService.GetDashboardStatsAsync();
            stats.TopPosts = await _adminService.GetTopPostsAsync(10);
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

            TempData["SuccessMessage"] = sent == 0
                ? "Weekly digest: nobody is due right now (everyone already received one this week)."
                : $"Weekly digest sent to {sent} user(s).";

            return RedirectToAction(nameof(Analytics));
        }

    }
}