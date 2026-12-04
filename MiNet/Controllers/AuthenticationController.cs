using MiNet.Data.Helpers.Constants;
using MiNet.Data.Models;
using MiNet.ViewModels.Authentication;
using MiNet.ViewModels.Settings;
using Microsoft.AspNetCore.Authentication;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Identity;
using Microsoft.AspNetCore.Mvc;
using System.Security.Claims;

namespace MiNet.Controllers
{
    public class AuthenticationController : Controller
    {
        private readonly UserManager<User> _userManager;
        private readonly SignInManager<User> _signInManager;

        public AuthenticationController(UserManager<User> userManager, 
            SignInManager<User> signInManager)
        {
            _userManager = userManager;
            _signInManager = signInManager;
        }

        public async Task<IActionResult> Login()
        {
            return View();
        }

        public async Task<IActionResult> Register()
        {
            return View();
        }

        [HttpPost]
        [ValidateAntiForgeryToken]
        public async Task<IActionResult> Login(LoginVM loginVM)
        {
            if (!ModelState.IsValid)
                return View(loginVM);

            var existingUser = await _userManager.FindByEmailAsync(loginVM.Email);
            if (existingUser == null)
            {
                TempData["LoginError"] = "Incorrect email or password. Please try again.";
                return View(loginVM);
            }

            // Check if the account has been suspended/deleted
            if (existingUser.IsDeleted)
            {
                TempData["LoginError"] = "Your account has been suspended. Please contact support for assistance.";
                return View(loginVM);
            }

            // Check if the account is locked out (before attempting sign-in)
            if (await _userManager.IsLockedOutAsync(existingUser))
            {
                var lockoutEnd = await _userManager.GetLockoutEndDateAsync(existingUser);
                SetLockoutTempData(lockoutEnd);
                return View(loginVM);
            }

            var userName = existingUser.UserName ?? existingUser.Email ?? string.Empty;
            var result = await _signInManager.PasswordSignInAsync(userName, loginVM.Password, false, true);

            if (result.Succeeded)
            {
                var existingUserClaims = await _userManager.GetClaimsAsync(existingUser);
                if (!existingUserClaims.Any(c => c.Type == CustomClaim.FullName))
                {
                    await _userManager.AddClaimAsync(existingUser, new Claim(CustomClaim.FullName, existingUser.Name ?? string.Empty));
                    await _signInManager.RefreshSignInAsync(existingUser);
                }

                if (await _userManager.IsInRoleAsync(existingUser, AppRoles.Admin))
                    return RedirectToAction("Index", "Admin");

                return RedirectToAction("Index", "Home");
            }

            if (result.IsLockedOut)
            {
                var lockoutEnd = await _userManager.GetLockoutEndDateAsync(existingUser);
                TempData["LoginError"] = "Your account has been temporarily locked due to multiple failed login attempts.";
                TempData["LoginErrorType"] = "auto-locked";
                if (lockoutEnd.HasValue)
                    TempData["LockoutEnd"] = lockoutEnd.Value.ToUniversalTime().ToString("o");
                return View(loginVM);
            }

            if (result.IsNotAllowed)
            {
                TempData["LoginError"] = "Your account is not allowed to sign in. Please verify your email first.";
                return View(loginVM);
            }

            // Wrong password — show remaining attempts
            var failedCount = await _userManager.GetAccessFailedCountAsync(existingUser);
            var maxAttempts = 5;
            var attemptsLeft = maxAttempts - failedCount;
            TempData["LoginError"] = "Incorrect email or password. Please try again.";
            TempData["AttemptsLeft"] = attemptsLeft;
            return View(loginVM);
        }

        [HttpPost]
        [ValidateAntiForgeryToken]
        public async Task<IActionResult> Register(RegisterVM registerVM)
        {
            if (!ModelState.IsValid)
                return View(registerVM);

            var newUser = new User()
            {
                Name = $"{registerVM.FirstName} {registerVM.LastName}",
                Email = registerVM.Email,
                UserName = registerVM.Email
            };

            var existingUser = await _userManager.FindByEmailAsync(registerVM.Email);
            if (existingUser != null)
            {
                ModelState.AddModelError("Email", "Email already exists");
                return View(registerVM);
            }


            var result = await _userManager.CreateAsync(newUser, registerVM.Password);

            if (result.Succeeded)
            {
                await _userManager.AddToRoleAsync(newUser, AppRoles.User);

                await _userManager.AddClaimAsync(newUser, new Claim(CustomClaim.FullName, newUser.Name));
                await _signInManager.SignInAsync(newUser, isPersistent: false);
                return RedirectToAction("Index", "Home");
            }

            foreach (var error in result.Errors)
            {
                ModelState.AddModelError("", error.Description);
            }

            return View(registerVM);
        }

