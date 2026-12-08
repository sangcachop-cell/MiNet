namespace MiNet.ViewModels.Friends
{
    public class UserWithFriendsCountVM
    {
        public int UserId { get; set; }
        public string FullName { get; set; } = string.Empty;
        public string? ProfilePictureUrl { get; set; }
        public int FriendsCount { get; set; }
        public int SharedLanguages { get; set; }

        public string FriendsCountDisplay =>
            FriendsCount == 0 ? "No followers" :
            FriendsCount == 1 ? "1 follower" :
            $"{FriendsCount} followers";

        // Shown instead of the follower count when both users linked GitHub
        public string? SharedLanguagesDisplay =>
            SharedLanguages == 0 ? null :
            SharedLanguages == 1 ? "1 language in common" :
            $"{SharedLanguages} languages in common";
    }
}
