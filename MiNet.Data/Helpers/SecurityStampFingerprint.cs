using System.Globalization;
using System.Security.Cryptography;
using System.Text;
using Microsoft.IdentityModel.Tokens;

namespace MiNet.Data.Helpers;

public static class SecurityStampFingerprint
{
    private const int ExpectedLength = 43;

    public static string Create(int userId, string securityStamp)
    {
        if (userId <= 0)
            throw new ArgumentOutOfRangeException(nameof(userId));
        if (string.IsNullOrWhiteSpace(securityStamp))
            throw new ArgumentException("Security stamp is required.", nameof(securityStamp));

        var payload = $"MiNet:SecurityStamp:v1\0{userId.ToString(CultureInfo.InvariantCulture)}\0{securityStamp}";
        var hash = SHA256.HashData(Encoding.UTF8.GetBytes(payload));
        return Base64UrlEncoder.Encode(hash);
    }

    public static bool Matches(int userId, string? securityStamp, string? fingerprint)
    {
        if (userId <= 0 || string.IsNullOrWhiteSpace(securityStamp) || string.IsNullOrWhiteSpace(fingerprint))
            return false;

        if (fingerprint.Length != ExpectedLength)
            return false;

        var expected = Create(userId, securityStamp);
        var expectedBytes = Encoding.ASCII.GetBytes(expected);
        var actualBytes = Encoding.ASCII.GetBytes(fingerprint);
        return expectedBytes.Length == actualBytes.Length &&
               CryptographicOperations.FixedTimeEquals(expectedBytes, actualBytes);
    }
}