        [HttpPost]
        [Authorize]
        [ValidateAntiForgeryToken]
        public async Task<IActionResult> UpdatePassword(UpdatePasswordVM updatePasswordVM)
        {
            if (updatePasswordVM.NewPassword != updatePasswordVM.ConfirmPassword)
            {
                TempData["PasswordError"] = "Passwords do not match";
                TempData["ActiveTab"] = "Password";

                return RedirectToAction("Index", "Settings");
            }

            var loggedInUser = await _userManager.GetUserAsync(User);
            if (loggedInUser == null)
                return RedirectToAction("Login");

            var currentPassword = updatePasswordVM.CurrentPassword ?? string.Empty;
            var newPassword = updatePasswordVM.NewPassword ?? string.Empty;
            var isCurrentPasswordValid = await _userManager.CheckPasswordAsync(loggedInUser, currentPassword);

            if (!isCurrentPasswordValid)
            {
                TempData["PasswordError"] = "Current password is invalid";
                TempData["ActiveTab"] = "Password";
                return RedirectToAction("Index", "Settings");
            }

            var result = await _userManager.ChangePasswordAsync(loggedInUser, currentPassword, newPassword);

            if (result.Succeeded)
            {
                TempData["PasswordSuccess"] = "Password updated successfully";
                TempData["ActiveTab"] = "Password";
                await _signInManager.RefreshSignInAsync(loggedInUser);
            }
            else
            {
                var errorMessage = string.Join(" ", result.Errors.Select(e => e.Description));
                TempData["PasswordError"] = string.IsNullOrWhiteSpace(errorMessage)
                    ? "Password could not be updated."
                    : errorMessage;
                TempData["ActiveTab"] = "Password";
            }

            return RedirectToAction("Index", "Settings");
        }

        [HttpPost]
        [Authorize]
        [ValidateAntiForgeryToken]
        public async Task<IActionResult> UpdateProfile(UpdateProfileVM profileVM)
        {
            var loggedInUser = await _userManager.GetUserAsync(User);
            if (loggedInUser == null)
                return RedirectToAction("Login");

            if (string.IsNullOrWhiteSpace(profileVM?.FullName) || string.IsNullOrWhiteSpace(profileVM?.UserName))
            {
                TempData["UserProfileError"] = "Full name and username are required.";
                TempData["ActiveTab"] = "Profile";
                return RedirectToAction("Index", "Settings");
            }

            loggedInUser.Name = profileVM.FullName.Trim();
            loggedInUser.UserName = profileVM.UserName.Trim();
            loggedInUser.Bio = profileVM.Bio?.Trim();

            var result = await _userManager.UpdateAsync(loggedInUser);
            if (!result.Succeeded)
            {
                TempData["UserProfileError"] = "User profile could not be updated";
                TempData["ActiveTab"] = "Profile";
            }
            else
            {
                await SyncFullNameClaimAsync(loggedInUser);
                await _signInManager.RefreshSignInAsync(loggedInUser);
            }

            return RedirectToAction("Index", "Settings");
        }

        public IActionResult ExternalLogin(string provider)
        {
            var normalizedProvider = NormalizeExternalProvider(provider);
            if (normalizedProvider == null)
                return RedirectToAction("Login");

            var redirectUrl = Url.Action("ExternalLoginCallback", "Authentication");
            var properties = _signInManager.ConfigureExternalAuthenticationProperties(normalizedProvider, redirectUrl);
            return Challenge(properties, normalizedProvider);
        }

