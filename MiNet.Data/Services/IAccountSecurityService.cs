using MiNet.Data.Dtos.Api;

namespace MiNet.Data.Services;

public sealed class AccountSecurityException : Exception
{
    public int StatusCode { get; }
    public string Title { get; }

    public AccountSecurityException(int statusCode, string title, string message) : base(message)
    {
        StatusCode = statusCode;
        Title = title;
    }
}

public interface IAccountSecurityService
{
    Task<AuthResponseDto> LoginAsync(LoginRequestDto request);
    Task<AuthResponseDto> RegisterAsync(RegisterRequestDto request);
    Task LogoutAllAsync(int userId, string authenticatedStampHash);
    Task DeleteAccountAsync(int userId, string authenticatedStampHash, DeleteAccountRequestDto request);
    Task RequestPasswordResetAsync(ForgotPasswordRequestDto request);
    Task ResetPasswordAsync(ResetPasswordRequestDto request);
    Task RequestEmailConfirmationAsync(RequestEmailConfirmationRequestDto request);
    Task ConfirmEmailAsync(ConfirmEmailRequestDto request);
    Task RequestSetPasswordAsync(int userId, string authenticatedStampHash);
    Task SetPasswordAsync(int userId, string authenticatedStampHash, SetPasswordRequestDto request);
}
