using System.IdentityModel.Tokens.Jwt;
using System.Net;
using System.Net.Http.Headers;
using System.Net.Http.Json;
using System.Net.WebSockets;
using System.Security.Claims;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using Microsoft.AspNetCore.Identity;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Options;
using Microsoft.IdentityModel.Tokens;
using MiNet.Data;
using MiNet.Data.Dtos.Api;
using MiNet.Data.Helpers;
using MiNet.Data.Helpers.Constants;
using MiNet.Data.Helpers.Options;
using MiNet.Data.Models;
using MiNet.Data.Services;
using MiNet.Tests.Infrastructure;

namespace MiNet.Tests;

[Collection(SqlIntegrationCollection.Name)]
[Trait("Category", "SqlIntegration")]
public sealed class AccountSecurityRegressionTests(SqlAppFixture app)
{
    [Fact]
    public async Task JwtIncludesHashedStampClaimAndRejectsMissingTamperedOrDuplicateClaims()
    {
        var user = await app.CreateUserAsync();
        var auth = await app.LoginAsync(user);
        var rawStamp = await app.WithDbAsync(db => db.Users
            .Where(u => u.Id == user.Id)
            .Select(u => u.SecurityStamp)
            .SingleAsync());

        var handler = new JwtSecurityTokenHandler();
        var jwt = handler.ReadJwtToken(auth.AccessToken);
        var sst = Assert.Single(jwt.Claims, c => c.Type == CustomClaim.SecurityStampHash).Value;
        Assert.NotEqual(rawStamp, sst);
        Assert.True(SecurityStampFingerprint.Matches(user.Id, rawStamp, sst));

        var options = app.Services.GetRequiredService<IOptions<JwtOptions>>().Value;
        var key = new SymmetricSecurityKey(Encoding.UTF8.GetBytes(options.Key));
        var creds = new SigningCredentials(key, SecurityAlgorithms.HmacSha256);

        string SignClaims(params Claim[] claims) => handler.WriteToken(new JwtSecurityToken(
            options.Issuer,
            options.Audience,
            claims,
            DateTime.Now.AddMinutes(-1),
            DateTime.Now.AddMinutes(5),
            creds));

        var missingStamp = SignClaims(
            new Claim(ClaimTypes.NameIdentifier, user.Id.ToString()),
            new Claim(ClaimTypes.Name, user.UserName),
            new Claim(ClaimTypes.Role, AppRoles.User));
        var tamperedStamp = SignClaims(
            new Claim(ClaimTypes.NameIdentifier, user.Id.ToString()),
            new Claim(ClaimTypes.Name, user.UserName),
            new Claim(ClaimTypes.Role, AppRoles.User),
            new Claim(CustomClaim.SecurityStampHash, new string('A', 43)));
        var duplicateStamp = SignClaims(
            new Claim(ClaimTypes.NameIdentifier, user.Id.ToString()),
            new Claim(ClaimTypes.Name, user.UserName),
            new Claim(ClaimTypes.Role, AppRoles.User),
            new Claim(CustomClaim.SecurityStampHash, sst),
            new Claim(CustomClaim.SecurityStampHash, sst));

        foreach (var badToken in new[] { missingStamp, tamperedStamp, duplicateStamp })
        {
            using var client = app.CreateClient();
            client.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer", badToken);
            using var res = await client.GetAsync("/api/me");
            await ContractAssertions.ProblemAsync(res, HttpStatusCode.Unauthorized);
        }
    }

