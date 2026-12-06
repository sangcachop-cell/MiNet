namespace MiNet.Helpers
{
    public static class MediaUrlHelper
    {
        private const string DefaultAvatarUrl = "/images/avatar/user.png";
        public const string DefaultPostImageUrl = "/images/placeholders/post-placeholder.jpg";

        /// <summary>
        /// Normalizes a user avatar path into an absolute-from-root path or external URL,
        /// falling back to the default avatar when null or empty.
        /// </summary>
        public static string Avatar(string? rawPath)
        {
            if (string.IsNullOrWhiteSpace(rawPath))
                return DefaultAvatarUrl;

            var trimmed = rawPath.Trim().Replace('\\', '/');
            if (trimmed.StartsWith("http://", StringComparison.OrdinalIgnoreCase) ||
                trimmed.StartsWith("https://", StringComparison.OrdinalIgnoreCase))
            {
                return trimmed;
            }

            trimmed = trimmed.TrimStart('~', '/');
            return string.IsNullOrEmpty(trimmed) ? DefaultAvatarUrl : "/" + trimmed;
        }

        /// <summary>
        /// Normalizes an uploaded asset path (post image, story image, etc.) into an absolute-from-root path
        /// or external URL, returning an empty string when null or empty.
        /// </summary>
        public static string Asset(string? rawPath)
        {
            if (string.IsNullOrWhiteSpace(rawPath))
                return string.Empty;

            var trimmed = rawPath.Trim().Replace('\\', '/');
            if (trimmed.StartsWith("http://", StringComparison.OrdinalIgnoreCase) ||
                trimmed.StartsWith("https://", StringComparison.OrdinalIgnoreCase))
            {
                return trimmed;
            }

            trimmed = trimmed.TrimStart('~', '/');
            return string.IsNullOrEmpty(trimmed) ? string.Empty : "/" + trimmed;
        }
    }
}
