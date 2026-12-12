using System.Net;
using System.Net.Mail;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;
using MiNet.Data.Helpers.Options;

namespace MiNet.Data.Services;

public sealed class SmtpAccountEmailSender : IAccountEmailSender
{
    private readonly AccountEmailOptions _options;
    private readonly ILogger<SmtpAccountEmailSender> _logger;

    public SmtpAccountEmailSender(
        IOptions<AccountEmailOptions> options,
        ILogger<SmtpAccountEmailSender> logger)
    {
        _options = options.Value;
        _logger = logger;
    }

    public bool IsConfigured =>
        _options.Enabled &&
        !string.IsNullOrWhiteSpace(_options.SmtpHost) &&
        _options.SmtpPort > 0 &&
        !string.IsNullOrWhiteSpace(_options.FromAddress);

    public async Task SendAsync(AccountEmailMessage message, CancellationToken cancellationToken = default)
    {
        if (!IsConfigured)
            throw new InvalidOperationException("Account email delivery is not configured.");

        using var mail = new MailMessage
        {
            From = new MailAddress(_options.FromAddress.Trim(), _options.FromName.Trim()),
            Subject = message.Subject,
            Body = message.TextBody,
            IsBodyHtml = false
        };
        mail.To.Add(message.ToEmail);

        using var client = new SmtpClient(_options.SmtpHost.Trim(), _options.SmtpPort)
        {
            EnableSsl = _options.EnableSsl,
            Timeout = 10000
        };
        if (!string.IsNullOrWhiteSpace(_options.Username))
        {
            client.Credentials = new NetworkCredential(_options.Username, _options.Password);
        }

        try
        {
            await client.SendMailAsync(mail, cancellationToken);
            _logger.LogInformation("Dispatched account security email for purpose {Purpose}.", message.Purpose);
        }
        catch (Exception ex)
        {
            _logger.LogWarning(ex, "Account security email delivery failed for purpose {Purpose}.", message.Purpose);
            throw;
        }
    }
}
