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
        private readonly IUsableExternalSchemesProvider _usableExternalSchemesProvider;

        public SettingsController(IUsersService usersService, IFilesService filesService,
            IGitHubService gitHubService, UserManager<User> userManager, SignInManager<User> signInManager,
            IUsableExternalSchemesProvider usableExternalSchemesProvider)
        {
            _usersService = usersService;
            _filesService = filesService;
            _gitHubService = gitHubService;
            _userManager = userManager;
            _signInManager = signInManager;
            _usableExternalSchemesProvider = usableExternalSchemesProvider;
        }

        public async Task<IActionResult> Index()
        {
            var loggedInUser = await _userManager.GetUserAsync(User);
            if (loggedInUser == null) return RedirectToLogin();

            ViewBag.Languages = await _usersService.GetUserLanguagesAsync(loggedInUser.Id);
            ViewBag.HasPassword = await _userManager.HasPasswordAsync(loggedInUser);
            ViewBag.EmailConfirmed = loggedInUser.EmailConfirmed;
            ViewBag.UsableExternalProviders = await _usableExternalSchemesProvider.GetUsableSchemesAsync();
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
        public async Task<IActionResult> ConnectGitHub()
        {
            var loggedInUserId = GetUserId();
            if (loggedInUserId == null) return RedirectToLogin();

            var usableSchemes = await _usableExternalSchemesProvider.GetUsableSchemesAsync();
            if (!usableSchemes.Contains("GitHub"))
            {
                TempData["GitHubError"] = "GitHub OAuth is not configured on this server. You can still link by username below.";
                return RedirectToAction("Index");
            }

            var redirectUrl = Url.Action(nameof(GitHubCallback), "Settings");
            var properties = _signInManager.ConfigureExternalAuthenticationProperties(
                "GitHub",
                redirectUrl,
                loggedInUserId.Value.ToString(System.Globalization.CultureInfo.InvariantCulture));
            return Challenge(properties, "GitHub");
        }

        [HttpGet]
        public async Task<IActionResult> GitHubCallback()
        {
            var loggedInUserId = GetUserId();
            if (loggedInUserId == null) return RedirectToLogin();

            try
            {
                var info = await HttpContext.AuthenticateAsync(IdentityConstants.ExternalScheme);
                var principal = info?.Principal;
                if (info?.Succeeded != true || principal == null)
                {
                    TempData["GitHubError"] = "GitHub did not return a login. Try again, or link by username below.";
                    return RedirectToAction("Index");
                }

                string? rawProvider = null;
                info.Properties?.Items?.TryGetValue("LoginProvider", out rawProvider);
                if (!string.Equals(rawProvider, "GitHub", StringComparison.OrdinalIgnoreCase))
                {
                    TempData["GitHubError"] = "Invalid external authentication provider.";
                    return RedirectToAction("Index");
                }

                string? xsrfUserId = null;
                info.Properties?.Items?.TryGetValue("XsrfId", out xsrfUserId);
                if (!string.Equals(xsrfUserId, loggedInUserId.Value.ToString(System.Globalization.CultureInfo.InvariantCulture), StringComparison.Ordinal))
                {
                    TempData["GitHubError"] = "GitHub verification did not match your current session.";
                    return RedirectToAction("Index");
                }

                var login = principal.FindFirstValue("urn:github:login")
                            ?? principal.FindFirstValue(ClaimTypes.Name);

                if (string.IsNullOrWhiteSpace(login))
                {
                    TempData["GitHubError"] = "GitHub did not return a username.";
                    return RedirectToAction("Index");
                }

                long? githubId = long.TryParse(principal.FindFirstValue(ClaimTypes.NameIdentifier), out var parsedId)
                    ? parsedId
                    : null;

                // Block only if another user holds a verified OAuth claim; clear unverified metadata squatting.
                var owner = await _usersService.GetUserByGitHubLoginAsync(login);
                if (owner != null && owner.Id != loggedInUserId.Value)
                {
                    if (owner.GitHubId.HasValue)
                    {
                        TempData["GitHubError"] = $"GitHub account @{login} is already linked to another MiNet profile.";
                        return RedirectToAction("Index");
                    }
                    await _usersService.UnlinkGitHubAsync(owner.Id);
                }

                var result = await _gitHubService.GetUserLanguagesAsync(login);
                if (!string.IsNullOrWhiteSpace(result.Error))
                {
                    TempData["GitHubError"] = result.Error;
                    return RedirectToAction("Index");
                }

                await _usersService.UpdateGitHubProfileAsync(loggedInUserId.Value, result.Login!, githubId, result.Languages);

                var stack = string.Join(", ", result.Languages.Select(l => l.Language));
                TempData["GitHubOk"] = string.IsNullOrEmpty(stack)
                    ? $"Connected GitHub @{result.Login}."
                    : $"Connected GitHub @{result.Login} — stack: {stack}.";

                return RedirectToAction("Index");
            }
            finally
            {
                await HttpContext.SignOutAsync(IdentityConstants.ExternalScheme);
            }
        }

        [HttpPost]
        [ValidateAntiForgeryToken]
        [RequestSizeLimit(12 * 1024 * 1024)]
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

            if (!await _usersService.UpdateUserProfilePicture(loggedInUserId.Value, uploadedProfilePictureUrl))
            {
                await _filesService.DeleteUploadedImageAsync(uploadedProfilePictureUrl, Data.Helpers.Enums.ImageFileType.ProfilePicture);
                return RedirectToLogin();
            }

            return RedirectToAction("Index");
        }
    }
}
