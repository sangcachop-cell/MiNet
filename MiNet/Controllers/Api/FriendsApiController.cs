using Microsoft.AspNetCore.Authentication.JwtBearer;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using MiNet.Data.Dtos.Api;
using MiNet.Data.Helpers;
using MiNet.Data.Helpers.Constants;
using MiNet.Data.Models;
using MiNet.Data.Services;

namespace MiNet.Controllers.Api
{
    [Route("api/friends")]
    [Authorize(AuthenticationSchemes = JwtBearerDefaults.AuthenticationScheme, Roles = AppRoles.User)]
    public class FriendsApiController : BaseApiController
    {
        private readonly IFriendsService _friendsService;
        private readonly INotificationsService _notificationsService;

        public FriendsApiController(
            IFriendsService friendsService,
            INotificationsService notificationsService)
        {
            _friendsService = friendsService;
            _notificationsService = notificationsService;
        }

        [HttpGet]
        public async Task<ActionResult<List<FriendItemApiDto>>> GetFriends()
        {
            var userId = GetUserId();
            if (!userId.HasValue)
                return ApiProblem(StatusCodes.Status401Unauthorized, "Unauthorized", "Invalid user token.");

            var friendships = await _friendsService.GetFriendsAsync(userId.Value);
            var items = friendships.Select(f =>
            {
                var other = f.SenderId == userId.Value ? f.Receiver : f.Sender;
                return new FriendItemApiDto
                {
                    FriendshipId = f.Id,
                    Since = f.DateCreated,
                    User = MapUser(other)
                };
            }).ToList();

            return Ok(items);
        }

        [HttpGet("suggestions")]
        public async Task<ActionResult<List<SuggestedFriendApiDto>>> GetSuggestions()
        {
            var userId = GetUserId();
            if (!userId.HasValue)
                return ApiProblem(StatusCodes.Status401Unauthorized, "Unauthorized", "Invalid user token.");

            var suggested = await _friendsService.GetSuggestedFriendsAsync(userId.Value);
            var items = suggested
                .Select(s => new SuggestedFriendApiDto
                {
                    User = MapUser(s.User),
                    FriendsCount = s.FriendsCount,
                    SharedLanguages = s.SharedLanguages
                })
                .ToList();

            return Ok(items);
        }

        [HttpGet("requests")]
        public async Task<ActionResult<FriendsRequestsOverviewDto>> GetFriendRequests()
        {
            var userId = GetUserId();
            if (!userId.HasValue)
                return ApiProblem(StatusCodes.Status401Unauthorized, "Unauthorized", "Invalid user token.");

            var received = await _friendsService.GetReceivedFriendRequestAsync(userId.Value);
            var sent = await _friendsService.GetSentFriendRequestAsync(userId.Value);

            return Ok(new FriendsRequestsOverviewDto
            {
                Received = received.Select(MapRequest).ToList(),
                Sent = sent.Select(MapRequest).ToList()
            });
        }

        [HttpPost("requests")]
        public async Task<IActionResult> SendFriendRequest([FromBody] SendFriendRequestDto request)
        {
            var userId = GetUserId();
            if (!userId.HasValue)
                return ApiProblem(StatusCodes.Status401Unauthorized, "Unauthorized", "Invalid user token.");

            if (request.ReceiverId == userId.Value)
                return ApiProblem(StatusCodes.Status400BadRequest, "Bad Request", "You cannot send a friend request to yourself.");

            var targetStatus = await _friendsService.GetTargetStatusAsync(request.ReceiverId);
            if (targetStatus == FriendTargetStatus.Unavailable)
                return ApiProblem(StatusCodes.Status404NotFound, "Not Found", "Target user was not found.");

            if (targetStatus == FriendTargetStatus.Administrator)
                return ApiProblem(StatusCodes.Status403Forbidden, "Forbidden", "You cannot send friend requests to an administrator.");

            if (!await _friendsService.TrySendRequestAsync(userId.Value, request.ReceiverId))
            {
                targetStatus = await _friendsService.GetTargetStatusAsync(request.ReceiverId);
                if (targetStatus == FriendTargetStatus.Unavailable)
                    return ApiProblem(StatusCodes.Status404NotFound, "Not Found", "Target user was not found.");
                if (targetStatus == FriendTargetStatus.Administrator)
                    return ApiProblem(StatusCodes.Status403Forbidden, "Forbidden", "You cannot send friend requests to an administrator.");

                return ApiProblem(StatusCodes.Status409Conflict, "Conflict", "A friendship or pending request already exists.");
            }

            var userName = GetUserFullName() ?? "Someone";
            await _notificationsService.AddNewNotificationAsync(request.ReceiverId, NotificationType.FriendRequest, userName, null);

            var sent = await _friendsService.GetSentFriendRequestAsync(userId.Value);
            var created = sent
                .OrderByDescending(r => r.Id)
                .FirstOrDefault(r => r.ReceiverId == request.ReceiverId);

            return created != null
                ? StatusCode(StatusCodes.Status201Created, MapRequest(created))
                : StatusCode(StatusCodes.Status201Created);
        }

