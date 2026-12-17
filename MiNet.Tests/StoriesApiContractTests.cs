using System.Net;
using System.Net.Http.Headers;
using System.Text;
using System.Text.Json;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using MiNet.Data.Helpers.Constants;
using MiNet.Data.Helpers.Enums;
using MiNet.Data.Models;
using MiNet.Data.Services;
using MiNet.Tests.Infrastructure;

namespace MiNet.Tests;

[Collection(SqlIntegrationCollection.Name)]
[Trait("Category", "SqlIntegration")]
public class StoriesApiContractTests(SqlAppFixture app)
{
    [Fact]
    public async Task RoutesRequireBearerUserAndDoNotAcceptCookieOrAdmin()
    {
        using var anonymous = app.CreateClient();
        using var cookie = app.CreateClient();
        var cookieUser = await app.CreateUserAsync();
        using var login = await ContractAssertions.MvcLoginAsync(cookie, cookieUser);
        Assert.Equal(HttpStatusCode.Redirect, login.StatusCode);
        var admin = await app.CreateUserAsync(AppRoles.Admin);
        using var adminClient = await app.AuthenticatedClientAsync(admin);
        foreach (var client in new[] { anonymous, cookie, adminClient })
        {
            var status = client == adminClient ? HttpStatusCode.Forbidden : HttpStatusCode.Unauthorized;
            using var get = await client.GetAsync("/api/stories");
            await ContractAssertions.ProblemAsync(get, status);
            using var form = Multipart(Convert.FromBase64String(ImageUploadSignatureTests.Png));
            using var post = await client.PostAsync("/api/stories", form);
            await ContractAssertions.ProblemAsync(post, status);
            using var delete = await client.DeleteAsync("/api/stories/2147483647");
            await ContractAssertions.ProblemAsync(delete, status);
        }
    }

    [Fact]
    public async Task GetFiltersExpiredDeletedFutureAndInactiveAuthorsWithSafeDtoAndStableOrder()
    {
        var actor = await app.CreateUserAsync(name: "Story Display Name");
        var emailNamed = await app.CreateUserAsync(name: "private@example.invalid");
        var deleted = await app.CreateUserAsync();
        var locked = await app.CreateUserAsync();
        var now = DateTime.Now;
        var seeded = new[]
        {
            NewStory(actor.Id, now.AddMinutes(-1)), NewStory(actor.Id, now.AddMinutes(-1)),
            NewStory(emailNamed.Id, now.AddMinutes(-2)), NewStory(actor.Id, now.AddHours(-25)),
            NewStory(actor.Id, now.AddMinutes(-3), isDeleted: true), NewStory(deleted.Id, now.AddMinutes(-3)),
            NewStory(locked.Id, now.AddMinutes(-3)), NewStory(actor.Id, now.AddHours(1)),
            NewStory(actor.Id, now.AddMinutes(-1), image: "https://evil.invalid/image.png"),
            NewStory(actor.Id, now.AddMinutes(-1), image: "/images/stories/../private.png")
        };
        await app.WithDbAsync(async db =>
        {
            await db.Users.Where(u => u.Id == deleted.Id).ExecuteUpdateAsync(s => s.SetProperty(u => u.IsDeleted, true));
            await db.Users.Where(u => u.Id == locked.Id).ExecuteUpdateAsync(s => s.SetProperty(u => u.LockoutEnd, new DateTimeOffset(now.AddHours(1))));
            await db.Users.Where(u => u.Id == emailNamed.Id).ExecuteUpdateAsync(s => s.SetProperty(u => u.ProfilePictureUrl, "//evil.invalid/avatar.png"));
            db.Stories.AddRange(seeded);
            await db.SaveChangesAsync();
        });
        using var client = await app.AuthenticatedClientAsync(actor);
        using var response = await client.GetAsync("/api/stories");
        var json = await ContractAssertions.JsonAsync(response);
        var ids = seeded.Select(s => s.Id).ToHashSet();
        var actual = json.EnumerateArray().Where(s => ids.Contains(s.GetProperty("id").GetInt32())).ToArray();
        Assert.Equal(new[] { seeded[1].Id, seeded[0].Id, seeded[2].Id }, actual.Select(s => s.GetProperty("id").GetInt32()));
        Assert.True(actual[0].GetProperty("isOwner").GetBoolean());
        Assert.Equal("Story Display Name", actual[0].GetProperty("author").GetProperty("name").GetString());
        Assert.False(actual[2].GetProperty("isOwner").GetBoolean());
        Assert.Equal("User", actual[2].GetProperty("author").GetProperty("name").GetString());
        Assert.Equal(JsonValueKind.Null, actual[2].GetProperty("author").GetProperty("profilePictureUrl").ValueKind);
        foreach (var story in actual)
        {
            Assert.StartsWith("/images/stories/", story.GetProperty("imageUrl").GetString());
            Assert.Equal(TimeSpan.FromHours(24), story.GetProperty("expiresAt").GetDateTime() - story.GetProperty("dateCreated").GetDateTime());
            Assert.Equal(new[] { "author", "dateCreated", "expiresAt", "id", "imageUrl", "isOwner" }, story.EnumerateObject().Select(p => p.Name).Order());
            Assert.Equal(new[] { "id", "name", "profilePictureUrl" }, story.GetProperty("author").EnumerateObject().Select(p => p.Name).Order());
        }
        ContractAssertions.NoPrivateIdentityFields(json);
        var raw = await response.Content.ReadAsStringAsync();
        Assert.DoesNotContain(actor.Email, raw);
        Assert.DoesNotContain(emailNamed.Email, raw);
        Assert.DoesNotContain("passwordHash", raw);
        Assert.DoesNotContain("securityStamp", raw);
    }

