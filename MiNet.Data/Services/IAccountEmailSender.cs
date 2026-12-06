namespace MiNet.Data.Services;

public sealed record AccountEmailMessage(
    string ToEmail,
    string Subject,
    string TextBody,
    string Purpose,
    string? ActionUrl = null,
    string? EncodedToken = null,
    int? UserId = null);

public interface IAccountEmailSender
{
    bool IsConfigured { get; }
    Task SendAsync(AccountEmailMessage message, CancellationToken cancellationToken = default);
}