        [HttpPut("requests/{id:int}")]
        public async Task<ActionResult<FriendRequestApiDto>> UpdateFriendRequest(int id, [FromBody] UpdateFriendRequestDto request)
        {
            var userId = GetUserId();
            if (!userId.HasValue)
                return ApiProblem(StatusCodes.Status401Unauthorized, "Unauthorized", "Invalid user token.");

            var status = request.Status.Trim();
            if (status != FriendshipStatus.Accepted &&
                status != FriendshipStatus.Rejected &&
                status != FriendshipStatus.Canceled)
            {
                return ApiProblem(StatusCodes.Status400BadRequest, "Bad Request", "Status must be Accepted, Rejected, or Canceled.");
            }

            var existing = await _friendsService.GetFriendRequestByIdAsync(id);
            if (existing == null)
                return ApiProblem(StatusCodes.Status404NotFound, "Not Found", "Friend request was not found.");

            // Check participant authorization BEFORE status so third parties cannot probe request state
            if (status == FriendshipStatus.Canceled)
            {
                if (existing.SenderId != userId.Value)
                    return ApiProblem(StatusCodes.Status403Forbidden, "Forbidden", "Only the sender can cancel a friend request.");
            }
            else
            {
                if (existing.ReceiverId != userId.Value)
                    return ApiProblem(StatusCodes.Status403Forbidden, "Forbidden", "Only the receiver can accept or reject a friend request.");
            }

            if (existing.Status != FriendshipStatus.Pending)
                return ApiProblem(StatusCodes.Status409Conflict, "Conflict", "This friend request has already been processed.");

            if (status == FriendshipStatus.Accepted &&
                (existing.Sender == null || existing.Sender.IsDeleted || existing.Receiver == null || existing.Receiver.IsDeleted))
            {
                return ApiProblem(StatusCodes.Status409Conflict, "Conflict", "Cannot accept a friend request for a deleted user account.");
            }

            var transitioned = await _friendsService.TryTransitionPendingRequestAsync(id, status);
            if (!transitioned)
                return ApiProblem(StatusCodes.Status409Conflict, "Conflict", "This friend request has already been processed.");

            if (status == FriendshipStatus.Accepted)
            {
                var userName = GetUserFullName() ?? "Someone";
                await _notificationsService.AddNewNotificationAsync(existing.SenderId, NotificationType.FriendRequestApproved, userName, null);
            }

            var updated = await _friendsService.GetFriendRequestByIdAsync(id);
            if (updated == null)
                return ApiProblem(StatusCodes.Status404NotFound, "Not Found", "Friend request was not found.");

            return Ok(MapRequest(updated));
        }

        [HttpDelete("{friendshipId:int}")]
        public async Task<IActionResult> RemoveFriend(int friendshipId)
        {
            var userId = GetUserId();
            if (!userId.HasValue)
                return ApiProblem(StatusCodes.Status401Unauthorized, "Unauthorized", "Invalid user token.");

            var friendship = await _friendsService.GetFriendshipByIdAsync(friendshipId);
            if (friendship == null)
                return ApiProblem(StatusCodes.Status404NotFound, "Not Found", "Friendship was not found.");

            if (friendship.SenderId != userId.Value && friendship.ReceiverId != userId.Value)
                return ApiProblem(StatusCodes.Status403Forbidden, "Forbidden", "You can only remove your own friendships.");

            await _friendsService.RemoveFriendAsync(friendshipId);
            return NoContent();
        }

        private static UserBriefApiDto MapUser(User? user)
        {
            return new UserBriefApiDto
            {
                Id = user?.Id ?? 0,
                Name = user?.Name ?? string.Empty,
                UserName = PublicUserApiMapper.UserName(user?.UserName, user?.Email),
                ProfilePictureUrl = ApiUrlHelper.NormalizeRelativePath(user?.ProfilePictureUrl)
            };
        }

        private static FriendRequestApiDto MapRequest(FriendRequest request)
        {
            return new FriendRequestApiDto
            {
                Id = request.Id,
                Status = request.Status,
                DateCreated = request.DateCreated,
                DateUpdated = request.DateUpdated,
                Sender = MapUser(request.Sender),
                Receiver = MapUser(request.Receiver)
            };
        }
    }
}