    [Fact]
    public async Task MultipartCreateReturnsDtoPersistsLocalTimeServesBytesAndDeleteIsOwnerOnlySoftDelete()
    {
        var owner = await app.CreateUserAsync(name: "Story Owner");
        var other = await app.CreateUserAsync();
        using var ownerClient = await app.AuthenticatedClientAsync(owner);
        using var otherClient = await app.AuthenticatedClientAsync(other);
        var bytes = Convert.FromBase64String(ImageUploadSignatureTests.Png);
        string? url = null;
        try
        {
            var before = DateTime.Now.AddSeconds(-1);
            using var form = Multipart(bytes);
            using var created = await ownerClient.PostAsync("/api/stories", form);
            await ContractAssertions.StatusAsync(created, HttpStatusCode.Created);
            var story = await ContractAssertions.JsonAsync(created, HttpStatusCode.Created);
            var id = story.GetProperty("id").GetInt32();
            url = story.GetProperty("imageUrl").GetString();
            Assert.StartsWith("/images/stories/", url);
            Assert.True(Guid.TryParseExact(Path.GetFileNameWithoutExtension(url), "D", out _));
            Assert.Equal("Story Owner", story.GetProperty("author").GetProperty("name").GetString());
            Assert.True(story.GetProperty("isOwner").GetBoolean());
            await app.WithDbAsync(async db =>
            {
                var saved = await db.Stories.SingleAsync(s => s.Id == id);
                Assert.Equal(owner.Id, saved.UserId);
                Assert.False(saved.IsDeleted);
                Assert.InRange(saved.DateCreated, before, DateTime.Now.AddSeconds(1));
                Assert.Equal(saved.ImageUrl, url);
            });
            using var served = await ownerClient.GetAsync(url);
            await ContractAssertions.StatusAsync(served, HttpStatusCode.OK);
            Assert.Equal(bytes, await served.Content.ReadAsByteArrayAsync());
            using var denied = await otherClient.DeleteAsync($"/api/stories/{id}");
            await ContractAssertions.ProblemAsync(denied, HttpStatusCode.Forbidden);
            Assert.False(await app.WithDbAsync(db => db.Stories.Where(s => s.Id == id).Select(s => s.IsDeleted).SingleAsync()));
            using var removed = await ownerClient.DeleteAsync($"/api/stories/{id}");
            await ContractAssertions.StatusAsync(removed, HttpStatusCode.NoContent);
            Assert.True(await app.WithDbAsync(db => db.Stories.Where(s => s.Id == id).Select(s => s.IsDeleted).SingleAsync()));
            using var repeated = await ownerClient.DeleteAsync($"/api/stories/{id}");
            await ContractAssertions.ProblemAsync(repeated, HttpStatusCode.NotFound);
            using var list = await ownerClient.GetAsync("/api/stories");
            Assert.DoesNotContain((await ContractAssertions.JsonAsync(list)).EnumerateArray(), s => s.GetProperty("id").GetInt32() == id);
        }
        finally
        {
            if (url != null)
            {
                using var scope = app.Services.CreateScope();
                await scope.ServiceProvider.GetRequiredService<IFilesService>().DeleteUploadedImageAsync(url, ImageFileType.StoryImage);
            }
        }
        using var cleaned = await ownerClient.GetAsync(url);
        await ContractAssertions.StatusAsync(cleaned, HttpStatusCode.NotFound);
    }

    [Fact]
    public async Task InvalidMissingEmptySpoofedAndOversizedImageDoNotCreateRows()
    {
        var actor = await app.CreateUserAsync();
        using var client = await app.AuthenticatedClientAsync(actor);
        foreach (var (bytes, fileName, expected) in new[]
        {
            (Array.Empty<byte>(), "empty.png", HttpStatusCode.BadRequest),
            (Encoding.UTF8.GetBytes("<html>not an image</html>"), "spoofed.png", HttpStatusCode.BadRequest),
            (Convert.FromBase64String(ImageUploadSignatureTests.Png), "bad.svg", HttpStatusCode.BadRequest),
            (new byte[10 * 1024 * 1024 + 1], "large.png", HttpStatusCode.RequestEntityTooLarge)
        })
        {
            using var form = Multipart(bytes, fileName);
            using var response = await client.PostAsync("/api/stories", form);
            await ContractAssertions.ProblemAsync(response, expected);
        }
        using var missing = new MultipartFormDataContent();
        missing.Add(new StringContent("ignored"), "content");
        using var noImage = await client.PostAsync("/api/stories", missing);
        await ContractAssertions.ProblemAsync(noImage, HttpStatusCode.BadRequest);
        Assert.False(await app.WithDbAsync(db => db.Stories.AnyAsync(s => s.UserId == actor.Id)));
    }

    private static Story NewStory(int userId, DateTime date, bool isDeleted = false, string? image = null) => new()
    {
        UserId = userId, DateCreated = date, IsDeleted = isDeleted,
        ImageUrl = image ?? "images/stories/" + Guid.NewGuid() + ".png"
    };

    private static MultipartFormDataContent Multipart(byte[] bytes, string fileName = "audit-story.png")
    {
        var form = new MultipartFormDataContent();
        var image = new ByteArrayContent(bytes);
        image.Headers.ContentType = new MediaTypeHeaderValue("image/png");
        form.Add(image, "image", fileName);
        return form;
    }
}
