using Microsoft.AspNetCore.Authentication;
using Microsoft.Extensions.Configuration;
using MiNet.Data.Services;

namespace MiNet.Security;

public sealed class UsableExternalSchemesProvider : IUsableExternalSchemesProvider
{
    private readonly IAuthenticationSchemeProvider _schemeProvider;
    private readonly IConfiguration _configuration;

    public UsableExternalSchemesProvider(
        IAuthenticationSchemeProvider schemeProvider,
        IConfiguration configuration)
    {
        _schemeProvider = schemeProvider;
        _configuration = configuration;
    }

    public static bool IsConfiguredCredential(string? value)
    {
        if (string.IsNullOrWhiteSpace(value))
            return false;

        var trimmed = value.Trim();
        return !string.Equals(trimmed, "YOUR_CLIENT_ID", StringComparison.OrdinalIgnoreCase) &&
               !string.Equals(trimmed, "YOUR_CLIENT_SECRET", StringComparison.OrdinalIgnoreCase);
    }

    public static bool IsProviderConfigured(IConfiguration configuration, string provider)
    {
        var clientId = configuration[$"Auth:{provider}:ClientId"];
        var clientSecret = configuration[$"Auth:{provider}:ClientSecret"];
        return IsConfiguredCredential(clientId) && IsConfiguredCredential(clientSecret);
    }

    public async Task<IReadOnlySet<string>> GetUsableSchemesAsync()
    {
        var schemes = await _schemeProvider.GetAllSchemesAsync();
        return schemes
            .Where(s => !string.IsNullOrWhiteSpace(s.DisplayName))
            .Where(s => s.Name is not ("Google" or "GitHub") || IsProviderConfigured(_configuration, s.Name))
            .Select(s => s.Name)
            .ToHashSet(StringComparer.OrdinalIgnoreCase);
    }
}
