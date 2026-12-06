using Microsoft.AspNetCore.Http;
using MiNet.Data.Helpers.Enums;
using MiNet.Data.Services;

namespace MiNet.Tests;

public sealed class ImageUploadSignatureTests : IDisposable
{
    private readonly string _root = Path.Combine(Path.GetTempPath(), "MiNetUploadTests_" + Guid.NewGuid().ToString("N"));
    private FilesService Files => new(_root);

    // Actual 1x1 images generated with Pillow, not just signature prefixes.
    public const string Png = "iVBORw0KGgoAAAANSUhEUgAAAAEAAAABCAIAAACQd1PeAAAADElEQVR4nGNwaDgAAAKEAYEml6crAAAAAElFTkSuQmCC";
    private const string Gif = "R0lGODdhAQABAIEAAECAwAAAAAAAAAAAACwAAAAAAQABAAAIBAABBAQAOw==";
    private const string Webp = "UklGRjgAAABXRUJQVlA4ICwAAADQAQCdASoBAAEAAUAmJaACdLoB+AADsAD+4uC/8zRMcx+1f/5SrwWNzfAAAA==";
    private const string Jpeg = "/9j/4AAQSkZJRgABAQAAAQABAAD/2wBDAAgGBgcGBQgHBwcJCQgKDBQNDAsLDBkSEw8UHRofHh0aHBwgJC4nICIsIxwcKDcpLDAxNDQ0Hyc5PTgyPC4zNDL/2wBDAQkJCQwLDBgNDRgyIRwhMjIyMjIyMjIyMjIyMjIyMjIyMjIyMjIyMjIyMjIyMjIyMjIyMjIyMjIyMjIyMjIyMjL/wAARCAABAAEDASIAAhEBAxEB/8QAHwAAAQUBAQEBAQEAAAAAAAAAAAECAwQFBgcICQoL/8QAtRAAAgEDAwIEAwUFBAQAAAF9AQIDAAQRBRIhMUEGE1FhByJxFDKBkaEII0KxwRVS0fAkM2JyggkKFhcYGRolJicoKSo0NTY3ODk6Q0RFRkdISUpTVFVWV1hZWmNkZWZnaGlqc3R1dnd4eXqDhIWGh4iJipKTlJWWl5iZmqKjpKWmp6ipqrKztLW2t7i5usLDxMXGx8jJytLT1NXW19jZ2uHi4+Tl5ufo6erx8vP09fb3+Pn6/8QAHwEAAwEBAQEBAQEBAQAAAAAAAAECAwQFBgcICQoL/8QAtREAAgECBAQDBAcFBAQAAQJ3AAECAxEEBSExBhJBUQdhcRMiMoEIFEKRobHBCSMzUvAVYnLRChYkNOEl8RcYGRomJygpKjU2Nzg5OkNERUZHSElKU1RVVldYWVpjZGVmZ2hpanN0dXZ3eHl6goOEhYaHiImKkpOUlZaXmJmaoqOkpaanqKmqsrO0tba3uLm6wsPExcbHyMnK0tPU1dbX2Nna4uPk5ebn6Onq8vP09fb3+Pn6/9oADAMBAAIRAxEAPwCnRRRX0x88f//Z";

    public static IEnumerable<object[]> ValidImages()
    {
        yield return new object[] { "photo.png", "image/png", Png };
        yield return new object[] { "photo.JPG", "image/jpeg", Jpeg };
        yield return new object[] { "photo.jpeg", "image/jpeg", Jpeg };
        yield return new object[] { "photo.gif", "image/gif", Gif };
        yield return new object[] { "photo.webp", "image/webp", Webp };
    }

    [Theory]
    [MemberData(nameof(ValidImages))]
    public async Task RealImagesKeepEveryByteForInlineAndChatUploads(string name, string mime, string base64)
    {
        var bytes = Convert.FromBase64String(base64);
        var image = await Files.UploadImageAsync(Upload(bytes, name, mime), ImageFileType.PostImage);
        var attachment = await Files.UploadFileAsync(Upload(bytes, name, mime), "attachments/chat");
        Assert.StartsWith("images/posts/", image);
        Assert.StartsWith("attachments/chat/", attachment);
        Assert.Equal(bytes, await File.ReadAllBytesAsync(Path.Combine(_root, image)));
        Assert.Equal(bytes, await File.ReadAllBytesAsync(Path.Combine(_root, attachment)));
    }

    [Theory]
    [InlineData("image.png", "image/png")]
    [InlineData("image.jpg", "image/jpeg")]
    [InlineData("image.gif", "image/gif")]
    [InlineData("image.webp", "image/webp")]
    public async Task HtmlWithSpoofedExtensionAndMimeNeverReachesDisk(string name, string mime)
    {
        var html = System.Text.Encoding.UTF8.GetBytes("<html><script>alert('not an image')</script></html>");
        await Assert.ThrowsAsync<ArgumentException>(() => Files.UploadImageAsync(Upload(html, name, mime), ImageFileType.PostImage));
        await Assert.ThrowsAsync<ArgumentException>(() => Files.UploadFileAsync(Upload(html, name, mime), "attachments/chat"));
        Assert.False(Directory.Exists(_root));
    }

    [Fact]
    public async Task ValidPngCannotMasqueradeAsJpegInEitherUploadPath()
    {
        var png = Convert.FromBase64String(Png);
        await Assert.ThrowsAsync<ArgumentException>(() => Files.UploadImageAsync(Upload(png, "fake.jpg", "image/jpeg"), ImageFileType.ProfilePicture));
        await Assert.ThrowsAsync<ArgumentException>(() => Files.UploadFileAsync(Upload(png, "fake.jpg", "image/jpeg"), "attachments/chat"));
        Assert.False(Directory.Exists(_root));
    }

    [Fact]
    public async Task TruncatedImageAndRiffWithDifferentFormatAreRejected()
    {
        foreach (var bytes in new[] { new byte[] { 0x89, 0x50, 0x4e }, System.Text.Encoding.ASCII.GetBytes("RIFF1234WAVErest") })
            await Assert.ThrowsAsync<ArgumentException>(() => Files.UploadImageAsync(Upload(bytes, "fake.webp", "image/webp"), ImageFileType.StoryImage));
        Assert.False(Directory.Exists(_root));
    }

    [Fact]
    public async Task TextAttachmentStillAllowsSourceCodeWithoutTreatingItAsAnImage()
    {
        var bytes = System.Text.Encoding.UTF8.GetBytes("<p>example source</p>");
        var path = await Files.UploadFileAsync(Upload(bytes, "sample.txt", "text/plain"), "attachments/chat");
        Assert.Equal(bytes, await File.ReadAllBytesAsync(Path.Combine(_root, path)));
    }

    private static IFormFile Upload(byte[] bytes, string name, string mime) =>
        new FormFile(new MemoryStream(bytes), 0, bytes.Length, "file", name) { Headers = new HeaderDictionary(), ContentType = mime };

    public void Dispose()
    {
        var resolved = Path.GetFullPath(_root);
        var parent = Path.GetFullPath(Path.GetTempPath()).TrimEnd(Path.DirectorySeparatorChar);
        var name = Path.GetFileName(resolved);
        if (Path.GetDirectoryName(resolved) != parent || !name.StartsWith("MiNetUploadTests_", StringComparison.Ordinal) ||
            !Guid.TryParseExact(name["MiNetUploadTests_".Length..], "N", out _))
            throw new InvalidOperationException("Refusing to delete an upload directory outside this test's exact owned GUID.");
        if (Directory.Exists(resolved)) Directory.Delete(resolved, recursive: true);
    }
}
