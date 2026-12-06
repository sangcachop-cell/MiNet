using MiNet.Controllers.Base;
using MiNet.ViewModels;
using MiNet.Data.Models;
using MiNet.Data.Helpers.Constants;
using MiNet.Data.Services;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Authorization;

namespace MiNet.Controllers
{
    [Authorize(Roles = AppRoles.User)]
    public class NotificationsController : BaseController
    {
        private readonly INotificationsService _notificationsService;
        public NotificationsController(INotificationsService notificationsService)
        {
            _notificationsService = notificationsService;
        }

        public async Task<IActionResult> Index(int page = 1)
        {
            var userId = GetUserId();
            if (!userId.HasValue) return RedirectToLogin();
            var pagination = PaginationVM.Create(page, "Notifications");
            var result = await _notificationsService.GetNotificationsPageAsync(userId.Value, pagination.Skip, pagination.PageSize);
            pagination.TotalCount = result.TotalCount;
            ViewBag.Pagination = pagination;
            return View(result);
        }

        [HttpPost]
        [ValidateAntiForgeryToken]
        public async Task<IActionResult> MarkAllAsRead(int page = 1)
        {
            var userId = GetUserId();
            if (!userId.HasValue) return RedirectToLogin();
            await _notificationsService.MarkAllAsReadAsync(userId.Value);
            return RedirectToAction(nameof(Index), new { page = Math.Max(1, page) });
        }

        [HttpPost]
        [ValidateAntiForgeryToken]
        public async Task<IActionResult> Read(int notificationId, int page = 1)
        {
            var userId = GetUserId();
            if (!userId.HasValue) return RedirectToLogin();
            var notification = await _notificationsService.GetNotificationByIdAsync(notificationId);
            if (notification == null) return NotFound();
            if (notification.UserId != userId.Value) return Forbid();
            await _notificationsService.SetNotificationAsReadAsync(notificationId);
            return RedirectToAction(nameof(Index), new { page = Math.Max(1, page) });
        }

        [HttpGet]
        public async Task<IActionResult> GetCount()
        {
            var userId = GetUserId();
            if (!userId.HasValue) return RedirectToLogin();

            var count = await _notificationsService.GetUnreadNotificationsCountAsync(userId.Value);
            return Json(count);
        }

        public async Task<IActionResult> GetNotifications()
        {
            var userId = GetUserId();
            if (!userId.HasValue) return RedirectToLogin();

            var notifications = await _notificationsService.GetNotifications(userId.Value);
            return PartialView("Notifications/_Notifications", notifications);
        }

        [HttpPost]
        [ValidateAntiForgeryToken]
        public async Task<IActionResult> SetNotificationAsRead(int notificationId)
        {
            var userId = GetUserId();
            if (!userId.HasValue) return RedirectToLogin();

            var notif = await _notificationsService.GetNotificationByIdAsync(notificationId);
            if (notif == null) return NotFound();
            if (notif.UserId != userId.Value) return Forbid();

            await _notificationsService.SetNotificationAsReadAsync(notificationId);

            var notifications = await _notificationsService.GetNotifications(userId.Value);
            return PartialView("Notifications/_Notifications", notifications);
        }
    }
}