    [Fact]
    public async Task LogoutAllRevokesAllSessionsDevicesAndActiveHubConnections()
    {
        var user = await app.CreateUserAsync();
        var authA = await app.LoginAsync(user);
        var authB = await app.LoginAsync(user);

        using var clientA = app.CreateClient();
        clientA.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer", authA.AccessToken);
        using var clientB = app.CreateClient();
        clientB.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer", authB.AccessToken);

        using var regDevice = await clientA.PostAsJsonAsync("/api/devices/register", new
        {
            Token = "fcm-logout-all-device-" + Guid.NewGuid().ToString("N"),
            Platform = "android",
            DeviceName = "Pixel",
            RegistrationSequence = 1L
        });
        await ContractAssertions.StatusAsync(regDevice, HttpStatusCode.OK);

        using var timeout = new CancellationTokenSource(TimeSpan.FromSeconds(15));
        using var chatSocket = await ConnectAndHandshakeAsync("/chatHub", authB.AccessToken, timeout.Token);

        using var logoutAll = await clientA.PostAsync("/api/auth/logout-all", null);
        await ContractAssertions.StatusAsync(logoutAll, HttpStatusCode.NoContent);

        // Both old access tokens and both old refresh tokens must fail immediately.
        await ContractAssertions.ProblemAsync(await clientA.GetAsync("/api/me"), HttpStatusCode.Unauthorized);
        await ContractAssertions.ProblemAsync(await clientB.GetAsync("/api/me"), HttpStatusCode.Unauthorized);
        await ContractAssertions.ProblemAsync(await clientA.PostAsJsonAsync("/api/auth/refresh", new { authA.RefreshToken }), HttpStatusCode.Unauthorized);
        await ContractAssertions.ProblemAsync(await clientB.PostAsJsonAsync("/api/auth/refresh", new { authB.RefreshToken }), HttpStatusCode.Unauthorized);

        Assert.False(await app.WithDbAsync(db => db.DeviceTokens.AnyAsync(d => d.UserId == user.Id)));

        // Active SignalR socket opened before logout-all must close or fail invocation.
        await AssertSocketAbortedOrClosedAsync(chatSocket, timeout.Token);

        // Fresh login must work normally.
        var fresh = await app.LoginAsync(user);
        using var clientFresh = app.CreateClient();
        clientFresh.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer", fresh.AccessToken);
        await ContractAssertions.StatusAsync(await clientFresh.GetAsync("/api/me"), HttpStatusCode.OK);
    }

    [Fact]
    public async Task DeleteAccountRequiresReauthRejectsForeignPayloadAndAnonymizesData()
    {
        var actor = await app.CreateUserAsync();
        var other = await app.CreateUserAsync();
        var postId = await app.SeedPostAsync(actor.Id, "Post to be anonymized");
        var auth = await app.LoginAsync(actor);

        using var client = app.CreateClient();
        client.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer", auth.AccessToken);

        // Foreign / unmapped fields rejected (400) and wrong password rejected (403).
        using var foreignPayload = await client.SendAsync(new HttpRequestMessage(HttpMethod.Delete, "/api/me")
        {
            Content = JsonContent.Create(new
            {
                UserId = other.Id,
                Reauthentication = new { CurrentPassword = actor.Password }
            })
        });
        await ContractAssertions.ProblemAsync(foreignPayload, HttpStatusCode.BadRequest);

        using var wrongPass = await client.SendAsync(new HttpRequestMessage(HttpMethod.Delete, "/api/me")
        {
            Content = JsonContent.Create(new
            {
                Reauthentication = new { CurrentPassword = "WrongPassword@123!" }
            })
        });
        await ContractAssertions.ProblemAsync(wrongPass, HttpStatusCode.Forbidden);

        // Valid deletion succeeds (204) and anonymizes actor while leaving other untouched.
        using var validDelete = await client.SendAsync(new HttpRequestMessage(HttpMethod.Delete, "/api/me")
        {
            Content = JsonContent.Create(new
            {
                Reauthentication = new { CurrentPassword = actor.Password }
            })
        });
        await ContractAssertions.StatusAsync(validDelete, HttpStatusCode.NoContent);

        await ContractAssertions.ProblemAsync(await client.GetAsync("/api/me"), HttpStatusCode.Unauthorized);
        await ContractAssertions.ProblemAsync(await client.PostAsJsonAsync("/api/auth/login", new { actor.Email, actor.Password }), HttpStatusCode.Unauthorized);
        await ContractAssertions.ProblemAsync(await client.PostAsJsonAsync("/api/auth/refresh", new { auth.RefreshToken }), HttpStatusCode.Unauthorized);

        await app.WithDbAsync(async db =>
        {
            var deletedUser = await db.Users.AsNoTracking().SingleAsync(u => u.Id == actor.Id);
            Assert.True(deletedUser.IsDeleted);
            Assert.Equal("User unavailable", deletedUser.Name);
            Assert.Null(deletedUser.Email);
            Assert.Null(deletedUser.PasswordHash);
            Assert.StartsWith($"deleted-{actor.Id}-", deletedUser.UserName);

            var deletedPost = await db.Posts.AsNoTracking().SingleAsync(p => p.Id == postId);
            Assert.True(deletedPost.IsDeleted);
            Assert.Equal(string.Empty, deletedPost.Content);

            var untouchedOther = await db.Users.AsNoTracking().SingleAsync(u => u.Id == other.Id);
            Assert.False(untouchedOther.IsDeleted);
            Assert.Equal(other.Email, untouchedOther.Email);
        });
    }

