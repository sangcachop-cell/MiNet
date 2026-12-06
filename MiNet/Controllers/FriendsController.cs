using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Authorization;
using MiNet.Controllers.Base;
using MiNet.Data.Helpers.Constants;
using MiNet.Data.Services;
using MiNet.ViewModels.Friends;
using MiNet.Data.Models;

namespace MiNet.Controllers
{
    [Authorize(Roles = AppRoles.User)]
    public class FriendsController : BaseController
    {
        public readonly IFriendsService _friendsService;
        private readonly INotificationsService _notificationsService;
        private readonly IUsersService _usersService;

        public FriendsController(IFriendsService friendsService, INotificationsService notificationsService, IUsersService usersService)
        {
            _friendsService = friendsService;
            _notificationsService = notificationsService;
            _usersService = usersService;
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
            


            return View(friendsData);
        }

        private async Task<List<FriendRequest>> _sentFriendRequestsAsync(int userId)
        {
             return await _friendsService.GetSentFriendRequestAsync(userId);
        }

        [HttpPost]
        [ValidateAntiForgeryToken]
        public async Task<IActionResult> SendFriendRequest(int receiverId, string? returnUrl = null)
        {
            var userId = GetUserId();
            var userName = await GetUserFullNameAsync(_usersService);
            if (!userId.HasValue) return RedirectToLogin();

            if (receiverId <= 0 || receiverId == userId.Value)
                return BadRequest();

            var targetStatus = await _friendsService.GetTargetStatusAsync(receiverId);
            if (targetStatus == FriendTargetStatus.Unavailable) return NotFound();
            if (targetStatus == FriendTargetStatus.Administrator) return Forbid();
            if (await _friendsService.TrySendRequestAsync(userId.Value, receiverId))
                await _notificationsService.AddNewNotificationAsync(receiverId, NotificationType.FriendRequest, userName, null);
            return RedirectAfterAction(returnUrl);

        }

        [HttpPost]
        [ValidateAntiForgeryToken]
        public async Task<IActionResult> UpdateFriendRequest(int requestId, string status, string? returnUrl = null)
        {
            var userId = GetUserId();
            var userName = await GetUserFullNameAsync(_usersService);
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
                return RedirectAfterAction(returnUrl);

            if (normalizedStatus == FriendshipStatus.Accepted &&
                (existing.Sender == null || existing.Sender.IsDeleted || existing.Receiver == null || existing.Receiver.IsDeleted))
            {
                return RedirectAfterAction(returnUrl);
            }

            var transitioned = await _friendsService.TryTransitionPendingRequestAsync(requestId, normalizedStatus);
            if (transitioned && normalizedStatus == FriendshipStatus.Accepted)
                await _notificationsService.AddNewNotificationAsync(existing.SenderId, NotificationType.FriendRequestApproved, userName, null);

            return RedirectAfterAction(returnUrl);
        }

        [HttpPost]
        [ValidateAntiForgeryToken]
        public async Task<IActionResult> RemoveFriend(int friendshipId, string? returnUrl = null)
        {
            var userId = GetUserId();
            if (!userId.HasValue) return RedirectToLogin();

            var friendship = await _friendsService.GetFriendshipByIdAsync(friendshipId);
            if (friendship == null)
                return NotFound();

            if (friendship.SenderId != userId.Value && friendship.ReceiverId != userId.Value)
                return Forbid();

            await _friendsService.RemoveFriendAsync(friendshipId);
            return RedirectAfterAction(returnUrl);
        }
        private IActionResult RedirectAfterAction(string? returnUrl = null)
        {
            if (!string.IsNullOrWhiteSpace(returnUrl) && Url.IsLocalUrl(returnUrl))
                return LocalRedirect(returnUrl);
            return RedirectToAction("Index");
        }
    }
}
