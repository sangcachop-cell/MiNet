using System.Security.Cryptography;
using System.Text;
using Microsoft.Extensions.Options;
using MiNet.Data.Helpers.Options;
using MiNet.Data.Services;

namespace MiNet.Tests;

public sealed class IceServerTests
{
    [Fact]
    public void NoTurnSecretReturnsOnlyValidDistinctStunUrls()
    {
        var service = new IceServerService(Options.Create(new IceServerOptions
        {
            StunUrls = ["stun:stun.example.invalid:3478", "STUN:stun.example.invalid:3478", "stuns:[2001:db8::1]:5349",
                "https://example.invalid", "stun:", "stun:user:password@example.invalid", "stun:example.invalid:0", "stun:example.invalid:99999"],
            TurnUrls = ["turn:relay.example.invalid:3478"]
        }));
        var entry = Assert.Single(service.GetForUser(1));
        Assert.Equal(2, entry.Urls.Count);
        Assert.Null(entry.Username);
        Assert.Null(entry.Credential);
    }

    [Theory]
    [InlineData(-1, 60)]
    [InlineData(300, 300)]
    [InlineData(10000, 3600)]
    public void TurnUsesUserBoundExpiringHmacAndNeverReturnsSharedSecret(int configuredTtl, int expectedTtl)
    {
        const string secret = "unit-test-only-random-secret-not-deployed-32-chars";
        var service = new IceServerService(Options.Create(new IceServerOptions
        {
            TurnUrls = ["turn:relay.example.invalid:3478?transport=udp", "turns:relay.example.invalid:5349?transport=tcp", "turn:embedded:secret@relay.example.invalid"],
            TurnSharedSecret = secret, TurnTtlSeconds = configuredTtl
        }));
        var before = DateTimeOffset.Now.ToUnixTimeSeconds();
        var entry = Assert.Single(service.GetForUser(7));
        var after = DateTimeOffset.Now.ToUnixTimeSeconds();
        Assert.Equal(2, entry.Urls.Count);
        Assert.Equal(expectedTtl, entry.CredentialTtlSeconds);
        Assert.EndsWith(":7", entry.Username);
        var expiry = long.Parse(entry.Username!.Split(':')[0]);
        Assert.InRange(expiry, before + expectedTtl, after + expectedTtl);
        using var hmac = new HMACSHA1(Encoding.UTF8.GetBytes(secret));
        Assert.Equal(Convert.ToBase64String(hmac.ComputeHash(Encoding.UTF8.GetBytes(entry.Username))), entry.Credential);
        Assert.DoesNotContain(secret, System.Text.Json.JsonSerializer.Serialize(entry));
        Assert.NotEqual(entry.Username, Assert.Single(service.GetForUser(8)).Username);
    }

    [Fact]
    public void RejectsInvalidUserId() => Assert.Throws<ArgumentOutOfRangeException>(() =>
        new IceServerService(Options.Create(new IceServerOptions())).GetForUser(0));
}
