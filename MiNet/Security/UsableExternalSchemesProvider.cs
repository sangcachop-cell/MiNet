using Microsoft.AspNetCore.Authentication;
using MiNet.Data.Services;

namespace MiNet.Security;

public sealed class UsableExternalSchemesProvider : IUsableExternalSchemesProvider
{
    private readonly IAuthenticationSchemeProvider _schemeProvider;

    public UsableExternalSchemesProvider(IAuthenticationSchemeProvider schemeProvider)
    {
        _schemeProvider = schemeProvider;
    }

    public async Task<IReadOnlySet<string>> GetUsableSchemesAsync()
    {
        var schemes = await _schemeProvider.GetAllSchemesAsync();
        return schemes
            .Where(s => !string.IsNullOrWhiteSpace(s.DisplayName))
            .Select(s => s.Name)
            .ToHashSet(StringComparer.OrdinalIgnoreCase);
    }
}
