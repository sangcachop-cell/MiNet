using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Identity;
using Microsoft.AspNetCore.Mvc;
using MiNet.Data.Dtos.Api;
using MiNet.Data.Helpers.Constants;
using MiNet.Data.Models;
using MiNet.Data.Services;
using System.Security.Claims;

namespace MiNet.Controllers.Api
{
    [Route("api/auth")]
    public class AuthApiController : BaseApiController
    {
        private readonly UserManager<User> _userManager;
        private readonly SignInManager<User> _signInManager;
        private readonly IJwtTokenService _jwtTokenService;

        public AuthApiController(
            UserManager<User> userManager,
            SignInManager<User> signInManager,
            IJwtTokenService jwtTokenService)
        {
            _userManager = userManager;
            _signInManager = signInManager;
            _jwtTokenService = jwtTokenService;
        }

        [HttpPost("login")]
        [AllowAnonymous]
        public async Task<ActionResult<AuthResponseDto>> Login([FromBody] LoginRequestDto request)
        {
            var email = request.Email.Trim();
            var existingUser = await _userManager.FindByEmailAsync(email);
            if (existingUser == null)
                return ApiProblem(StatusCodes.Status401Unauthorized, "Unauthorized", "Incorrect email or password.");

            if (existingUser.IsDeleted)
                return ApiProblem(StatusCodes.Status403Forbidden, "Account Suspended", "Your account has been suspended. Please contact support for assistance.");

            if (await _userManager.IsLockedOutAsync(existingUser))
            {
                var lockoutEnd = await _userManager.GetLockoutEndDateAsync(existingUser);
                if (lockoutEnd.HasValue && (lockoutEnd.Value - DateTimeOffset.UtcNow).TotalDays > 365)
                {
                    return ApiProblem(
                        StatusCodes.Status403Forbidden,
                        "Account Locked",
                        "Your account has been locked by an administrator. Please contact support for assistance.");
                }

                return ApiProblem(
                    StatusCodes.Status423Locked,
                    "Account Temporarily Locked",
                    "Your account has been temporarily locked due to multiple failed login attempts.");
            }

            // CheckPasswordSignInAsync enforces lockout tracking without writing a Web MVC cookie
            var signInResult = await _signInManager.CheckPasswordSignInAsync(existingUser, request.Password, lockoutOnFailure: true);

            if (signInResult.IsLockedOut)
            {
                return ApiProblem(
                    StatusCodes.Status423Locked,
                    "Account Temporarily Locked",
                    "Your account has been temporarily locked due to multiple failed login attempts.");
            }

            if (signInResult.IsNotAllowed)
            {
                return ApiProblem(
                    StatusCodes.Status403Forbidden,
                    "Sign-In Not Allowed",
                    "Your account is not allowed to sign in. Please verify your email first.");
            }

            if (!signInResult.Succeeded)
                return ApiProblem(StatusCodes.Status401Unauthorized, "Unauthorized", "Incorrect email or password.");

            var existingClaims = await _userManager.GetClaimsAsync(existingUser);
            if (!existingClaims.Any(c => c.Type == CustomClaim.FullName))
                await _userManager.AddClaimAsync(existingUser, new Claim(CustomClaim.FullName, existingUser.Name ?? string.Empty));

            var roles = await _userManager.GetRolesAsync(existingUser);
            var response = await _jwtTokenService.IssueTokensAsync(existingUser, roles);
            return Ok(response);
        }

        [HttpPost("register")]
        [AllowAnonymous]
        public async Task<ActionResult<AuthResponseDto>> Register([FromBody] RegisterRequestDto request)
        {
            var email = request.Email.Trim();
            var existingUser = await _userManager.FindByEmailAsync(email);
            if (existingUser != null)
                return ApiProblem(StatusCodes.Status409Conflict, "Conflict", "Email already exists.");

            var newUser = new User
            {
                Name = $"{request.FirstName.Trim()} {request.LastName.Trim()}",
                Email = email,
                UserName = email
            };

            var createResult = await _userManager.CreateAsync(newUser, request.Password);
            if (!createResult.Succeeded)
            {
                if (createResult.Errors.Any(e =>
                    e.Code is "DuplicateEmail" or "DuplicateUserName"))
                {
                    return ApiProblem(StatusCodes.Status409Conflict, "Conflict", "Email already exists.");
                }

                var detail = string.Join(" ", createResult.Errors.Select(e => e.Description));
                return ApiProblem(StatusCodes.Status400BadRequest, "Registration Failed", detail);
            }

            var addRoleResult = await _userManager.AddToRoleAsync(newUser, AppRoles.User);
            if (!addRoleResult.Succeeded)
            {
                await _userManager.DeleteAsync(newUser);
                var detail = string.Join(" ", addRoleResult.Errors.Select(e => e.Description));
                return ApiProblem(StatusCodes.Status500InternalServerError, "Registration Failed", detail);
            }

            await _userManager.AddClaimAsync(newUser, new Claim(CustomClaim.FullName, newUser.Name));

            var roles = new List<string> { AppRoles.User };
            var response = await _jwtTokenService.IssueTokensAsync(newUser, roles);
            return StatusCode(StatusCodes.Status201Created, response);
        }

        [HttpPost("refresh")]
        [AllowAnonymous]
        public async Task<ActionResult<AuthResponseDto>> Refresh([FromBody] RefreshTokenRequestDto request)
        {
            var refreshed = await _jwtTokenService.RefreshTokensAsync(request.RefreshToken);
            if (refreshed == null)
                return ApiProblem(StatusCodes.Status401Unauthorized, "Unauthorized", "Invalid or expired refresh token.");

            return Ok(refreshed);
        }

        [HttpPost("logout")]
        public async Task<IActionResult> Logout([FromBody] LogoutRequestDto request)
        {
            var userId = GetUserId();
            if (!userId.HasValue)
                return ApiProblem(StatusCodes.Status401Unauthorized, "Unauthorized", "Invalid user token.");

            var revoked = await _jwtTokenService.RevokeRefreshTokenAsync(request.RefreshToken, userId.Value);
            if (!revoked)
                return ApiProblem(StatusCodes.Status404NotFound, "Not Found", "Refresh token was not found.");

            return NoContent();
        }
    }
}