        public async Task<IActionResult> ExternalLoginCallback()
        {
            try
            {
                var info = await HttpContext.AuthenticateAsync(IdentityConstants.ExternalScheme);
                if (info?.Succeeded != true || info.Principal == null)
                {
                    TempData["LoginError"] = "External authentication failed. Please try again.";
                    return RedirectToAction("Login");
                }

                string? rawProvider = null;
                info.Properties?.Items?.TryGetValue("LoginProvider", out rawProvider);
                rawProvider ??= info.Principal.Identity?.AuthenticationType;

                var provider = NormalizeExternalProvider(rawProvider);
                var providerKey = info.Principal.FindFirstValue(ClaimTypes.NameIdentifier)?.Trim();
                if (provider == null || string.IsNullOrWhiteSpace(providerKey))
                {
                    TempData["LoginError"] = "External login provider information was invalid.";
                    return RedirectToAction("Login");
                }

                // 1. Primary lookup via ASP.NET Core Identity UserLogins
                var user = await _userManager.FindByLoginAsync(provider, providerKey);

                if (user == null)
                {
                    // 2. Fallback lookup only by verified email
                    var email = string.Equals(provider, "GitHub", StringComparison.Ordinal)
                        ? info.Principal.FindFirstValue("urn:github:verified_email")?.Trim()
                        : info.Principal.FindFirstValue(ClaimTypes.Email)?.Trim();

                    if (string.IsNullOrWhiteSpace(email))
                    {
                        TempData["LoginError"] = string.Equals(provider, "GitHub", StringComparison.Ordinal)
                            ? "A verified primary email on your GitHub account is required to sign in."
                            : "Your external account did not provide a verified email address.";
                        return RedirectToAction("Login");
                    }

                    var existingByEmail = await _userManager.FindByEmailAsync(email);
                    if (existingByEmail != null)
                    {
                        if (existingByEmail.IsDeleted)
                        {
                            TempData["LoginError"] = "Your account has been suspended. Please contact support for assistance.";
                            return RedirectToAction("Login");
                        }

                        if (await _userManager.IsLockedOutAsync(existingByEmail))
                        {
                            SetLockoutTempData(await _userManager.GetLockoutEndDateAsync(existingByEmail));
                            return RedirectToAction("Login");
                        }

                        if (await _userManager.IsInRoleAsync(existingByEmail, AppRoles.Admin) || !existingByEmail.EmailConfirmed)
                        {
                            TempData["LoginError"] = "Automatic external login linking is not permitted for this account. Please sign in with your email and password.";
                            return RedirectToAction("Login");
                        }

                        var existingLogins = await _userManager.GetLoginsAsync(existingByEmail);
                        if (existingLogins.Any(l => string.Equals(l.LoginProvider, provider, StringComparison.OrdinalIgnoreCase)))
                        {
                            TempData["LoginError"] = $"This account is already linked to another {provider} login. Please sign in with your email and password.";
                            return RedirectToAction("Login");
                        }

                        var addLoginResult = await _userManager.AddLoginAsync(
                            existingByEmail,
                            new UserLoginInfo(provider, providerKey, provider));
                        if (!addLoginResult.Succeeded)
                        {
                            TempData["LoginError"] = "Could not link your external account. Please try signing in with your email and password.";
                            return RedirectToAction("Login");
                        }

                        user = existingByEmail;
                    }
                    else
                    {
                        var rawName = string.Equals(provider, "GitHub", StringComparison.Ordinal)
                            ? (info.Principal.FindFirstValue("urn:github:name") ?? info.Principal.FindFirstValue(ClaimTypes.Name))
                            : info.Principal.FindFirstValue(ClaimTypes.Name);

                        var displayName = !string.IsNullOrWhiteSpace(rawName)
                            ? rawName.Trim()
                            : email.Split('@')[0];

                        if (string.IsNullOrWhiteSpace(displayName))
                            displayName = "MiNet User";

                        var newUser = new User
                        {
                            Email = email,
                            UserName = email,
                            Name = displayName,
                            EmailConfirmed = true
                        };

                        var createResult = await _userManager.CreateAsync(newUser);
                        if (!createResult.Succeeded)
                        {
                            TempData["LoginError"] = "Could not create your account from external login. Please try again.";
                            return RedirectToAction("Login");
                        }

                        var roleResult = await _userManager.AddToRoleAsync(newUser, AppRoles.User);
                        if (!roleResult.Succeeded)
                        {
                            await _userManager.DeleteAsync(newUser);
                            TempData["LoginError"] = "Could not complete account registration. Please try again.";
                            return RedirectToAction("Login");
                        }

                        var claimResult = await _userManager.AddClaimAsync(newUser, new Claim(CustomClaim.FullName, newUser.Name));
                        if (!claimResult.Succeeded)
                        {
                            await _userManager.DeleteAsync(newUser);
                            TempData["LoginError"] = "Could not complete account registration. Please try again.";
                            return RedirectToAction("Login");
                        }

                        var loginResult = await _userManager.AddLoginAsync(
                            newUser,
                            new UserLoginInfo(provider, providerKey, provider));
                        if (!loginResult.Succeeded)
                        {
                            await _userManager.DeleteAsync(newUser);
                            TempData["LoginError"] = "Could not complete account registration. Please try again.";
                            return RedirectToAction("Login");
                        }

                        user = newUser;
                    }
                }

                if (user.IsDeleted)
                {
                    TempData["LoginError"] = "Your account has been suspended. Please contact support for assistance.";
                    return RedirectToAction("Login");
                }

                if (await _userManager.IsLockedOutAsync(user))
                {
                    SetLockoutTempData(await _userManager.GetLockoutEndDateAsync(user));
                    return RedirectToAction("Login");
                }

                var userClaims = await _userManager.GetClaimsAsync(user);
                if (!userClaims.Any(c => c.Type == CustomClaim.FullName))
                    await _userManager.AddClaimAsync(user, new Claim(CustomClaim.FullName, user.Name ?? string.Empty));

                await _signInManager.SignInAsync(user, isPersistent: false);

                if (await _userManager.IsInRoleAsync(user, AppRoles.Admin))
                    return RedirectToAction("Index", "Admin");

                return RedirectToAction("Index", "Home");
            }
            finally
            {
                await HttpContext.SignOutAsync(IdentityConstants.ExternalScheme);
            }
        }

