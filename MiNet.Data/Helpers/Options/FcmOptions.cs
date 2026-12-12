namespace MiNet.Data.Helpers.Options
{
    public class FcmOptions
    {
        public const string SectionName = "Fcm";

        public bool Enabled { get; set; } = false;
        public string ProjectId { get; set; } = string.Empty;
        public string ClientEmail { get; set; } = string.Empty;

        /// <summary>
        /// PEM-encoded PKCS#8 private key from a Firebase service account JSON.
        /// Store in dotnet user-secrets or environment variables; literal "\n" sequences are normalized to newlines.
        /// </summary>
        public string PrivateKey { get; set; } = string.Empty;
    }
}
