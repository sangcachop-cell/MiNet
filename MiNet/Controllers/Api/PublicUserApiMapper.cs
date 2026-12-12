using MiNet.Data.Dtos.Api;

namespace MiNet.Controllers.Api
{
    internal static class PublicUserApiMapper
    {
        public static string? UserName(string? userName, string? email = null) =>
            MiNet.Data.Helpers.PublicIdentity.UserName(userName, email);

        public static T Sanitize<T>(T user) where T : PublicUserSummaryApiDto
        {
            user.UserName = UserName(user.UserName);
            return user;
        }
    }
}
