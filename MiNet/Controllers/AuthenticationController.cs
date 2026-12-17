using MiNet.Data.Dtos.Api;
using MiNet.Data.Helpers;
using MiNet.Data.Helpers.Constants;
using MiNet.Data.Models;
using MiNet.Data.Services;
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
        private readonly IAccountSecurityService _accountSecurityService;
        private readonly IProfileService _profileService;
        private readonly IUsableExternalSchemesProvider _usableExternalSchemesProvider;

        public AuthenticationController(
            UserManager<User> userManager,
            SignInManager<User> signInManager,
            IAccountSecurityService accountSecurityService,
            IProfileService profileService,
            IUsableExternalSchemesProvider usableExternalSchemesProvider)
        {
            _userManager = userManager;
            _signInManager = signInManager;
            _accountSecurityService = accountSecurityService;
            _profileService = profileService;
            _usableExternalSchemesProvider = usableExternalSchemesProvider;
        }

        public async Task<IActionResult> Login()
        {
            ViewBag.UsableExternalProviders = await _usableExternalSchemesProvider.GetUsableSchemesAsync();
            return View();
        }

        public async Task<IActionResult> Register()
        {
            ViewBag.UsableExternalProviders = await _usableExternalSchemesProvider.GetUsableSchemesAsync();
            return View();
        }

        [HttpPost]
        [ValidateAntiForgeryToken]
        public async Task<IActionResult> Login(LoginVM loginVM)
        {
            ViewBag.UsableExternalProviders = await _usableExternalSchemesProvider.GetUsableSchemesAsync();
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
            var result = await _signInManager.PasswordSignInAsync(userName, loginVM.Password, loginVM.RememberMe, true);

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
            ViewBag.UsableExternalProviders = await _usableExternalSchemesProvider.GetUsableSchemesAsync();
            if (!ModelState.IsValid)
                return View(registerVM);

            var trimmedFirst = registerVM.FirstName.Trim();
            var trimmedLast = registerVM.LastName.Trim();
            var trimmedEmail = registerVM.Email.Trim();

            var newUser = new User()
            {
                Name = $"{trimmedFirst} {trimmedLast}".Trim(),
                Email = trimmedEmail,
                UserName = trimmedEmail
            };

            var existingUser = await _userManager.FindByEmailAsync(trimmedEmail);
            if (existingUser != null)
            {
                ModelState.AddModelError("Email", "Email already exists");
                return View(registerVM);
            }

            var result = await _userManager.CreateAsync(newUser, registerVM.Password);

            if (result.Succeeded)
            {
                var roleResult = await _userManager.AddToRoleAsync(newUser, AppRoles.User);
                var claimResult = roleResult.Succeeded
                    ? await _userManager.AddClaimAsync(newUser, new Claim(CustomClaim.FullName, newUser.Name))
                    : IdentityResult.Failed();

                if (!roleResult.Succeeded || !claimResult.Succeeded)
                {
                    await _userManager.DeleteAsync(newUser);
                    ModelState.AddModelError("", "Unable to complete account setup. Please try again.");
                    return View(registerVM);
                }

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
            var loggedInUser = await _userManager.GetUserAsync(User);
            var stampHash = GetCookieSecurityStampHash(loggedInUser);
            if (loggedInUser == null || string.IsNullOrWhiteSpace(stampHash))
                return RedirectToAction("Login");

            TempData["ActiveTab"] = "Password";
            try
            {
                await _profileService.ChangePasswordAsync(loggedInUser.Id, stampHash, new MiNet.Data.Dtos.Api.ChangePasswordRequestDto
                {
                    CurrentPassword = updatePasswordVM.CurrentPassword ?? string.Empty,
                    NewPassword = updatePasswordVM.NewPassword ?? string.Empty,
                    ConfirmPassword = updatePasswordVM.ConfirmPassword ?? string.Empty
                });
                TempData["PasswordSuccess"] = "Password updated successfully";
                var refreshedUser = await _userManager.FindByIdAsync(loggedInUser.Id.ToString());
                if (refreshedUser != null)
                    await _signInManager.RefreshSignInAsync(refreshedUser);
            }
            catch (MiNet.Data.Services.ProfileServiceException error)
            {
                TempData["PasswordError"] = error.Message;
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

            TempData["ActiveTab"] = "Profile";
            try
            {
                await _profileService.UpdateProfileAsync(loggedInUser.Id, new UpdateProfileRequestDto
                {
                    Name = profileVM?.FullName ?? string.Empty,
                    UserName = profileVM?.UserName ?? string.Empty,
                    Bio = profileVM?.Bio
                });

                var refreshedUser = await _userManager.FindByIdAsync(loggedInUser.Id.ToString());
                if (refreshedUser != null)
                {
                    await SyncFullNameClaimAsync(refreshedUser);
                    await _signInManager.RefreshSignInAsync(refreshedUser);
                }

                TempData["UserProfileSuccess"] = "Profile updated successfully.";
            }
            catch (ProfileServiceException error)
            {
                TempData["UserProfileError"] = error.Message;
            }

            return RedirectToAction("Index", "Settings");
        }

        [HttpGet]
        [AllowAnonymous]
        public IActionResult ForgotPassword()
        {
            return View(new ForgotPasswordVM());
        }

        [HttpPost]
        [AllowAnonymous]
        [ValidateAntiForgeryToken]
        public async Task<IActionResult> ForgotPassword(ForgotPasswordVM model)
        {
            if (!ModelState.IsValid)
                return View(model);

            try
            {
                await _accountSecurityService.RequestPasswordResetAsync(new ForgotPasswordRequestDto
                {
                    Email = model.Email
                });
                TempData["ForgotPasswordSuccess"] = "If an eligible account exists for that email, recovery instructions have been sent.";
                return View(new ForgotPasswordVM());
            }
            catch (AccountSecurityException ex)
            {
                TempData["ForgotPasswordError"] = ex.Message;
                return View(model);
            }
        }

        [HttpGet]
        [AllowAnonymous]
        public IActionResult ResetPassword(string? email = null, string? token = null)
        {
            return View(new ResetPasswordVM
            {
                Email = email ?? string.Empty,
                Token = token ?? string.Empty
            });
        }

        [HttpPost]
        [AllowAnonymous]
        [ValidateAntiForgeryToken]
        public async Task<IActionResult> ResetPassword(ResetPasswordVM model)
        {
            if (!ModelState.IsValid)
                return View(model);

            try
            {
                await _accountSecurityService.ResetPasswordAsync(new ResetPasswordRequestDto
                {
                    Email = model.Email,
                    Token = model.Token,
                    NewPassword = model.NewPassword,
                    ConfirmPassword = model.ConfirmPassword
                });
                TempData["LoginSuccess"] = "Your password has been reset. You can now sign in.";
                return RedirectToAction(nameof(Login));
            }
            catch (AccountSecurityException ex)
            {
                TempData["ResetPasswordError"] = ex.Message;
                return View(model);
            }
        }

        [HttpGet]
        [AllowAnonymous]
        public async Task<IActionResult> ConfirmEmail(int userId, string token)
        {
            try
            {
                await _accountSecurityService.ConfirmEmailAsync(new ConfirmEmailRequestDto
                {
                    UserId = userId,
                    Token = token ?? string.Empty
                });

                if (User.Identity?.IsAuthenticated == true)
                {
                    TempData["ActiveTab"] = "Security";
                    TempData["SecuritySuccess"] = "Your email address has been confirmed.";
                    return RedirectToAction("Index", "Settings");
                }

                TempData["LoginSuccess"] = "Your email address has been confirmed. You can now sign in.";
                return RedirectToAction(nameof(Login));
            }
            catch (AccountSecurityException ex)
            {
                if (User.Identity?.IsAuthenticated == true)
                {
                    TempData["ActiveTab"] = "Security";
                    TempData["SecurityError"] = ex.Message;
                    return RedirectToAction("Index", "Settings");
                }

                TempData["LoginError"] = ex.Message;
                return RedirectToAction(nameof(Login));
            }
        }

        [HttpPost]
        [Authorize]
        [ValidateAntiForgeryToken]
        public async Task<IActionResult> ResendEmailConfirmation()
        {
            var loggedInUser = await _userManager.GetUserAsync(User);
            if (loggedInUser == null)
                return RedirectToAction(nameof(Login));

            TempData["ActiveTab"] = "Security";
            if (loggedInUser.EmailConfirmed)
            {
                TempData["SecuritySuccess"] = "Your email address is already confirmed.";
                return RedirectToAction("Index", "Settings");
            }

            try
            {
                await _accountSecurityService.RequestEmailConfirmationAsync(new RequestEmailConfirmationRequestDto
                {
                    Email = loggedInUser.Email ?? string.Empty
                });
                TempData["SecuritySuccess"] = "Confirmation instructions have been sent to your email.";
            }
            catch (AccountSecurityException ex)
            {
                TempData["SecurityError"] = ex.Message;
            }

            return RedirectToAction("Index", "Settings");
        }

        [HttpPost]
        [Authorize]
        [ValidateAntiForgeryToken]
        public async Task<IActionResult> RequestSetPassword()
        {
            var loggedInUser = await _userManager.GetUserAsync(User);
            var stampHash = GetCookieSecurityStampHash(loggedInUser);
            if (loggedInUser == null || string.IsNullOrWhiteSpace(stampHash))
                return RedirectToAction(nameof(Login));

            TempData["ActiveTab"] = "Security";
            try
            {
                await _accountSecurityService.RequestSetPasswordAsync(loggedInUser.Id, stampHash);
                TempData["SecuritySuccess"] = "A password setup token has been sent to your email.";
            }
            catch (AccountSecurityException ex)
            {
                TempData["SecurityError"] = ex.Message;
            }

            return RedirectToAction("Index", "Settings");
        }

        [HttpPost]
        [Authorize]
        [ValidateAntiForgeryToken]
        public async Task<IActionResult> SetPassword(string token, string newPassword, string confirmPassword)
        {
            var loggedInUser = await _userManager.GetUserAsync(User);
            var stampHash = GetCookieSecurityStampHash(loggedInUser);
            if (loggedInUser == null || string.IsNullOrWhiteSpace(stampHash))
                return RedirectToAction(nameof(Login));

            TempData["ActiveTab"] = "Security";
            try
            {
                await _accountSecurityService.SetPasswordAsync(loggedInUser.Id, stampHash, new SetPasswordRequestDto
                {
                    Token = token ?? string.Empty,
                    NewPassword = newPassword ?? string.Empty,
                    ConfirmPassword = confirmPassword ?? string.Empty
                });

                var refreshedUser = await _userManager.FindByIdAsync(loggedInUser.Id.ToString());
                if (refreshedUser != null)
                    await _signInManager.RefreshSignInAsync(refreshedUser);

                TempData["SecuritySuccess"] = "Password set successfully.";
            }
            catch (AccountSecurityException ex)
            {
                TempData["SecurityError"] = ex.Message;
            }

            return RedirectToAction("Index", "Settings");
        }

        [HttpPost]
        [Authorize]
        [ValidateAntiForgeryToken]
        public async Task<IActionResult> LogoutAllDevices()
        {
            var loggedInUser = await _userManager.GetUserAsync(User);
            var stampHash = GetCookieSecurityStampHash(loggedInUser);
            if (loggedInUser == null || string.IsNullOrWhiteSpace(stampHash))
                return RedirectToAction(nameof(Login));

            try
            {
                await _accountSecurityService.LogoutAllAsync(loggedInUser.Id, stampHash);
                await _signInManager.SignOutAsync();
                TempData["LoginSuccess"] = "You have been signed out of all devices.";
                return RedirectToAction(nameof(Login));
            }
            catch (AccountSecurityException ex)
            {
                TempData["ActiveTab"] = "Security";
                TempData["SecurityError"] = ex.Message;
                return RedirectToAction("Index", "Settings");
            }
        }

        [HttpPost]
        [Authorize]
        [ValidateAntiForgeryToken]
        public async Task<IActionResult> DeleteAccount(string? currentPassword = null)
        {
            var loggedInUser = await _userManager.GetUserAsync(User);
            var stampHash = GetCookieSecurityStampHash(loggedInUser);
            if (loggedInUser == null || string.IsNullOrWhiteSpace(stampHash))
                return RedirectToAction(nameof(Login));

            var hasPassword = await _userManager.HasPasswordAsync(loggedInUser);
            if (!hasPassword)
            {
                TempData["ActiveTab"] = "Security";
                TempData["SecurityError"] = "Please set an account password first before deleting your account.";
                return RedirectToAction("Index", "Settings");
            }

            if (string.IsNullOrWhiteSpace(currentPassword))
            {
                TempData["ActiveTab"] = "Security";
                TempData["SecurityError"] = "Please enter your current password to confirm account deletion.";
                return RedirectToAction("Index", "Settings");
            }

            try
            {
                await _accountSecurityService.DeleteAccountAsync(loggedInUser.Id, stampHash, new DeleteAccountRequestDto
                {
                    Reauthentication = new ReauthenticationRequestDto
                    {
                        CurrentPassword = currentPassword
                    }
                });

                await _signInManager.SignOutAsync();
                TempData["LoginSuccess"] = "Your account has been permanently deleted.";
                return RedirectToAction(nameof(Login));
            }
            catch (AccountSecurityException ex)
            {
                TempData["ActiveTab"] = "Security";
                TempData["SecurityError"] = ex.Message;
                return RedirectToAction("Index", "Settings");
            }
        }

        public async Task<IActionResult> ExternalLogin(string provider)
        {
            var normalizedProvider = NormalizeExternalProvider(provider);
            if (normalizedProvider == null)
                return RedirectToAction("Login");

            var usableSchemes = await _usableExternalSchemesProvider.GetUsableSchemesAsync();
            if (!usableSchemes.Contains(normalizedProvider))
            {
                TempData["LoginError"] = $"{normalizedProvider} sign-in is not configured on this server.";
                return RedirectToAction("Login");
            }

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

                        TempData["LoginError"] = "An account with this email already exists. Please sign in with your password and link your external provider separately.";
                        return RedirectToAction("Login");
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

        private string? GetCookieSecurityStampHash(User? user)
        {
            if (user == null)
                return null;
            var stampClaimType = _userManager.Options.ClaimsIdentity.SecurityStampClaimType;
            var cookieStamp = User.FindFirstValue(stampClaimType);
            if (string.IsNullOrWhiteSpace(cookieStamp))
                return null;
            return SecurityStampFingerprint.Create(user.Id, cookieStamp);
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
