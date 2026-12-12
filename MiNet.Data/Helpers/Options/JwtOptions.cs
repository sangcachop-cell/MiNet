namespace MiNet.Data.Helpers.Options
{
    public class JwtOptions
    {
        public const string SectionName = "Jwt";

        public string Issuer { get; set; } = "MiNet";
        public string Audience { get; set; } = "MiNet.Mobile";
        public string Key { get; set; } = string.Empty;
        public int AccessTokenMinutes { get; set; } = 60;
        public int RefreshTokenDays { get; set; } = 30;
    }
}
