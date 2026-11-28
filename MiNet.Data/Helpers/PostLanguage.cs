namespace MiNet.Data.Helpers
{
    /// <summary>
    /// Canonical language tags for posts. A post gets a language from the code fence it contains
    /// (detected from the content) or from the GitHub repo it shares. Stored tags are the
    /// highlight.js names (csharp, javascript, ...); labels are what the UI shows (C#, JavaScript).
    /// </summary>
    public static class PostLanguage
    {
        // GitHub sends display names ("C#", "Jupyter Notebook"); map them to the same tags used by
        // the code fence parser so filtering works no matter where the post came from.
        private static readonly Dictionary<string, string> RepoStyleNames = new(StringComparer.OrdinalIgnoreCase)
        {
            ["C#"] = "csharp",
            ["C# .NET"] = "csharp",
            ["JavaScript"] = "javascript",
            ["TypeScript"] = "typescript",
            ["Python"] = "python",
            ["Rust"] = "rust",
            ["Go"] = "go",
            ["Java"] = "java",
            ["PHP"] = "php",
            ["Ruby"] = "ruby",
            ["C++"] = "cpp",
            ["C"] = "c",
            ["Kotlin"] = "kotlin",
            ["Swift"] = "swift",
            ["Shell"] = "bash",
            ["PowerShell"] = "powershell",
            ["HTML"] = "xml",
            ["CSS"] = "css",
            ["SCSS"] = "css",
            ["Vue"] = "xml",
            ["Dart"] = "dart",
            ["SQL"] = "sql",
            ["Jupyter Notebook"] = "python"
        };

        private static readonly Dictionary<string, string> Labels = new(StringComparer.OrdinalIgnoreCase)
        {
            ["csharp"] = "C#",
            ["javascript"] = "JavaScript",
            ["typescript"] = "TypeScript",
            ["python"] = "Python",
            ["rust"] = "Rust",
            ["go"] = "Go",
            ["java"] = "Java",
            ["php"] = "PHP",
            ["ruby"] = "Ruby",
            ["cpp"] = "C++",
            ["c"] = "C",
            ["kotlin"] = "Kotlin",
            ["swift"] = "Swift",
            ["bash"] = "Shell",
            ["powershell"] = "PowerShell",
            ["xml"] = "HTML",
            ["css"] = "CSS",
            ["sql"] = "SQL",
            ["json"] = "JSON",
            ["yaml"] = "YAML",
            ["dart"] = "Dart"
        };

        /// <summary>Normalises a repo language name or a fence tag into a canonical tag, or null.</summary>
        public static string? Normalize(string? raw)
        {
            if (string.IsNullOrWhiteSpace(raw)) return null;

            var trimmed = raw.Trim();
            if (RepoStyleNames.TryGetValue(trimmed, out var repoMapped))
                return repoMapped;

            return CodeBlockParser.NormalizeLanguage(trimmed);
        }

        /// <summary>Display name for a stored tag ("csharp" -> "C#"). Unknown tags fall back to the tag.</summary>
        public static string Label(string? tag)
        {
            if (string.IsNullOrWhiteSpace(tag)) return "Other";
            return Labels.TryGetValue(tag, out var label) ? label : tag;
        }

        /// <summary>
        /// The language of the post: whatever fenced block appears most often in the content.
        /// Null when the post has no code block.
        /// </summary>
        public static string? DetectFromContent(string? content)
        {
            if (string.IsNullOrWhiteSpace(content)) return null;

            var segments = CodeBlockParser.Parse(content);

            return segments
                .Where(s => s.IsCode && !string.IsNullOrWhiteSpace(s.Language))
                .GroupBy(s => s.Language!)
                .OrderByDescending(g => g.Count())
                .Select(g => g.Key)
                .FirstOrDefault();
        }
    }
}
