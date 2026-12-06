using System.Data.Common;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Diagnostics;
using Microsoft.Extensions.Caching.Memory;
using Microsoft.Extensions.DependencyInjection;
using MiNet.Data;
using MiNet.Data.Dtos;
using MiNet.Data.Dtos.Api;
using MiNet.Data.Helpers.Constants;
using MiNet.Data.Models;
using MiNet.Data.Services;
using MiNet.Tests.Infrastructure;

namespace MiNet.Tests;

[Collection(SqlIntegrationCollection.Name)]
[Trait("Category", "SqlIntegration")]
public class DigestRegressionTests(SqlAppFixture app)
{
    [Fact]
    public async Task OnlyDueActiveNonAdminsReceiveDigestWithTopTwoLanguages()
    {
        var active = await app.CreateUserAsync();
        var generic = await app.CreateUserAsync();
        var deleted = await app.CreateUserAsync();
        var locked = await app.CreateUserAsync();
        var expired = await app.CreateUserAsync();
        var disabledLockout = await app.CreateUserAsync();
        var admin = await app.CreateUserAsync(AppRoles.Admin);
        var dualRole = await app.CreateUserAsync(AppRoles.Admin);
        var recent = await app.CreateUserAsync();
        var old = await app.CreateUserAsync();
        var now = DateTime.Now;
        var ids = new[] { active.Id, generic.Id, deleted.Id, locked.Id, expired.Id,
            disabledLockout.Id, admin.Id, dualRole.Id, recent.Id, old.Id };
        await app.WithUserManagerAsync(async users =>
            Assert.True((await users.AddToRoleAsync((await users.FindByIdAsync(dualRole.Id.ToString()))!, AppRoles.User)).Succeeded));
        await app.WithDbAsync(async db =>
        {
            await db.Users.Where(u => u.Id == deleted.Id).ExecuteUpdateAsync(s => s.SetProperty(u => u.IsDeleted, true));
            await db.Users.Where(u => u.Id == locked.Id).ExecuteUpdateAsync(s => s.SetProperty(u => u.LockoutEnd, new DateTimeOffset(now.AddHours(1))));
            await db.Users.Where(u => u.Id == expired.Id).ExecuteUpdateAsync(s => s.SetProperty(u => u.LockoutEnd, new DateTimeOffset(now.AddHours(-1))));
            await db.Users.Where(u => u.Id == disabledLockout.Id).ExecuteUpdateAsync(s => s
                .SetProperty(u => u.LockoutEnabled, false).SetProperty(u => u.LockoutEnd, new DateTimeOffset(now.AddHours(1))));
            db.UserLanguages.AddRange(
                new UserLanguage { UserId = active.Id, Language = "C#", RepoCount = 1 },
                new UserLanguage { UserId = active.Id, Language = "TypeScript", RepoCount = 4 },
                new UserLanguage { UserId = active.Id, Language = "Rust", RepoCount = 4 });
            db.Notifications.AddRange(Marker(recent.Id, now.AddDays(-6)), Marker(old.Id, now.AddDays(-6).AddSeconds(-1)));
            await db.SaveChangesAsync();
        });
        using var scope = app.Services.CreateScope();
        using var cache = new MemoryCache(new MemoryCacheOptions());
        var service = new DigestService(scope.ServiceProvider.GetRequiredService<AppDbContext>(),
            new RecordingGitHub(), scope.ServiceProvider.GetRequiredService<INotificationsService>(), cache);
        await service.SendWeeklyDigestsAsync(now);
        var received = await app.WithDbAsync(db => db.Notifications.AsNoTracking()
            .Where(n => ids.Contains(n.UserId) && n.Type == NotificationType.WeeklyDigest && n.DateCreated >= now)
            .ToListAsync());
        Assert.Equal(new[] { active.Id, generic.Id, expired.Id, disabledLockout.Id, old.Id }.Order(),
            received.Select(n => n.UserId).Order());
        var activeMessage = Assert.Single(received, n => n.UserId == active.Id).Message;
        Assert.Contains("Rust:", activeMessage);
        Assert.Contains("TypeScript:", activeMessage);
        Assert.DoesNotContain("C#:", activeMessage);
        Assert.True(activeMessage.IndexOf("Rust:", StringComparison.Ordinal) < activeMessage.IndexOf("TypeScript:", StringComparison.Ordinal));
        Assert.Contains("Top repos:", Assert.Single(received, n => n.UserId == generic.Id).Message);
        await service.SendWeeklyDigestsAsync(now);
        await app.WithDbAsync(async db => Assert.Equal(received.Count,
            await db.Notifications.CountAsync(n => ids.Contains(n.UserId) && n.Type == NotificationType.WeeklyDigest && n.DateCreated >= now)));
    }

    [Fact]
    public async Task LanguagePreparationUsesTwoSelectsRegardlessOfRecipientCount()
    {
        await app.CreateUserAsync();
        var connection = await app.WithDbAsync(db => Task.FromResult(db.Database.GetConnectionString()!));
        var counter = new SqlCounter();
        await using var db = new AppDbContext(new DbContextOptionsBuilder<AppDbContext>()
            .UseSqlServer(connection).AddInterceptors(counter).Options);
        using var cache = new MemoryCache(new MemoryCacheOptions());
        var notifications = new RecordingNotifications();
        var service = new DigestService(db, new RecordingGitHub(), notifications, cache);
        await service.SendWeeklyDigestsAsync(DateTime.Now);
        var firstRecipients = notifications.Sent.Count;
        Assert.True(firstRecipients > 0);
        AssertPreparation(counter);
        for (var i = 0; i < 5; i++)
        {
            var user = await app.CreateUserAsync();
            await app.WithDbAsync(async actual =>
            {
                actual.UserLanguages.Add(new UserLanguage { UserId = user.Id, Language = "Rust", RepoCount = 2 });
                await actual.SaveChangesAsync();
            });
        }
        counter.Commands.Clear();
        notifications.Sent.Clear();
        await service.SendWeeklyDigestsAsync(DateTime.Now);
        Assert.Equal(firstRecipients + 5, notifications.Sent.Count);
        AssertPreparation(counter);
    }

