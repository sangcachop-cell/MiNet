using System.Security.Cryptography;
using System.Text;
using Microsoft.Extensions.Options;
using MiNet.Data.Dtos.Api;
using MiNet.Data.Helpers.Options;

namespace MiNet.Data.Services
{
    public interface IIceServerService
    {
        IReadOnlyList<IceServerApiDto> GetForUser(int userId);
    }

    public sealed class IceServerService : IIceServerService
    {
        private readonly IceServerOptions _options;

        public IceServerService(IOptions<IceServerOptions> options) => _options = options.Value;

        public IReadOnlyList<IceServerApiDto> GetForUser(int userId)
        {
            if (userId <= 0) throw new ArgumentOutOfRangeException(nameof(userId));

            var result = new List<IceServerApiDto>();
            var stunUrls = _options.StunUrls.Where(IsStunUrl).Distinct(StringComparer.OrdinalIgnoreCase).ToList();
            if (stunUrls.Count > 0) result.Add(new IceServerApiDto { Urls = stunUrls });

            var turnUrls = _options.TurnUrls.Where(IsTurnUrl).Distinct(StringComparer.OrdinalIgnoreCase).ToList();
            if (turnUrls.Count == 0 || string.IsNullOrWhiteSpace(_options.TurnSharedSecret))
                return result;

            var ttl = Math.Clamp(_options.TurnTtlSeconds, 60, 3600);
            var expiry = DateTimeOffset.Now.AddSeconds(ttl).ToUnixTimeSeconds();
            var username = $"{expiry}:{userId}";
            using var hmac = new HMACSHA1(Encoding.UTF8.GetBytes(_options.TurnSharedSecret));
            var credential = Convert.ToBase64String(hmac.ComputeHash(Encoding.UTF8.GetBytes(username)));
            result.Add(new IceServerApiDto
            {
                Urls = turnUrls,
                Username = username,
                Credential = credential,
                CredentialTtlSeconds = ttl
            });
            return result;
        }

        private static bool IsStunUrl(string value) => IsIceUrl(value, turn: false);
        private static bool IsTurnUrl(string value) => IsIceUrl(value, turn: true);

        private static bool IsIceUrl(string value, bool turn)
        {
            if (string.IsNullOrWhiteSpace(value)) return false;
            var match = System.Text.RegularExpressions.Regex.Match(value,
                @"\A(?<scheme>stun|stuns|turn|turns):(?<host>\[[0-9a-f:]+\]|[a-z0-9][a-z0-9.-]*)(?::(?<port>\d{1,5}))?(?:\?transport=(?<transport>udp|tcp))?\z",
                System.Text.RegularExpressions.RegexOptions.IgnoreCase | System.Text.RegularExpressions.RegexOptions.CultureInvariant);
            if (!match.Success) return false;
            var scheme = match.Groups["scheme"].Value;
            if (scheme.StartsWith("turn", StringComparison.OrdinalIgnoreCase) != turn) return false;
            if (!turn && match.Groups["transport"].Success) return false;
            if (Uri.CheckHostName(match.Groups["host"].Value.Trim('[', ']')) == UriHostNameType.Unknown) return false;
            return !match.Groups["port"].Success || int.TryParse(match.Groups["port"].Value, out var port) && port is > 0 and <= 65535;
        }
    }
}