    [Fact]
    public async Task RecoveryEmailAndSetPasswordWorkWithVerifiedEmailAndRejectExternalReset()
    {
        var passwordUser = await app.CreateUserAsync();
        var externalEmail = $"ext-{Guid.NewGuid():N}@example.invalid";
        int externalUserId = 0;

        await app.WithUserManagerAsync(async manager =>
        {
            var ext = new User
            {
                Name = "External Only",
                Email = externalEmail,
                UserName = externalEmail,
                EmailConfirmed = true,
                LockoutEnabled = true
            };
            Assert.True((await manager.CreateAsync(ext)).Succeeded);
            Assert.True((await manager.AddToRoleAsync(ext, AppRoles.User)).Succeeded);
            Assert.True((await manager.AddLoginAsync(ext, new UserLoginInfo("GitHub", "ext-gh-" + ext.Id, "GitHub"))).Succeeded);
            externalUserId = ext.Id;
        });

        using var anon = app.CreateClient();
        while (app.EmailSender.Messages.TryDequeue(out _)) { }

        // Uniform 503 when email delivery is unconfigured.
        app.EmailSender.IsConfigured = false;
        try
        {
            await ContractAssertions.ProblemAsync(
                await anon.PostAsJsonAsync("/api/auth/forgot-password", new { Email = passwordUser.Email }),
                HttpStatusCode.ServiceUnavailable);
            await ContractAssertions.ProblemAsync(
                await anon.PostAsJsonAsync("/api/auth/forgot-password", new { Email = "unknown@example.invalid" }),
                HttpStatusCode.ServiceUnavailable);
        }
        finally
        {
            app.EmailSender.IsConfigured = true;
        }

        // Generic 202 for unknown and external-only accounts without sending reset emails.
        await ContractAssertions.StatusAsync(
            await anon.PostAsJsonAsync("/api/auth/forgot-password", new { Email = "nobody@example.invalid" }),
            HttpStatusCode.Accepted);
        await ContractAssertions.StatusAsync(
            await anon.PostAsJsonAsync("/api/auth/forgot-password", new { Email = externalEmail }),
            HttpStatusCode.Accepted);
        Assert.Empty(app.EmailSender.Messages);

        // Password reset for passwordUser sends token, updates password, invalidates old sessions.
        var oldAuth = await app.LoginAsync(passwordUser);
        await ContractAssertions.StatusAsync(
            await anon.PostAsJsonAsync("/api/auth/forgot-password", new { Email = passwordUser.Email }),
            HttpStatusCode.Accepted);
        Assert.True(app.EmailSender.Messages.TryDequeue(out var resetMsg));
        Assert.Equal("PasswordReset", resetMsg!.Purpose);
        Assert.False(string.IsNullOrWhiteSpace(resetMsg.EncodedToken));

        // External-only cannot use reset-password even with a bogus token.
        await ContractAssertions.ProblemAsync(
            await anon.PostAsJsonAsync("/api/auth/reset-password", new
            {
                Email = externalEmail,
                Token = resetMsg.EncodedToken,
                NewPassword = "NewPass@1234!",
                ConfirmPassword = "NewPass@1234!"
            }),
            HttpStatusCode.BadRequest);

        await ContractAssertions.StatusAsync(
            await anon.PostAsJsonAsync("/api/auth/reset-password", new
            {
                Email = passwordUser.Email,
                Token = resetMsg.EncodedToken,
                NewPassword = "ResetPass@1234!",
                ConfirmPassword = "ResetPass@1234!"
            }),
            HttpStatusCode.NoContent);

        // Old token is now 401; replay of reset token fails (400); login with new password succeeds.
        using var oldClient = app.CreateClient();
        oldClient.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer", oldAuth.AccessToken);
        await ContractAssertions.ProblemAsync(await oldClient.GetAsync("/api/me"), HttpStatusCode.Unauthorized);
        await ContractAssertions.ProblemAsync(
            await anon.PostAsJsonAsync("/api/auth/reset-password", new
            {
                Email = passwordUser.Email,
                Token = resetMsg.EncodedToken,
                NewPassword = "ResetPass2@1234!",
                ConfirmPassword = "ResetPass2@1234!"
            }),
            HttpStatusCode.BadRequest);
        await app.LoginAsync(passwordUser with { Password = "ResetPass@1234!" });

        // Set-password flow for verified external-only user.
        using var scope = app.Services.CreateScope();
        var jwtSvc = scope.ServiceProvider.GetRequiredService<IJwtTokenService>();
        var extStamp = await app.WithDbAsync(db => db.Users.Where(u => u.Id == externalUserId).Select(u => u.SecurityStamp!).SingleAsync());
        var extAuth = await jwtSvc.IssueTokensAsync(externalUserId, SecurityStampFingerprint.Create(externalUserId, extStamp));
        Assert.NotNull(extAuth);

        using var extClient = app.CreateClient();
        extClient.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer", extAuth!.AccessToken);
        await ContractAssertions.StatusAsync(await extClient.PostAsync("/api/me/password/set/request", null), HttpStatusCode.Accepted);
        Assert.True(app.EmailSender.Messages.TryDequeue(out var setMsg));
        Assert.Equal("SetPassword", setMsg!.Purpose);

        await ContractAssertions.StatusAsync(
            await extClient.PostAsJsonAsync("/api/me/password/set", new
            {
                Token = setMsg.EncodedToken,
                NewPassword = "ExternalSet@1234!",
                ConfirmPassword = "ExternalSet@1234!"
            }),
            HttpStatusCode.NoContent);
        await ContractAssertions.ProblemAsync(await extClient.GetAsync("/api/me"), HttpStatusCode.Unauthorized);
        await app.LoginAsync(new TestAccount(externalUserId, externalEmail, "ExternalSet@1234!", externalEmail));
    }

