using System.ComponentModel.DataAnnotations;
using System.Text.Json.Serialization;

namespace MiNet.Data.Dtos.Api;

[JsonUnmappedMemberHandling(JsonUnmappedMemberHandling.Disallow)]
public sealed class ReauthenticationRequestDto
{
    [MaxLength(256)]
    public string? CurrentPassword { get; set; }

    [MaxLength(128)]
    public string? ReauthenticationCode { get; set; }
}

[JsonUnmappedMemberHandling(JsonUnmappedMemberHandling.Disallow)]
public sealed class DeleteAccountRequestDto
{
    [Required]
    public ReauthenticationRequestDto Reauthentication { get; set; } = new();
}

[JsonUnmappedMemberHandling(JsonUnmappedMemberHandling.Disallow)]
public sealed class ForgotPasswordRequestDto
{
    [Required]
    [EmailAddress]
    [MaxLength(256)]
    public string Email { get; set; } = string.Empty;
}

[JsonUnmappedMemberHandling(JsonUnmappedMemberHandling.Disallow)]
public sealed class ResetPasswordRequestDto
{
    [Required]
    [EmailAddress]
    [MaxLength(256)]
    public string Email { get; set; } = string.Empty;

    [Required]
    [MaxLength(8192)]
    public string Token { get; set; } = string.Empty;

    [Required]
    [MaxLength(256)]
    public string NewPassword { get; set; } = string.Empty;

    [Required]
    [MaxLength(256)]
    public string ConfirmPassword { get; set; } = string.Empty;
}

[JsonUnmappedMemberHandling(JsonUnmappedMemberHandling.Disallow)]
public sealed class RequestEmailConfirmationRequestDto
{
    [Required]
    [EmailAddress]
    [MaxLength(256)]
    public string Email { get; set; } = string.Empty;
}

[JsonUnmappedMemberHandling(JsonUnmappedMemberHandling.Disallow)]
public sealed class ConfirmEmailRequestDto
{
    [Range(1, int.MaxValue)]
    public int UserId { get; set; }

    [Required]
    [MaxLength(8192)]
    public string Token { get; set; } = string.Empty;
}

[JsonUnmappedMemberHandling(JsonUnmappedMemberHandling.Disallow)]
public sealed class SetPasswordRequestDto
{
    [Required]
    [MaxLength(8192)]
    public string Token { get; set; } = string.Empty;

    [Required]
    [MaxLength(256)]
    public string NewPassword { get; set; } = string.Empty;

    [Required]
    [MaxLength(256)]
    public string ConfirmPassword { get; set; } = string.Empty;
}

public sealed class AcceptedOperationDto
{
    public string Message { get; set; } = string.Empty;
}

public sealed class LoginMethodProviderDto
{
    public string Provider { get; set; } = string.Empty;
    public string DisplayName { get; set; } = string.Empty;
}

public sealed class LoginMethodsApiDto
{
    public bool HasPassword { get; set; }
    public bool EmailConfirmed { get; set; }
    public List<LoginMethodProviderDto> ExternalProviders { get; set; } = new();
    public bool CanUnlinkGitHub { get; set; }
}

[JsonUnmappedMemberHandling(JsonUnmappedMemberHandling.Disallow)]
public sealed class StartAuthenticatedOAuthRequestDto
{
    [Required]
    [MaxLength(512)]
    public string RedirectUri { get; set; } = string.Empty;

    [Required]
    [MaxLength(128)]
    public string CodeChallenge { get; set; } = string.Empty;

    [MaxLength(16)]
    public string CodeChallengeMethod { get; set; } = "S256";

    [Required]
    [MaxLength(256)]
    public string State { get; set; } = string.Empty;

    public ReauthenticationRequestDto? Reauthentication { get; set; }
}

public sealed class StartAuthenticatedOAuthResponseDto
{
    public string AuthorizationUrl { get; set; } = string.Empty;
    public DateTime ExpiresAt { get; set; }
}

[JsonUnmappedMemberHandling(JsonUnmappedMemberHandling.Disallow)]
public sealed class CompleteAuthenticatedOAuthRequestDto
{
    [Required]
    [MaxLength(512)]
    public string Code { get; set; } = string.Empty;

    [Required]
    [MaxLength(512)]
    public string RedirectUri { get; set; } = string.Empty;

    [Required]
    [MaxLength(128)]
    public string CodeVerifier { get; set; } = string.Empty;

    [Required]
    [MaxLength(256)]
    public string State { get; set; } = string.Empty;
}

public sealed class ReauthenticationCodeResponseDto
{
    public string ReauthenticationCode { get; set; } = string.Empty;
    public string Purpose { get; set; } = string.Empty;
    public DateTime ExpiresAt { get; set; }
}