    [Fact]
    public async Task GitHubFailureDoesNotCreateMarkerAndSuccessfulRetryIsNotCachedOut()
    {
        var owner = await app.CreateUserAsync();
        var now = DateTime.Now;
        using var scope = app.Services.CreateScope();
        using var cache = new MemoryCache(new MemoryCacheOptions());
        var github = new RecordingGitHub { Fail = true };
        var service = new DigestService(scope.ServiceProvider.GetRequiredService<AppDbContext>(),
            github, scope.ServiceProvider.GetRequiredService<INotificationsService>(), cache);
        await service.SendWeeklyDigestsAsync(now);
        await app.WithDbAsync(async db => Assert.False(await db.Notifications.AnyAsync(n => n.UserId == owner.Id && n.Type == NotificationType.WeeklyDigest)));
        github.Fail = false;
        await service.SendWeeklyDigestsAsync(now);
        await app.WithDbAsync(async db => Assert.Equal(1,
            await db.Notifications.CountAsync(n => n.UserId == owner.Id && n.Type == NotificationType.WeeklyDigest)));
        Assert.True(github.SearchCalls >= 2);
    }

    private static Notification Marker(int user, DateTime date) => new()
    {
        UserId = user, Type = NotificationType.WeeklyDigest, Message = "Existing digest marker",
        DateCreated = date, DateUpdated = date
    };

    private static void AssertPreparation(SqlCounter counter)
    {
        Assert.Equal(2, counter.Commands.Count);
        Assert.Single(counter.Commands, sql => sql.Contains("[UserLanguages]", StringComparison.Ordinal));
        Assert.All(counter.Commands, sql => Assert.StartsWith("SELECT", sql.TrimStart()));
    }

    private sealed class SqlCounter : DbCommandInterceptor
    {
        public List<string> Commands { get; } = [];
        public override ValueTask<InterceptionResult<DbDataReader>> ReaderExecutingAsync(DbCommand command,
            CommandEventData eventData, InterceptionResult<DbDataReader> result, CancellationToken cancellationToken = default)
        { Commands.Add(command.CommandText); return ValueTask.FromResult(result); }
        public override ValueTask<InterceptionResult<int>> NonQueryExecutingAsync(DbCommand command,
            CommandEventData eventData, InterceptionResult<int> result, CancellationToken cancellationToken = default)
        { Commands.Add(command.CommandText); return ValueTask.FromResult(result); }
        public override ValueTask<InterceptionResult<object>> ScalarExecutingAsync(DbCommand command,
            CommandEventData eventData, InterceptionResult<object> result, CancellationToken cancellationToken = default)
        { Commands.Add(command.CommandText); return ValueTask.FromResult(result); }
    }

    private sealed class RecordingGitHub : IGitHubService
    {
        public bool Fail { get; set; }
        public int SearchCalls { get; private set; }
        public Task<GitHubRepoSearchResult> SearchTopReposAsync(DateTime from, DateTime to, string? language, int perPage = 25)
        {
            SearchCalls++;
            return Task.FromResult(Fail ? new GitHubRepoSearchResult { Error = "Test rate limit", RateLimited = true }
                : new GitHubRepoSearchResult { Items = [new GitHubRepoDto { FullName = "audit/" + (language ?? "generic"), Stars = 123 }] });
        }
        public Task<GitHubRepoDto?> GetRepoOfTheDayAsync(DateTime today) => Task.FromResult<GitHubRepoDto?>(null);
        public Task<GitHubUserLanguagesResult> GetUserLanguagesAsync(string login) => throw new NotSupportedException();
        public Task<List<LanguageMomentumDto>> GetLanguageMomentumAsync(DateTime today, int windowDays = 30) => throw new NotSupportedException();
    }

    private sealed class RecordingNotifications : INotificationsService
    {
        public List<(int User, string Message)> Sent { get; } = [];
        public Task AddCustomNotificationAsync(int userId, string notificationType, string message, int? postId = null)
        { Sent.Add((userId, message)); return Task.CompletedTask; }
        public Task AddNewNotificationAsync(int userId, string notificationType, string userName, int? postId) => throw new NotSupportedException();
        public Task<int> GetUnreadNotificationsCountAsync(int userId) => throw new NotSupportedException();
        public Task<List<Notification>> GetNotifications(int userId) => throw new NotSupportedException();
        public Task<NotificationsResponseApiDto> GetNotificationsPageAsync(int userId, int skip = 0, int take = 20) => throw new NotSupportedException();
        public Task<int> MarkAllAsReadAsync(int userId) => throw new NotSupportedException();
        public Task<Notification?> GetNotificationByIdAsync(int notificationId) => throw new NotSupportedException();
        public Task SetNotificationAsReadAsync(int notificationId) => throw new NotSupportedException();
    }
}
