using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Identity;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;
using MiNet.Data;
using MiNet.Data.Helpers.Constants;
using MiNet.Data.Models;
using MiNet.Data.Services;
using System.Threading.Tasks;

namespace MiNet.Controllers
{
    [Authorize(Roles = AppRoles.Admin)]
    public class AdminController : Controller
    {
        private readonly IAdminService _adminService;
        private readonly UserManager<User> _userManager;
        private readonly AppDbContext _context;
        private readonly IGitHubService _gitHubService;
        private readonly IDigestService _digestService;

        public AdminController(IAdminService adminService, UserManager<User> userManager, AppDbContext context,
            IGitHubService gitHubService, IDigestService digestService)
        {
            _adminService = adminService;
            _userManager = userManager;
            _context = context;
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
            var post = await _context.Posts
                .Include(p => p.User)
                .Include(p => p.Likes)
                .Include(p => p.Comments)
                .Include(p => p.Favorites)
                .FirstOrDefaultAsync(p => p.Id == postId);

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
        public async Task<IActionResult> Users()
        {
            var users = await _context.Users
                .Include(u => u.Posts) 
                .OrderByDescending(u => u.Id)
                .ToListAsync();
            return View(users);
        }

        public async Task<IActionResult> UserDetails(int userId)
        {
            var user = await _context.Users
                .Include(u => u.Posts)     
                .Include(u => u.Comments)   
                .Include(u => u.Likes)    
                .FirstOrDefaultAsync(u => u.Id == userId);

            if (user == null)
                return NotFound();

            return View(user);
        }

        [HttpPost]
        [ValidateAntiForgeryToken]
        public async Task<IActionResult> LockUser(int userId)
        {
            var blockedResult = await ValidateUserMutationTargetAsync(userId);
            if (blockedResult != null) return blockedResult;

            await _adminService.LockUserAsync(userId);
            return RedirectToAction("UserDetails", new { userId });
        }

        [HttpPost]
        [ValidateAntiForgeryToken]
        public async Task<IActionResult> UnlockUser(int userId)
        {
            await _adminService.UnlockUserAsync(userId);
            return RedirectToAction("UserDetails", new { userId });
        }

        [HttpPost]
        [ValidateAntiForgeryToken]
        public async Task<IActionResult> DeleteUser(int userId)
        {
            var blockedResult = await ValidateUserMutationTargetAsync(userId);
            if (blockedResult != null) return blockedResult;

            await _adminService.DeleteUserAsync(userId);
            TempData["SuccessMessage"] = "✓ User account and all associated data has been permanently deleted.";
            return RedirectToAction("Users");
        }

        private async Task<IActionResult?> ValidateUserMutationTargetAsync(int targetUserId)
        {
            if (!int.TryParse(_userManager.GetUserId(User), out var currentAdminId))
                return Forbid();

            if (currentAdminId == targetUserId)
                return Forbid();

            var targetUser = await _userManager.FindByIdAsync(targetUserId.ToString());
            if (targetUser == null)
                return NotFound();

            if (await _userManager.IsInRoleAsync(targetUser, AppRoles.Admin))
                return Forbid();

            return null;
        }

        // ==================== Analytics ====================
        public async Task<IActionResult> Analytics()
        {
            var stats = new
            {
                TotalUsers = await _adminService.GetTotalUsersCountAsync(),
                TotalPosts = await _adminService.GetTotalPostsCountAsync(),
                TotalReports = await _adminService.GetTotalReportsCountAsync(),
                TopPosts = await _adminService.GetTopPostsAsync(10)
            };
            ViewBag.stats = stats;
            ViewBag.Languages = await _gitHubService.GetLanguageMomentumAsync(DateTime.Today);
            return View();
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