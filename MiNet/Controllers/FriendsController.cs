using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Authorization;
using MiNet.Controllers.Base;
using MiNet.Data.Helpers.Constants;
using MiNet.Data.Services;
using MiNet.ViewModels.Friends;
using MiNet.Data.Models;
using Microsoft.AspNetCore.Identity;

namespace MiNet.Controllers
{
    [Authorize(Roles = AppRoles.User)]
    public class FriendsController : BaseController
    {
        public readonly IFriendsService _friendsService;
        private readonly INotificationsService _notificationsService;
        private readonly UserManager<User> _userManager;

        public FriendsController(IFriendsService friendsService, INotificationsService notificationsService, UserManager<User> userManager)
        {
            _friendsService = friendsService;
            _notificationsService = notificationsService;
            _userManager = userManager;
        }

        public async Task<IActionResult> Index()
        {
            var userId = GetUserId();
            if (!userId.HasValue) return RedirectToLogin();

            var friendsData = new FriendshipVM()
            {
                Friends = await _friendsService.GetFriendsAsync(userId.Value),
                FriendRequestsSent = await _sentFriendRequestsAsync(userId.Value),
                FriendRequestsReceived = await _friendsService.GetReceivedFriendRequestAsync(userId.Value)
            };
            
            // Get Admin IDs to hide interaction buttons in view
            var admins = await _userManager.GetUsersInRoleAsync(AppRoles.Admin);
            ViewBag.AdminIds = admins.Select(a => a.Id).ToList();

            return View(friendsData);
        }

        private async Task<List<FriendRequest>> _sentFriendRequestsAsync(int userId)
        {
             return await _friendsService.GetSentFriendRequestAsync(userId);
        }

        [HttpPost]
        [ValidateAntiForgeryToken]
        public async Task<IActionResult> SendFriendRequest(int receiverId)
        {
            var userId = GetUserId();
            var userName = GetUserFullName() ?? "Someone";
            if (!userId.HasValue) return RedirectToLogin();

            if (receiverId <= 0 || receiverId == userId.Value)
                return BadRequest();

            var receiver = await _userManager.FindByIdAsync(receiverId.ToString());
            if (receiver == null || receiver.IsDeleted || await _userManager.IsLockedOutAsync(receiver))
                return NotFound();

            // Protection: Users cannot send requests to Admins
            if (await _userManager.IsInRoleAsync(receiver, AppRoles.Admin))
                return Forbid();

            if (await _friendsService.AreFriendsOrPendingAsync(userId.Value, receiverId))
                return RedirectToAction("Index", "Home");

            await _friendsService.SendRequestAsync(userId.Value, receiverId);
            await _notificationsService.AddNewNotificationAsync(receiverId, NotificationType.FriendRequest, userName, null);

            return RedirectToAction("Index", "Home");
        }

        [HttpPost]
        [ValidateAntiForgeryToken]
        public async Task<IActionResult> UpdateFriendRequest(int requestId, string status)
        {
            var userId = GetUserId();
            var userName = GetUserFullName() ?? "Someone";
            if (!userId.HasValue) return RedirectToLogin();

            var normalizedStatus = status?.Trim();
            if (normalizedStatus != FriendshipStatus.Accepted &&
                normalizedStatus != FriendshipStatus.Rejected &&
                normalizedStatus != FriendshipStatus.Canceled)
            {
                return BadRequest();
            }

            var existing = await _friendsService.GetFriendRequestByIdAsync(requestId);
            if (existing == null)
                return NotFound();

            if (normalizedStatus == FriendshipStatus.Canceled)
            {
                if (existing.SenderId != userId.Value)
                    return Forbid();
            }
            else
            {
                if (existing.ReceiverId != userId.Value)
                    return Forbid();
            }

            if (existing.Status != FriendshipStatus.Pending)
                return RedirectToAction("Index");

            if (normalizedStatus == FriendshipStatus.Accepted &&
                (existing.Sender == null || existing.Sender.IsDeleted || existing.Receiver == null || existing.Receiver.IsDeleted))
            {
                return RedirectToAction("Index");
            }

            var transitioned = await _friendsService.TryTransitionPendingRequestAsync(requestId, normalizedStatus);
            if (transitioned && normalizedStatus == FriendshipStatus.Accepted)
                await _notificationsService.AddNewNotificationAsync(existing.SenderId, NotificationType.FriendRequestApproved, userName, null);

            return RedirectToAction("Index");
        }

        [HttpPost]
        [ValidateAntiForgeryToken]
        public async Task<IActionResult> RemoveFriend(int friendshipId)
        {
            var userId = GetUserId();
            if (!userId.HasValue) return RedirectToLogin();

            var friendship = await _friendsService.GetFriendshipByIdAsync(friendshipId);
            if (friendship == null)
                return NotFound();

            if (friendship.SenderId != userId.Value && friendship.ReceiverId != userId.Value)
                return Forbid();

            await _friendsService.RemoveFriendAsync(friendshipId);
            return RedirectToAction("Index");
        }
    }
}