    [Fact]
    public async Task AuthenticatedOAuthLinkUnlinkAndNoAutoLinkByEmailWorkSafely()
    {
        var user = await app.CreateUserAsync();
        using var client = await app.AuthenticatedClientAsync(user);

        // Existing email must NOT auto-link on mobile OAuth sign-in.
        using (var scope = app.Services.CreateScope())
        {
            var oauth = scope.ServiceProvider.GetRequiredService<IAccountOAuthService>();
            var ex = await Assert.ThrowsAsync<AccountSecurityException>(() =>
                oauth.ResolveOrCreateMobileSignInUserAsync("GitHub", "gh-999888", "ghlogin", "GH User", user.Email));
            Assert.Equal("account_link_required", ex.Message);
        }

        // Complete PKCE LinkGitHub flow and verify login methods + unlink rules.
        var verifier = Base64UrlEncoder.Encode(RandomNumberGenerator.GetBytes(48));
        var challenge = Base64UrlEncoder.Encode(SHA256.HashData(Encoding.ASCII.GetBytes(verifier)));
        var state = Base64UrlEncoder.Encode(RandomNumberGenerator.GetBytes(24));

        var startResp = await client.PostAsJsonAsync("/api/me/login-methods/github/start", new
        {
            RedirectUri = "minet://auth/callback",
            CodeChallenge = challenge,
            CodeChallengeMethod = "S256",
            State = state,
            Reauthentication = new { CurrentPassword = user.Password }
        });
        await ContractAssertions.StatusAsync(startResp, HttpStatusCode.OK);

        var stamp = await app.WithDbAsync(db => db.Users.Where(u => u.Id == user.Id).Select(u => u.SecurityStamp!).SingleAsync());
        var stampHash = SecurityStampFingerprint.Create(user.Id, stamp);
        var codeStore = app.Services.GetRequiredService<IMobileOAuthCodeStore>();
        var linkCode = codeStore.CreateCode(new MobileOAuthGrant(
            user.Id,
            stampHash,
            "GitHub",
            "gh-immutable-" + user.Id,
            MobileOAuthPurposes.LinkGitHub,
            "minet://auth/callback",
            challenge,
            state,
            default));

        // Using SignIn exchange with a LinkGitHub code must fail!
        using var anon = app.CreateClient();
        await ContractAssertions.ProblemAsync(
            await anon.PostAsJsonAsync("/api/auth/github/exchange", new
            {
                Code = linkCode,
                RedirectUri = "minet://auth/callback",
                CodeVerifier = verifier,
                State = state
            }),
            HttpStatusCode.Unauthorized);

        // Mint fresh LinkGitHub code and complete authenticated link.
        var linkCode2 = codeStore.CreateCode(new MobileOAuthGrant(
            user.Id,
            stampHash,
            "GitHub",
            "gh-immutable-" + user.Id,
            MobileOAuthPurposes.LinkGitHub,
            "minet://auth/callback",
            challenge,
            state,
            default));
        await ContractAssertions.StatusAsync(
            await client.PostAsJsonAsync("/api/me/login-methods/github/complete", new
            {
                Code = linkCode2,
                RedirectUri = "minet://auth/callback",
                CodeVerifier = verifier,
                State = state
            }),
            HttpStatusCode.NoContent);

        // Old token invalidated after linking; login with password gives new token showing GitHub method.
        await ContractAssertions.ProblemAsync(await client.GetAsync("/api/me"), HttpStatusCode.Unauthorized);
        using var client2 = await app.AuthenticatedClientAsync(user);
        var methodsJson = await ContractAssertions.JsonAsync(await client2.GetAsync("/api/me/login-methods"));
        Assert.True(methodsJson.GetProperty("hasPassword").GetBoolean());
        Assert.True(methodsJson.GetProperty("canUnlinkGitHub").GetBoolean());
        Assert.Single(methodsJson.GetProperty("externalProviders").EnumerateArray());

        // Unlink succeeds because user has a password.
        using var unlinkResp = await client2.SendAsync(new HttpRequestMessage(HttpMethod.Delete, "/api/me/login-methods/github")
        {
            Content = JsonContent.Create(new { CurrentPassword = user.Password })
        });
        await ContractAssertions.StatusAsync(unlinkResp, HttpStatusCode.NoContent);
        await ContractAssertions.ProblemAsync(await client2.GetAsync("/api/me"), HttpStatusCode.Unauthorized);

        // External-only account without password cannot unlink its sole GitHub login (409).
        var extEmail = $"sole-gh-{Guid.NewGuid():N}@example.invalid";
        int soleId = 0;
        string soleStamp = string.Empty;
        await app.WithUserManagerAsync(async manager =>
        {
            var sole = new User { Name = "Sole GH", Email = extEmail, UserName = extEmail, EmailConfirmed = true };
            Assert.True((await manager.CreateAsync(sole)).Succeeded);
            Assert.True((await manager.AddToRoleAsync(sole, AppRoles.User)).Succeeded);
            Assert.True((await manager.AddLoginAsync(sole, new UserLoginInfo("GitHub", "sole-gh-" + sole.Id, "GitHub"))).Succeeded);
            soleId = sole.Id;
            soleStamp = sole.SecurityStamp!;
        });

        using var scope2 = app.Services.CreateScope();
        var jwt2 = scope2.ServiceProvider.GetRequiredService<IJwtTokenService>();
        var soleAuth = await jwt2.IssueTokensAsync(soleId, SecurityStampFingerprint.Create(soleId, soleStamp));
        Assert.NotNull(soleAuth);
        var oauth2 = scope2.ServiceProvider.GetRequiredService<IAccountOAuthService>();
        var soleVerifier = Base64UrlEncoder.Encode(RandomNumberGenerator.GetBytes(48));
        var soleChallenge = Base64UrlEncoder.Encode(SHA256.HashData(Encoding.ASCII.GetBytes(soleVerifier)));
        var soleState = Base64UrlEncoder.Encode(RandomNumberGenerator.GetBytes(24));
        var soleOAuthCode = codeStore.CreateCode(new MobileOAuthGrant(
            soleId,
            SecurityStampFingerprint.Create(soleId, soleStamp),
            "GitHub",
            "sole-gh-" + soleId,
            MobileOAuthPurposes.ReauthenticateUnlinkGitHub,
            "minet://auth/callback",
            soleChallenge,
            soleState,
            default));
        var reauthResult = await oauth2.CompleteGitHubReauthAsync(
            soleId,
            SecurityStampFingerprint.Create(soleId, soleStamp),
            MobileOAuthPurposes.ReauthenticateUnlinkGitHub,
            new CompleteAuthenticatedOAuthRequestDto
            {
                Code = soleOAuthCode,
                RedirectUri = "minet://auth/callback",
                CodeVerifier = soleVerifier,
                State = soleState
            });
        var reauthCode = reauthResult.ReauthenticationCode;

        using var soleClient = app.CreateClient();
        soleClient.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer", soleAuth!.AccessToken);
        using var blockedUnlink = await soleClient.SendAsync(new HttpRequestMessage(HttpMethod.Delete, "/api/me/login-methods/github")
        {
            Content = JsonContent.Create(new { ReauthenticationCode = reauthCode })
        });
        await ContractAssertions.ProblemAsync(blockedUnlink, HttpStatusCode.Conflict);
    }

