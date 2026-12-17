using System.Net;
using System.Net.Http.Headers;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using MiNet.Data.Helpers.Enums;
using MiNet.Data.Services;
using MiNet.Tests.Infrastructure;

namespace MiNet.Tests;

[Collection(SqlIntegrationCollection.Name)]
[Trait("Category", "SqlIntegration")]
public class UploadHttpSecurityRegressionTests(SqlAppFixture app)
{
    [Fact]
    public async Task SpoofedPngReturns400AcrossUploadPostAndAvatarWithoutDatabaseWrites()
    {
        var actor = await app.CreateUserAsync();
        using var client = await app.AuthenticatedClientAsync(actor);
        var priorAvatar = await app.WithDbAsync(db => db.Users.Where(u => u.Id == actor.Id).Select(u => u.ProfilePictureUrl).SingleAsync());
        var marker = "invalid-upload-" + Guid.NewGuid().ToString("N");
        foreach (var (route, field) in new[] { ("/api/upload/image?type=post", "file"), ("/api/upload/file", "file"), ("/api/posts", "image"), ("/api/me/avatar", "image") })
        {
            using var form = Multipart(System.Text.Encoding.UTF8.GetBytes("<html>not an image</html>"), field);
            form.Add(new StringContent(marker), "content");
            using var response = route == "/api/me/avatar" ? await client.PutAsync(route, form) : await client.PostAsync(route, form);
            await ContractAssertions.ProblemAsync(response, HttpStatusCode.BadRequest);
        }
        await app.WithDbAsync(async db =>
        {
            Assert.False(await db.Posts.AnyAsync(p => p.UserId == actor.Id && p.Content == marker));
            Assert.Equal(priorAvatar, await db.Users.Where(u => u.Id == actor.Id).Select(u => u.ProfilePictureUrl).SingleAsync());
        });
    }

    [Fact]
    public async Task ValidPngUploadIsServedWithIdenticalBytesAndExactUploadedFileIsCleaned()
    {
        var actor = await app.CreateUserAsync();
        using var client = await app.AuthenticatedClientAsync(actor);
        var bytes = Convert.FromBase64String(ImageUploadSignatureTests.Png);
        string? url = null;
        try
        {
            using var form = Multipart(bytes, "file");
            using var upload = await client.PostAsync("/api/upload/image?type=post", form);
            var json = await ContractAssertions.JsonAsync(upload);
            url = json.GetProperty("url").GetString();
            Assert.NotNull(url);
            Assert.StartsWith("/images/posts/", url);
            Assert.True(Guid.TryParseExact(Path.GetFileNameWithoutExtension(url), "D", out _));
            using var served = await client.GetAsync(url);
            await ContractAssertions.StatusAsync(served, HttpStatusCode.OK);
            Assert.Equal("image/png", served.Content.Headers.ContentType?.MediaType);
            Assert.Equal(bytes, await served.Content.ReadAsByteArrayAsync());
        }
        finally
        {
            if (url != null)
            {
                using var scope = app.Services.CreateScope();
                // The service revalidates exact folder, GUID name, extension and absolute containment before deletion.
                await scope.ServiceProvider.GetRequiredService<IFilesService>().DeleteUploadedImageAsync(url, ImageFileType.PostImage);
            }
        }
        using var removed = await client.GetAsync(url);
        await ContractAssertions.StatusAsync(removed, HttpStatusCode.OK);
        Assert.Equal("image/jpeg", removed.Content.Headers.ContentType?.MediaType);
        Assert.NotEqual(bytes, await removed.Content.ReadAsByteArrayAsync());
    }

    private static MultipartFormDataContent Multipart(byte[] bytes, string field)
    {
        var form = new MultipartFormDataContent();
        var file = new ByteArrayContent(bytes);
        file.Headers.ContentType = new MediaTypeHeaderValue("image/png");
        form.Add(file, field, "audit.png");
        return form;
    }
}
