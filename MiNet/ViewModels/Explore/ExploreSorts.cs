namespace MiNet.ViewModels.Explore
{
    /// <summary>Ranking modes accepted by the Explore page.</summary>
    public static class ExploreSorts
    {
        public const string MostStars = "stars";
        public const string Rising = "rising";

        public static bool IsValid(string? sort) => sort == MostStars || sort == Rising;
    }
}