    [Fact]
    public async Task SignalR_HubAuth_WithSimultaneousCookieAndBearer_AuthenticatesStrictlyAsBearerUser()
    {
        var cookieUser = await app.CreateUserAsync(AppRoles.User, "Cookie User");
        var bearerUser = await app.CreateUserAsync(AppRoles.User, "Bearer User");

        using var cookieClient = app.CreateClient();
        var loginResp = await ContractAssertions.MvcLoginAsync(cookieClient, cookieUser);
        Assert.Equal(HttpStatusCode.Redirect, loginResp.StatusCode);
        Assert.True(loginResp.Headers.TryGetValues("Set-Cookie", out var setCookies));
        var cookieHeader = string.Join("; ", setCookies.Select(c => c.Split(';')[0]));

        var bearerAuth = await app.LoginAsync(bearerUser);
        int conversationId = 0;
        await app.WithDbAsync(async db =>
        {
            var conv = new Conversation { IsGroup = false, DateCreated = DateTime.Now };
            db.Conversations.Add(conv);
            await db.SaveChangesAsync();
            db.ConversationMembers.Add(new ConversationMember { ConversationId = conv.Id, UserId = cookieUser.Id, JoinedDate = DateTime.Now });
            db.ConversationMembers.Add(new ConversationMember { ConversationId = conv.Id, UserId = bearerUser.Id, JoinedDate = DateTime.Now });
            await db.SaveChangesAsync();
            conversationId = conv.Id;
        });

        using var bearerClient = app.CreateClient();
        bearerClient.DefaultRequestHeaders.TryAddWithoutValidation("Cookie", cookieHeader);
        using var negotiate = await bearerClient.PostAsync(
            "/chatHub/negotiate?negotiateVersion=1&access_token=" + Uri.EscapeDataString(bearerAuth.AccessToken),
            null);
        Assert.Equal(HttpStatusCode.OK, negotiate.StatusCode);

        using var socket = await app.ConnectWebSocketAsync(
            "/chatHub",
            bearerAuth.AccessToken,
            CancellationToken.None,
            cookieHeader);
        var handshake = Encoding.UTF8.GetBytes("{\"protocol\":\"json\",\"version\":1}\u001e");
        await socket.SendAsync(new ArraySegment<byte>(handshake), WebSocketMessageType.Text, true, CancellationToken.None);
        var buf = new byte[4096];
        var res = await socket.ReceiveAsync(new ArraySegment<byte>(buf), CancellationToken.None);
        Assert.Equal(WebSocketMessageType.Text, res.MessageType);

        var joinPayload = $"{{\"type\":1,\"invocationId\":\"j1\",\"target\":\"JoinConversation\",\"arguments\":[{conversationId}]}}\u001e";
        await socket.SendAsync(Encoding.UTF8.GetBytes(joinPayload), WebSocketMessageType.Text, true, CancellationToken.None);
        var joinRes = await socket.ReceiveAsync(new ArraySegment<byte>(buf), CancellationToken.None);
        var joinMsg = Encoding.UTF8.GetString(buf, 0, joinRes.Count);
        Assert.Contains("\"invocationId\":\"j1\"", joinMsg);
        Assert.DoesNotContain("\"error\"", joinMsg);

        var marker = "hubauth-" + Guid.NewGuid().ToString("N");
        var sendPayload = $"{{\"type\":1,\"invocationId\":\"s1\",\"target\":\"SendMessage\",\"arguments\":[{conversationId},\"{marker}\",null,0]}}\u001e";
        await socket.SendAsync(Encoding.UTF8.GetBytes(sendPayload), WebSocketMessageType.Text, true, CancellationToken.None);
        var deadline = DateTime.UtcNow.AddSeconds(10);
        var seenCompletion = false;
        while (DateTime.UtcNow < deadline && !seenCompletion)
        {
            var r = await socket.ReceiveAsync(new ArraySegment<byte>(buf), CancellationToken.None);
            var text = Encoding.UTF8.GetString(buf, 0, r.Count);
            if (text.Contains("\"invocationId\":\"s1\"", StringComparison.Ordinal))
            {
                Assert.DoesNotContain("\"error\"", text);
                seenCompletion = true;
            }
        }
        Assert.True(seenCompletion);

        await app.WithDbAsync(async db =>
        {
            var saved = await Microsoft.EntityFrameworkCore.EntityFrameworkQueryableExtensions.FirstOrDefaultAsync(
                db.Messages, m => m.ConversationId == conversationId && m.Content == marker);
            Assert.NotNull(saved);
            Assert.Equal(bearerUser.Id, saved!.SenderId);
        });
    }

