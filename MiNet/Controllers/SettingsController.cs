using MiNet.Controllers.Base;
using MiNet.Data.Models;
using MiNet.Data.Services;
using MiNet.Data.Helpers.Constants;
using MiNet.ViewModels.Settings;
using Microsoft.AspNetCore.Authentication;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Identity;
using System.Security.Claims;

namespace MiNet.Controllers
{
    [Authorize(Roles = $"{AppRoles.User},{AppRoles.Admin}")]
    public class SettingsController : BaseController
    {
        private readonly IUsersService _usersService;
        private readonly IFilesService _filesService;
        private readonly IGitHubService _gitHubService;
        private readonly UserManager<User> _userManager;
        private readonly SignInManager<User> _signInManager;

        public SettingsController(IUsersService usersService, IFilesService filesService,
            IGitHubService gitHubService, UserManager<User> userManager, SignInManager<User> signInManager)
        {
            _usersService = usersService;
            _filesService = filesService;
            _gitHubService = gitHubService;
            _userManager = userManager;
            _signInManager = signInManager;
        }

        public async Task<IActionResult> Index()
        {
            var loggedInUser = await _userManager.GetUserAsync(User);
            if (loggedInUser == null) return RedirectToLogin();

            ViewBag.Languages = await _usersService.GetUserLanguagesAsync(loggedInUser.Id);
            return View(loggedInUser);
        }

        /// <summary>
        /// Links (or refreshes) the GitHub account by username, then derives the language stack
        /// from public repos. Username based on purpose: no OAuth app credentials required.
        /// </summary>
        [HttpPost]
        [ValidateAntiForgeryToken]
        public async Task<IActionResult> LinkGitHub(string githubLogin)
        {
            var loggedInUserId = GetUserId();
            if (loggedInUserId == null) return RedirectToLogin();

            var result = await _gitHubService.GetUserLanguagesAsync(githubLogin ?? string.Empty);

            if (!string.IsNullOrWhiteSpace(result.Error))
            {
                TempData["GitHubError"] = result.Error;
                return RedirectToAction("Index");
            }

            if (result.Languages.Count == 0)
            {
                TempData["GitHubError"] = $"No public repositories with a detectable language were found for '{result.Login}'.";
                return RedirectToAction("Index");
            }

            await _usersService.UpdateGitHubProfileAsync(loggedInUserId.Value, result.Login!, null, result.Languages);

            var stack = string.Join(", ", result.Languages.Select(l => l.Language));
            TempData["GitHubOk"] = $"Linked GitHub @{result.Login} — stack: {stack}.";
            return RedirectToAction("Index");
        }

        [HttpPost]
        [ValidateAntiForgeryToken]
        public async Task<IActionResult> UnlinkGitHub()
        {
            var loggedInUserId = GetUserId();
            if (loggedInUserId == null) return RedirectToLogin();

            await _usersService.UnlinkGitHubAsync(loggedInUserId.Value);
            TempData["GitHubOk"] = "GitHub account unlinked.";
            return RedirectToAction("Index");
        }

        // ==================== GitHub OAuth ====================

        [HttpGet]
        public IActionResult ConnectGitHub()
        {
            if (GetUserId() == null) return RedirectToLogin();

            var redirectUrl = Url.Action(nameof(GitHubCallback), "Settings");
            var properties = _signInManager.ConfigureExternalAuthenticationProperties("GitHub", redirectUrl);
            return Challenge(properties, "GitHub");
        }

        [HttpGet]
        public async Task<IActionResult> GitHubCallback()
        {
            var loggedInUserId = GetUserId();
            if (loggedInUserId == null) return RedirectToLogin();

            var info = await HttpContext.AuthenticateAsync(IdentityConstants.ExternalScheme);
            var principal = info?.Principal;
            if (principal == null)
            {
                TempData["GitHubError"] = "GitHub did not return a login. Try again, or link by username below.";
                return RedirectToAction("Index");
            }

            var login = principal.FindFirstValue("urn:github:login")
                        ?? principal.FindFirstValue(ClaimTypes.Name);

            if (string.IsNullOrWhiteSpace(login))
            {
                await HttpContext.SignOutAsync(IdentityConstants.ExternalScheme);
                TempData["GitHubError"] = "GitHub did not return a username.";
                return RedirectToAction("Index");
            }

            long? githubId = long.TryParse(principal.FindFirstValue(ClaimTypes.NameIdentifier), out var parsedId)
                ? parsedId
                : null;

            // A GitHub account can only be linked to one MiNet profile
            var owner = await _usersService.GetUserByGitHubLoginAsync(login);
            if (owner != null && owner.Id != loggedInUserId.Value)
            {
                await HttpContext.SignOutAsync(IdentityConstants.ExternalScheme);
                TempData["GitHubError"] = $"GitHub account @{login} is already linked to another MiNet profile.";
                return RedirectToAction("Index");
            }

            var result = await _gitHubService.GetUserLanguagesAsync(login);
            if (!string.IsNullOrWhiteSpace(result.Error))
            {
                await HttpContext.SignOutAsync(IdentityConstants.ExternalScheme);
                TempData["GitHubError"] = result.Error;
                return RedirectToAction("Index");
            }

            await _usersService.UpdateGitHubProfileAsync(loggedInUserId.Value, result.Login!, githubId, result.Languages);
            await HttpContext.SignOutAsync(IdentityConstants.ExternalScheme);

            var stack = string.Join(", ", result.Languages.Select(l => l.Language));
            TempData["GitHubOk"] = string.IsNullOrEmpty(stack)
                ? $"Connected GitHub @{result.Login}."
                : $"Connected GitHub @{result.Login} — stack: {stack}.";

            return RedirectToAction("Index");
        }

        [HttpPost]
        [ValidateAntiForgeryToken]
        public async Task<IActionResult> UpdateProfilePicture(UpdateProfilePictureVM profilePictureVM)
        {
            var loggedInUserId = GetUserId();
            if (loggedInUserId == null) return RedirectToLogin();

            if (profilePictureVM?.ProfilePictureImage == null || profilePictureVM.ProfilePictureImage.Length == 0)
            {
                TempData["UserProfileError"] = "Please select a profile picture image to upload.";
                TempData["ActiveTab"] = "Profile";
                return RedirectToAction("Index");
            }

            string uploadedProfilePictureUrl;
            try
            {
                uploadedProfilePictureUrl = await _filesService.UploadImageAsync(
                    profilePictureVM.ProfilePictureImage,
                    Data.Helpers.Enums.ImageFileType.ProfilePicture);
            }
            catch (ArgumentException ex)
            {
                TempData["UserProfileError"] = ex.Message;
                TempData["ActiveTab"] = "Profile";
                return RedirectToAction("Index");
            }

            if (string.IsNullOrWhiteSpace(uploadedProfilePictureUrl))
            {
                TempData["UserProfileError"] = "Profile picture upload failed. Please choose a valid image file.";
                TempData["ActiveTab"] = "Profile";
                return RedirectToAction("Index");
            }

            await _usersService.UpdateUserProfilePicture(loggedInUserId.Value, uploadedProfilePictureUrl);

            return RedirectToAction("Index");
        }
    }
}
