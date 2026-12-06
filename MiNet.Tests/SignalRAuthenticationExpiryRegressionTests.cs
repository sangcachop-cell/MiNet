using System.IdentityModel.Tokens.Jwt;
using System.Net.WebSockets;
using System.Security.Claims;
using System.Text;
using System.Text.Json;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Options;
using Microsoft.IdentityModel.Tokens;
using MiNet.Data.Helpers;
using MiNet.Data.Helpers.Constants;
using MiNet.Data.Helpers.Options;
using MiNet.Tests.Infrastructure;

namespace MiNet.Tests;

[Collection(SqlIntegrationCollection.Name)]
[Trait("Category", "SqlIntegration")]
public sealed class SignalRAuthenticationExpiryRegressionTests(SqlAppFixture app)
{
    [Theory]
    [InlineData("/chatHub")]
    [InlineData("/notificationHub")]
    [InlineData("/callHub")]
    public async Task OpenWebSocketClosesAtJwtExpiryWhileUnexpiredControlRemainsUsable(string hubPath)
    {
        var actor = await app.CreateUserAsync();
        var stamp = await app.WithDbAsync(db => db.Users.Where(u => u.Id == actor.Id).Select(u => u.SecurityStamp).SingleAsync());
        Assert.False(string.IsNullOrWhiteSpace(stamp));
        var now = DateTime.Now;
        var expires = now.AddSeconds(4);
        using var timeout = new CancellationTokenSource(TimeSpan.FromSeconds(14));
        using var expiring = new HubSocket(await app.ConnectWebSocketAsync(hubPath,
            IssueToken(actor, stamp!, now, expires), timeout.Token));
        using var control = new HubSocket(await app.ConnectWebSocketAsync(hubPath,
            IssueToken(actor, stamp!, now, now.AddMinutes(1)), timeout.Token));
        await expiring.HandshakeAsync(timeout.Token);
        await control.HandshakeAsync(timeout.Token);
        await expiring.ProbeAsync("before-expiry", timeout.Token);

        // Real wall-clock expiry exercises the HTTP connection dispatcher and SignalR transport.
        // There is no mocked auth handler, fake clock, manual Abort, or account disable here.
        await expiring.WaitForServerCloseAsync(timeout.Token);
        Assert.True(DateTime.Now >= expires.AddSeconds(-1), "Connection closed before its JWT expired.");
        Assert.True(DateTime.Now < expires.AddSeconds(8), "Expired connection stayed open too long.");
        await control.ProbeAsync("after-other-token-expiry", timeout.Token);
    }

    private string IssueToken(TestAccount actor, string securityStamp, DateTime now, DateTime expires)
    {
        var options = app.Services.GetRequiredService<IOptions<JwtOptions>>().Value;
        var token = new JwtSecurityToken(options.Issuer, options.Audience,
            [new Claim(ClaimTypes.NameIdentifier, actor.Id.ToString()),
             new Claim(ClaimTypes.Name, actor.UserName),
             new Claim(ClaimTypes.Role, AppRoles.User),
             new Claim(CustomClaim.SecurityStampHash, SecurityStampFingerprint.Create(actor.Id, securityStamp))],
            now.AddMinutes(-1), expires,
            new SigningCredentials(new SymmetricSecurityKey(Encoding.UTF8.GetBytes(options.Key)),
                SecurityAlgorithms.HmacSha256));
        return new JwtSecurityTokenHandler().WriteToken(token);
    }

    private sealed class HubSocket(WebSocket socket) : IDisposable
    {
        private readonly Queue<JsonElement> _records = new();
        private string _pending = "";

        public async Task HandshakeAsync(CancellationToken ct)
        {
            await SendAsync("{\"protocol\":\"json\",\"version\":1}\u001e", ct);
            var reply = await ReadAsync(ct);
            Assert.True(reply.HasValue && reply.Value.ValueKind == JsonValueKind.Object);
            Assert.Empty(reply.Value.EnumerateObject());
        }

        public async Task ProbeAsync(string invocationId, CancellationToken ct)
        {
            // A missing method produces a completion error only after actual hub dispatch.
            await SendAsync(JsonSerializer.Serialize(new
            {
                type = 1, invocationId, target = "AuditMethodThatDoesNotExist", arguments = Array.Empty<object>()
            }) + '\u001e', ct);
            while (true)
            {
                var record = await ReadAsync(ct);
                Assert.True(record.HasValue, "Socket closed before the probe completed.");
                Assert.False(record.Value.TryGetProperty("type", out var closeType) && closeType.GetInt32() == 7,
                    "SignalR closed before the probe completed.");
                if (record.Value.TryGetProperty("invocationId", out var id) && id.GetString() == invocationId)
                {
                    Assert.Equal(3, record.Value.GetProperty("type").GetInt32());
                    Assert.True(record.Value.TryGetProperty("error", out _));
                    return;
                }
            }
        }

        public async Task WaitForServerCloseAsync(CancellationToken ct)
        {
            while (true)
            {
                var record = await ReadAsync(ct);
                if (!record.HasValue || record.Value.TryGetProperty("type", out var type) && type.GetInt32() == 7)
                    return;
            }
        }

        private async Task SendAsync(string text, CancellationToken ct) =>
            await socket.SendAsync(new ArraySegment<byte>(Encoding.UTF8.GetBytes(text)), WebSocketMessageType.Text, true, ct);

        private async Task<JsonElement?> ReadAsync(CancellationToken ct)
        {
            var buffer = new byte[8192];
            while (_records.Count == 0)
            {
                var result = await socket.ReceiveAsync(new ArraySegment<byte>(buffer), ct);
                if (result.MessageType == WebSocketMessageType.Close) return null;
                Assert.Equal(WebSocketMessageType.Text, result.MessageType);
                _pending += Encoding.UTF8.GetString(buffer, 0, result.Count);
                int separator;
                while ((separator = _pending.IndexOf('\u001e')) >= 0)
                {
                    using var document = JsonDocument.Parse(_pending[..separator]);
                    _records.Enqueue(document.RootElement.Clone());
                    _pending = _pending[(separator + 1)..];
                }
            }
            return _records.Dequeue();
        }

        public void Dispose() => socket.Dispose();
    }
}
