namespace MiNet.Data.Helpers
{
    public static class ApiUrlHelper
    {
        /// <summary>
        /// Normalizes stored media paths for API responses:
        /// empty/whitespace becomes null, external http(s) URLs stay unchanged,
        /// and local relative paths always start with a single leading '/'.
        /// </summary>
        public static string? NormalizeRelativePath(string? rawPath)
        {
            if (string.IsNullOrWhiteSpace(rawPath))
                return null;

            var trimmed = rawPath.Trim();
            if (trimmed.StartsWith("http://", StringComparison.OrdinalIgnoreCase) ||
                trimmed.StartsWith("https://", StringComparison.OrdinalIgnoreCase))
            {
                return trimmed;
            }

            var cleaned = trimmed.TrimStart('~', '/');
            if (string.IsNullOrEmpty(cleaned))
                return null;

            return "/" + cleaned;
        }
    }
}
