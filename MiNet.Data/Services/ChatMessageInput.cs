using System.Text.RegularExpressions;
using MiNet.Data.Helpers;
using MiNet.Data.Models;

namespace MiNet.Data.Services
{
    internal static class ChatMessageInput
    {
        private static readonly Regex ImagePath = new(
            @"^/(?:attachments/chat|images/(?:posts|stories|profilePictures|covers))/[A-Za-z0-9._-]+\.(?:jpg|jpeg|png|gif|webp)\z",
            RegexOptions.Compiled | RegexOptions.IgnoreCase);
        private static readonly Regex AttachmentPath = new(
            @"^/attachments/chat/[A-Za-z0-9._-]+\.(?:pdf|zip|rar|7z|txt|md|json|csv|log|doc|docx|xls|xlsx|ppt|pptx|cs|ts|css|sql|py|java|go|rs|php|rb|jpg|jpeg|png|gif|webp|mp4|mp3|wav)\z",
            RegexOptions.Compiled | RegexOptions.IgnoreCase);

        public static (string Content, string? FileUrl) Validate(string? content, string? fileUrl, MessageType type)
        {
            var text = content?.Trim() ?? string.Empty;
            if (text.Length > 4000) throw new ChatOperationException(400, "Message content exceeds the 4,000 character limit.");
            if (type == MessageType.Text)
            {
                if (text.Length == 0) throw new ChatOperationException(400, "Message content is required.");
                if (!string.IsNullOrWhiteSpace(fileUrl)) throw new ChatOperationException(400, "Text messages cannot include a file URL.");
                return (text, null);
            }
            if (type != MessageType.Image && type != MessageType.File) throw new ChatOperationException(400, "Invalid message type.");
            var raw = fileUrl?.Trim() ?? string.Empty;
            if (raw.StartsWith("http:", StringComparison.OrdinalIgnoreCase) || raw.StartsWith("https:", StringComparison.OrdinalIgnoreCase)
                || raw.StartsWith("//", StringComparison.Ordinal) || raw.Contains('\\') || raw.Contains("..", StringComparison.Ordinal)
                || raw.IndexOfAny(new[] { '?', '#', '\r', '\n' }) >= 0)
                throw new ChatOperationException(400, "Only local uploaded chat files are allowed.");
            var normalized = ApiUrlHelper.NormalizeRelativePath(raw);
            if (string.IsNullOrEmpty(normalized) || !(type == MessageType.Image ? ImagePath : AttachmentPath).IsMatch(normalized))
                throw new ChatOperationException(400, "A valid local uploaded file URL is required.");
            return (text, normalized.TrimStart('/'));
        }
    }
}