    private async Task<WebSocket> ConnectAndHandshakeAsync(string hubPath, string token, CancellationToken ct)
    {
        var socket = await app.ConnectWebSocketAsync(hubPath, token, ct);
        var handshake = Encoding.UTF8.GetBytes("{\"protocol\":\"json\",\"version\":1}\u001e");
        await socket.SendAsync(new ArraySegment<byte>(handshake), WebSocketMessageType.Text, true, ct);
        var buf = new byte[1024];
        var res = await socket.ReceiveAsync(new ArraySegment<byte>(buf), ct);
        Assert.Equal(WebSocketMessageType.Text, res.MessageType);
        return socket;
    }

    private static async Task AssertSocketAbortedOrClosedAsync(WebSocket socket, CancellationToken ct)
    {
        try
        {
            var probe = Encoding.UTF8.GetBytes("{\"type\":1,\"invocationId\":\"revoked-1\",\"target\":\"AuditProbe\",\"arguments\":[]}\u001e");
            await socket.SendAsync(new ArraySegment<byte>(probe), WebSocketMessageType.Text, true, ct);
            var buf = new byte[4096];
            var res = await socket.ReceiveAsync(new ArraySegment<byte>(buf), ct);
            if (res.MessageType == WebSocketMessageType.Close)
                return;
            var msg = Encoding.UTF8.GetString(buf, 0, res.Count);
            if (msg.Contains("\"type\":7", StringComparison.Ordinal))
                return;
            Assert.Contains("error", msg, StringComparison.OrdinalIgnoreCase);
        }
        catch (WebSocketException)
        {
            // Server aborted the underlying transport connection as expected.
        }
    }
}
