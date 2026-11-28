using System.Text.RegularExpressions;

namespace MiNet.Data.Helpers
{
    /// <summary>One piece of a post body: plain text or a fenced code block.</summary>
    public class PostContentSegment
    {
        public bool IsCode { get; set; }
        public string Text { get; set; } = string.Empty;
        public string? Language { get; set; }
    }

    /// <summary>
    /// Splits post content into text and ``` fenced code blocks.
    /// The language tag is normalized against a whitelist so it can be used in a
    /// CSS class safely; unknown or malformed tags fall back to auto-detection.
    /// </summary>
    public static class CodeBlockParser
    {
        private const string Fence = "```";

        private static readonly Dictionary<string, string> LanguageAliases = new(StringComparer.OrdinalIgnoreCase)
        {
            ["cs"] = "csharp",
            ["c#"] = "csharp",
            ["csharp"] = "csharp",
            ["js"] = "javascript",
            ["javascript"] = "javascript",
            ["ts"] = "typescript",
            ["typescript"] = "typescript",
            ["py"] = "python",
            ["python"] = "python",
            ["sh"] = "bash",
            ["shell"] = "bash",
            ["bash"] = "bash",
            ["ps"] = "powershell",
            ["ps1"] = "powershell",
            ["c++"] = "cpp",
            ["cpp"] = "cpp",
            ["c"] = "c",
            ["html"] = "xml",
            ["xml"] = "xml",
            ["cshtml"] = "xml",
            ["razor"] = "xml",
            ["yml"] = "yaml",
            ["yaml"] = "yaml",
            ["rb"] = "ruby",
            ["ruby"] = "ruby",
            ["kt"] = "kotlin",
            ["kotlin"] = "kotlin",
            ["sql"] = "sql",
            ["json"] = "json",
            ["css"] = "css",
            ["go"] = "go",
            ["rust"] = "rust",
            ["java"] = "java",
            ["php"] = "php",
            ["swift"] = "swift",
            ["dart"] = "dart"
        };

        private static readonly Regex SafeTagPattern = new("^[a-zA-Z0-9+#._-]{1,20}$", RegexOptions.Compiled);

        public static List<PostContentSegment> Parse(string? content, string? defaultLanguage = null)
        {
            var segments = new List<PostContentSegment>();
            if (string.IsNullOrWhiteSpace(content))
                return segments;

            var lines = content.Replace("\r\n", "\n").Split('\n');
            var textBuffer = new List<string>();
            var codeBuffer = new List<string>();
            string? language = null;
            var inCode = false;

            foreach (var line in lines)
            {
                var trimmed = line.TrimStart();

                if (trimmed.StartsWith(Fence, StringComparison.Ordinal))
                {
                    if (!inCode)
                    {
                        AddText(segments, textBuffer);
                        inCode = true;
                        language = NormalizeLanguage(trimmed.Substring(Fence.Length).Trim()) ?? NormalizeLanguage(defaultLanguage);
                        codeBuffer.Clear();
                    }
                    else
                    {
                        AddCode(segments, codeBuffer, language);
                        inCode = false;
                        language = null;
                    }

                    continue;
                }

                if (inCode) codeBuffer.Add(line);
                else textBuffer.Add(line);
            }

            // Un-closed fence: still show what was typed as code
            if (inCode) AddCode(segments, codeBuffer, language);
            else AddText(segments, textBuffer);

            return segments;
        }

        /// <summary>Maps a user supplied tag to a highlight.js language name, or null.</summary>
        public static string? NormalizeLanguage(string? tag)
        {
            if (string.IsNullOrWhiteSpace(tag)) return null;

            tag = tag.Trim().TrimStart('.');
            if (!SafeTagPattern.IsMatch(tag)) return null;

            return LanguageAliases.TryGetValue(tag, out var mapped) ? mapped : tag.ToLowerInvariant();
        }

        private static void AddText(List<PostContentSegment> segments, List<string> buffer)
        {
            var text = string.Join("\n", buffer).Trim('\n');
            buffer.Clear();

            if (!string.IsNullOrWhiteSpace(text))
                segments.Add(new PostContentSegment { IsCode = false, Text = text });
        }

        private static void AddCode(List<PostContentSegment> segments, List<string> buffer, string? language)
        {
            var code = string.Join("\n", buffer).TrimEnd();
            buffer.Clear();

            if (!string.IsNullOrWhiteSpace(code))
                segments.Add(new PostContentSegment { IsCode = true, Text = code, Language = language });
        }
    }
}