        [HttpPost]
        [Authorize]
        [ValidateAntiForgeryToken]
        public async Task<IActionResult> Logout()
        {
            await _signInManager.SignOutAsync();
            return RedirectToAction("Login");
        }

        [HttpGet]
        [AllowAnonymous]
        public IActionResult AccessDenied()
        {
            Response.StatusCode = StatusCodes.Status403Forbidden;
            return View();
        }

        private async Task<bool> SyncFullNameClaimAsync(User user)
        {
            var fullName = user.Name ?? string.Empty;
            var existingClaims = (await _userManager.GetClaimsAsync(user))
                .Where(c => c.Type == CustomClaim.FullName)
                .ToList();

            if (existingClaims.Count == 1 && string.Equals(existingClaims[0].Value, fullName, StringComparison.Ordinal))
                return false;

            if (existingClaims.Count == 1)
            {
                await _userManager.ReplaceClaimAsync(user, existingClaims[0], new Claim(CustomClaim.FullName, fullName));
                return true;
            }

            if (existingClaims.Count > 1)
                await _userManager.RemoveClaimsAsync(user, existingClaims);

            await _userManager.AddClaimAsync(user, new Claim(CustomClaim.FullName, fullName));
            return true;
        }

        private static string? NormalizeExternalProvider(string? provider)
        {
            if (string.Equals(provider, "Google", StringComparison.OrdinalIgnoreCase))
                return "Google";
            if (string.Equals(provider, "GitHub", StringComparison.OrdinalIgnoreCase))
                return "GitHub";
            return null;
        }

        private void SetLockoutTempData(DateTimeOffset? lockoutEnd)
        {
            if (lockoutEnd.HasValue)
            {
                // Admin-locked accounts have lockout far in the future (100 years)
                var timeUntilUnlock = lockoutEnd.Value - DateTimeOffset.UtcNow;
                if (timeUntilUnlock.TotalDays > 365)
                {
                    TempData["LoginError"] = "Your account has been locked by an administrator. Please contact support for assistance.";
                    TempData["LoginErrorType"] = "admin-locked";
                }
                else
                {
                    TempData["LoginError"] = "Your account has been temporarily locked due to multiple failed login attempts.";
                    TempData["LoginErrorType"] = "auto-locked";
                    TempData["LockoutEnd"] = lockoutEnd.Value.ToUniversalTime().ToString("o");
                }
            }
            else
            {
                TempData["LoginError"] = "Your account is currently locked. Please contact support for assistance.";
            }
        }
    }
}
