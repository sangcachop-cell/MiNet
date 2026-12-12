namespace MiNet.Data.Helpers
{
    public static class PublicIdentity
    {
        public static string? UserName(string? userName, string? email = null)
        {
            if (string.IsNullOrWhiteSpace(userName) || userName.Contains('@') ||
                (!string.IsNullOrWhiteSpace(email) && string.Equals(userName, email, StringComparison.OrdinalIgnoreCase)))
                return null;
            return userName;
        }
    }
}
