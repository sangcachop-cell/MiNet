using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using MiNet.Data.Dtos.Api;
using MiNet.Data.Services;

namespace MiNet.Controllers.Api
{
    [Route("api/auth")]
    public class AuthApiController : BaseApiController
    {
        private readonly IJwtTokenService _jwtTokenService;
        private readonly IAccountSecurityService _accountSecurityService;

        public AuthApiController(
            IJwtTokenService jwtTokenService,
            IAccountSecurityService accountSecurityService)
        {
            _jwtTokenService = jwtTokenService;
            _accountSecurityService = accountSecurityService;
        }

        [HttpPost("login")]
        [AllowAnonymous]
        public async Task<ActionResult<AuthResponseDto>> Login([FromBody] LoginRequestDto request)
        {
            try
            {
                return Ok(await _accountSecurityService.LoginAsync(request));
            }
            catch (AccountSecurityException ex)
            {
                return ApiProblem(ex.StatusCode, ex.Title, ex.Message);
            }
        }

        [HttpPost("register")]
        [AllowAnonymous]
        public async Task<ActionResult<AuthResponseDto>> Register([FromBody] RegisterRequestDto request)
        {
            try
            {
                var response = await _accountSecurityService.RegisterAsync(request);
                return StatusCode(StatusCodes.Status201Created, response);
            }
            catch (AccountSecurityException ex)
            {
                return ApiProblem(ex.StatusCode, ex.Title, ex.Message);
            }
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

        [HttpPost("logout-all")]
        public async Task<IActionResult> LogoutAll()
        {
            var userId = GetUserId();
            var stampHash = GetSecurityStampHash();
            if (!userId.HasValue || string.IsNullOrWhiteSpace(stampHash))
                return ApiProblem(StatusCodes.Status401Unauthorized, "Unauthorized", "Invalid user token.");

            try
            {
                await _accountSecurityService.LogoutAllAsync(userId.Value, stampHash);
                return NoContent();
            }
            catch (AccountSecurityException ex)
            {
                return ApiProblem(ex.StatusCode, ex.Title, ex.Message);
            }
        }

        [HttpPost("forgot-password")]
        [AllowAnonymous]
        public async Task<ActionResult<AcceptedOperationDto>> ForgotPassword([FromBody] ForgotPasswordRequestDto request)
        {
            try
            {
                await _accountSecurityService.RequestPasswordResetAsync(request);
                return Accepted(new AcceptedOperationDto
                {
                    Message = "If the account is eligible, recovery instructions will be sent."
                });
            }
            catch (AccountSecurityException ex)
            {
                return ApiProblem(ex.StatusCode, ex.Title, ex.Message);
            }
        }

        [HttpPost("reset-password")]
        [AllowAnonymous]
        public async Task<IActionResult> ResetPassword([FromBody] ResetPasswordRequestDto request)
        {
            try
            {
                await _accountSecurityService.ResetPasswordAsync(request);
                return NoContent();
            }
            catch (AccountSecurityException ex)
            {
                return ApiProblem(ex.StatusCode, ex.Title, ex.Message);
            }
        }

        [HttpPost("email/confirmation")]
        [AllowAnonymous]
        public async Task<ActionResult<AcceptedOperationDto>> RequestEmailConfirmation(
            [FromBody] RequestEmailConfirmationRequestDto request)
        {
            try
            {
                await _accountSecurityService.RequestEmailConfirmationAsync(request);
                return Accepted(new AcceptedOperationDto
                {
                    Message = "If the account is eligible, confirmation instructions will be sent."
                });
            }
            catch (AccountSecurityException ex)
            {
                return ApiProblem(ex.StatusCode, ex.Title, ex.Message);
            }
        }

        [HttpPost("confirm-email")]
        [AllowAnonymous]
        public async Task<IActionResult> ConfirmEmail([FromBody] ConfirmEmailRequestDto request)
        {
            try
            {
                await _accountSecurityService.ConfirmEmailAsync(request);
                return NoContent();
            }
            catch (AccountSecurityException ex)
            {
                return ApiProblem(ex.StatusCode, ex.Title, ex.Message);
            }
        }
    }
}
