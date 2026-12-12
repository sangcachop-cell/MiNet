namespace MiNet.Data.Helpers.Options
{
    public sealed class CallOptions
    {
        public const string SectionName = "Call";

        // Keep the ring window short; clients must renew a call rather than replaying an old invite.
        public int RingTimeoutSeconds { get; set; } = 40;
        public int DisconnectGraceSeconds { get; set; } = 12;
        public int SetupTimeoutSeconds { get; set; } = 30;
        public int MediaLeaseSeconds { get; set; } = 30;
    }

    public sealed class IceServerOptions
    {
        public const string SectionName = "IceServers";
        public string[] StunUrls { get; set; } = Array.Empty<string>();
        public string[] TurnUrls { get; set; } = Array.Empty<string>();
        public string TurnSharedSecret { get; set; } = string.Empty;
        public int TurnTtlSeconds { get; set; } = 300;
    }
}
