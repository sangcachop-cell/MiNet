using Microsoft.EntityFrameworkCore;
using MiNet.Data.Helpers.Constants;
using MiNet.Data.Models;

namespace MiNet.Data.Services
{
    internal static class ParityQueries
    {
        public static (int Skip, int Take) Page(int skip, int take) =>
            (Math.Max(0, skip), take < 1 ? 20 : Math.Min(take, 50));

        public static IQueryable<User> ActiveUsers(AppDbContext context)
        {
            var now = new DateTimeOffset(DateTime.Now);
            return context.Users.Where(u => !u.IsDeleted &&
                (!u.LockoutEnabled || u.LockoutEnd == null || u.LockoutEnd < now));
        }

        public static IQueryable<User> PublicUsers(AppDbContext context)
        {
            var adminRoleIds = context.Roles.Where(r => r.Name == AppRoles.Admin).Select(r => r.Id);
            return ActiveUsers(context).Where(u => !context.UserRoles.Any(
                role => role.UserId == u.Id && adminRoleIds.Contains(role.RoleId)));
        }

        public static IQueryable<Post> VisiblePosts(AppDbContext context, int viewerUserId)
        {
            var activeUserIds = ActiveUsers(context).Select(u => u.Id);
            return context.Posts.Where(p => !p.IsDeleted && p.Reports.Count < 5 &&
                (!p.IsPrivate || p.UserId == viewerUserId) && activeUserIds.Contains(p.UserId));
        }

        public static IQueryable<Post> WithPostDetails(IQueryable<Post> query)
        {
            var now = new DateTimeOffset(DateTime.Now);
            return query
                .AsNoTracking()
                .AsSplitQuery()
                .Include(p => p.User)
                .Include(p => p.Likes)
                .Include(p => p.Favorites)
                .Include(p => p.Comments.Where(c => !c.User.IsDeleted &&
                    (!c.User.LockoutEnabled || c.User.LockoutEnd == null || c.User.LockoutEnd <= now)))
                    .ThenInclude(c => c.User)
                .Include(p => p.Reports)
                .Include(p => p.RepoShare);
        }

        public static async Task LockAsync(AppDbContext context, string resource)
        {
            if (!context.Database.IsSqlServer())
                return;

            // Transaction-owned locks also cover absent rows, without requiring a schema change.
            await context.Database.ExecuteSqlInterpolatedAsync($@"
                DECLARE @result int;
                EXEC @result = sys.sp_getapplock @Resource = {resource},
                    @LockMode = 'Exclusive', @LockOwner = 'Transaction', @LockTimeout = 10000;
                IF @result < 0 THROW 51000, 'Could not acquire the operation lock.', 1;");
        }
    }
}
