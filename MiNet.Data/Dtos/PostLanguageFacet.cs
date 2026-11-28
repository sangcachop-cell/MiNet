namespace MiNet.Data.Dtos
{
    /// <summary>A language that appears in the feed, with how many visible posts use it.</summary>
    public class PostLanguageFacet
    {
        // Canonical tag ("csharp") used for filtering and as the query-string value
        public string Language { get; set; } = string.Empty;

        // Display name ("C#")
        public string Label { get; set; } = string.Empty;

        public int Count { get; set; }
    }
}
