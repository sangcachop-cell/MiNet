using Microsoft.AspNetCore.Mvc;
using MiNet.Data.Services;
using MiNet.ViewModels.Friends;
using System.Security.Claims;

namespace MiNet.ViewComponents
{
    public class SuggestedFriendsViewComponent : ViewComponent
    {
        private readonly IFriendsService _friendsService;
        public SuggestedFriendsViewComponent(IFriendsService friendsService)
        {
            _friendsService = friendsService;
        }

        public async Task<IViewComponentResult> InvokeAsync()
        {
            var loggedInUserId = ((ClaimsPrincipal)User).FindFirstValue(ClaimTypes.NameIdentifier);
            if (!int.TryParse(loggedInUserId, out var userId))
                return View(new List<UserWithFriendsCountVM>());

            var suggestedFriends = await _friendsService.GetSuggestedFriendsAsync(userId);
            var suggestedFriendsVM = suggestedFriends.Select(n => new UserWithFriendsCountVM()
            {
                UserId = n.User.Id,
                FullName = n.User.Name,
                ProfilePictureUrl = n.User.ProfilePictureUrl,
                FriendsCount = n.FriendsCount,
                SharedLanguages = n.SharedLanguages
            }).ToList();

            return View(suggestedFriendsVM);
        }
    }
}