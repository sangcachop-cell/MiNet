using System.Data;
using System.Data.Common;
using System.Globalization;
using System.Security.Cryptography;
using System.Text;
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

        public static int ComputeLockId(string resource)
        {
            var hash = SHA256.HashData(Encoding.UTF8.GetBytes(resource));
            // Oracle DBMS_LOCK.REQUEST accepts integer IDs in 0..1073741823 without calling ALLOCATE_UNIQUE (which auto-commits).
            return BitConverter.ToInt32(hash, 0) & 0x3FFFFFFF;
        }

        public static async Task LockAsync(AppDbContext context, string resource, int timeoutSeconds = 10)
        {
            if (!context.Database.IsRelational())
                return;

            var lockId = ComputeLockId(resource);
            // Transaction-owned locks also cover absent rows, without requiring a schema change.
            // DBMS_LOCK.REQUEST returns 0 on acquire and 4 when already owned by this session/transaction.
            await context.Database.ExecuteSqlInterpolatedAsync($"""
                DECLARE
                    v_res INTEGER;
                BEGIN
                    v_res := DBMS_LOCK.REQUEST(
                        id => {lockId},
                        lockmode => DBMS_LOCK.X_MODE,
                        timeout => {timeoutSeconds},
                        release_on_commit => TRUE
                    );
                    IF v_res NOT IN (0, 4) THEN
                        RAISE_APPLICATION_ERROR(-20001, 'Could not acquire the operation lock (code=' || v_res || ').');
                    END IF;
                END;
                """);
        }

        public static async Task LockUserRowAsync(AppDbContext context, int userId)
        {
            if (!context.Database.IsRelational())
                return;

            await context.Database.ExecuteSqlInterpolatedAsync($"""
                DECLARE
                    v_id NUMBER;
                BEGIN
                    SELECT "Id" INTO v_id FROM "Users" WHERE "Id" = {userId} FOR UPDATE;
                EXCEPTION
                    WHEN NO_DATA_FOUND THEN NULL;
                END;
                """);
        }

        public static async Task<bool> TryAcquireSessionLockAsync(
            DbConnection connection,
            string resource,
            CancellationToken cancellationToken)
        {
            if (connection.State != ConnectionState.Open)
                await connection.OpenAsync(cancellationToken);

            var lockId = ComputeLockId(resource);
            await using var cmd = connection.CreateCommand();
            cmd.CommandText = "BEGIN :p_res := DBMS_LOCK.REQUEST(id => :p_id, lockmode => DBMS_LOCK.X_MODE, timeout => 0, release_on_commit => FALSE); END;";

            var resParam = cmd.CreateParameter();
            resParam.ParameterName = "p_res";
            resParam.DbType = DbType.Int32;
            resParam.Direction = ParameterDirection.Output;
            cmd.Parameters.Add(resParam);

            var idParam = cmd.CreateParameter();
            idParam.ParameterName = "p_id";
            idParam.DbType = DbType.Int32;
            idParam.Value = lockId;
            cmd.Parameters.Add(idParam);

            await cmd.ExecuteNonQueryAsync(cancellationToken);
            return int.TryParse(resParam.Value?.ToString(), NumberStyles.Integer, CultureInfo.InvariantCulture, out var code)
                && code == 0;
        }

        public static async Task ReleaseSessionLockAsync(DbConnection connection, string resource)
        {
            if (connection.State != ConnectionState.Open)
                return;

            var lockId = ComputeLockId(resource);
            await using var cmd = connection.CreateCommand();
            cmd.CommandText = "BEGIN :p_res := DBMS_LOCK.RELEASE(id => :p_id); END;";

            var resParam = cmd.CreateParameter();
            resParam.ParameterName = "p_res";
            resParam.DbType = DbType.Int32;
            resParam.Direction = ParameterDirection.Output;
            cmd.Parameters.Add(resParam);

            var idParam = cmd.CreateParameter();
            idParam.ParameterName = "p_id";
            idParam.DbType = DbType.Int32;
            idParam.Value = lockId;
            cmd.Parameters.Add(idParam);

            await cmd.ExecuteNonQueryAsync(CancellationToken.None);
        }
    }
}
