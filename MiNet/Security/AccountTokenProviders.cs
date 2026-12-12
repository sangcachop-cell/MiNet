using Microsoft.AspNetCore.DataProtection;
using Microsoft.AspNetCore.Identity;
using Microsoft.Extensions.Options;

namespace MiNet.Security;

public sealed class AccountPasswordResetTokenProviderOptions : DataProtectionTokenProviderOptions { }
public sealed class AccountEmailConfirmationTokenProviderOptions : DataProtectionTokenProviderOptions { }
public sealed class AccountSetPasswordTokenProviderOptions : DataProtectionTokenProviderOptions { }

public sealed class AccountPasswordResetTokenProvider<TUser> : DataProtectorTokenProvider<TUser> where TUser : class
{
    public AccountPasswordResetTokenProvider(
        IDataProtectionProvider dataProtectionProvider,
        IOptions<AccountPasswordResetTokenProviderOptions> options,
        ILogger<DataProtectorTokenProvider<TUser>> logger)
        : base(dataProtectionProvider, options, logger)
    {
    }
}

public sealed class AccountEmailConfirmationTokenProvider<TUser> : DataProtectorTokenProvider<TUser> where TUser : class
{
    public AccountEmailConfirmationTokenProvider(
        IDataProtectionProvider dataProtectionProvider,
        IOptions<AccountEmailConfirmationTokenProviderOptions> options,
        ILogger<DataProtectorTokenProvider<TUser>> logger)
        : base(dataProtectionProvider, options, logger)
    {
    }
}

public sealed class AccountSetPasswordTokenProvider<TUser> : DataProtectorTokenProvider<TUser> where TUser : class
{
    public AccountSetPasswordTokenProvider(
        IDataProtectionProvider dataProtectionProvider,
        IOptions<AccountSetPasswordTokenProviderOptions> options,
        ILogger<DataProtectorTokenProvider<TUser>> logger)
        : base(dataProtectionProvider, options, logger)
    {
    }
}
