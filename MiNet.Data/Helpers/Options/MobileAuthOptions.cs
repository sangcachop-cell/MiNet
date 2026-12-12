namespace MiNet.Data.Helpers.Options
{
    public class MobileAuthOptions
    {
        public const string SectionName = "MobileAuth";

        public List<string> AllowedRedirectUris { get; set; } = new() { "minet://auth/callback" };
        public int AuthCodeMinutes { get; set; } = 2;
    }
}
