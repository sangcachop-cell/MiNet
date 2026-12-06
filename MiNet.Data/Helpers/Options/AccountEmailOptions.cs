namespace MiNet.Data.Helpers.Options;

public sealed class AccountEmailOptions
{
    public const string SectionName = "AccountEmail";

    public bool Enabled { get; set; }
    public string SmtpHost { get; set; } = string.Empty;
    public int SmtpPort { get; set; } = 587;
    public bool EnableSsl { get; set; } = true;
    public string Username { get; set; } = string.Empty;
    public string Password { get; set; } = string.Empty;
    public string FromAddress { get; set; } = string.Empty;
    public string FromName { get; set; } = "MiNet";
}

public sealed class AccountRecoveryOptions
{
    public const string SectionName = "AccountRecovery";

    public string PublicBaseUrl { get; set; } = string.Empty;
    public int PasswordResetMinutes { get; set; } = 30;
    public int EmailConfirmationHours { get; set; } = 24;
    public int SetPasswordMinutes { get; set; } = 15;
    public int ReauthenticationMinutes { get; set; } = 5;
}
