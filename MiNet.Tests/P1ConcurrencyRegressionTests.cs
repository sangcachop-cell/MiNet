using System.Data.Common;
using Microsoft.AspNetCore.SignalR;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Diagnostics;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;
using MiNet.Data;
using MiNet.Data.Helpers.Constants;
using MiNet.Data.Hubs;
using MiNet.Data.Models;
using MiNet.Data.Services;
using MiNet.Tests.Infrastructure;

namespace MiNet.Tests;

[Collection(SqlIntegrationCollection.Name)]
[Trait("Category", "SqlIntegration")]
public class P1ConcurrencyRegressionTests(SqlAppFixture app)
{
    [Fact]
    public async Task ConcurrentDuplicateReportsPersistOnlyOneRow()
    {
        var owner = await app.CreateUserAsync();
        var reporter = await app.CreateUserAsync();
        var post = await app.SeedPostAsync(owner.Id, "Duplicate report concurrency");
        var results = await Task.WhenAll(Enumerable.Range(0, 8)
            .Select(_ => PostsAsync(service => service.ReportPostAsync(post, reporter.Id))));
        Assert.Equal(1, results.Count(result => result == PostReportResult.Reported));
        Assert.Equal(7, results.Count(result => result == PostReportResult.AlreadyReported));
        await app.WithDbAsync(async db =>
        {
            Assert.Equal(1, await db.Reports.CountAsync(r => r.PostId == post));
            Assert.Equal(1, await db.Posts.Where(p => p.Id == post).Select(p => p.NrOfReports).SingleAsync());
        });
    }

    [Fact]
    public async Task ConcurrentDistinctReportsStopAtFiveAndHideThePost()
    {
        var owner = await app.CreateUserAsync();
        var reporters = await Task.WhenAll(Enumerable.Range(0, 9).Select(_ => app.CreateUserAsync()));
        var post = await app.SeedPostAsync(owner.Id, "Report threshold concurrency");
        var results = await Task.WhenAll(reporters.Select(reporter => PostsAsync(service => service.ReportPostAsync(post, reporter.Id))));
        Assert.Equal(5, results.Count(result => result == PostReportResult.Reported));
        Assert.Equal(4, results.Count(result => result == PostReportResult.PostUnavailable));
        await app.WithDbAsync(async db =>
        {
            Assert.Equal(5, await db.Reports.CountAsync(r => r.PostId == post));
            Assert.Equal(5, await db.Posts.Where(p => p.Id == post).Select(p => p.NrOfReports).SingleAsync());
        });
        using var viewer = await app.AuthenticatedClientAsync(reporters[0]);
        using var hidden = await viewer.GetAsync($"/api/posts/{post}");
        await ContractAssertions.ProblemAsync(hidden, System.Net.HttpStatusCode.NotFound);
    }

    [Fact]
    public async Task ReadAllLeavesNotificationInsertedAfterItsSnapshotUnread()
    {
        var owner = await app.CreateUserAsync();
        var other = await app.CreateUserAsync();
        var oldId = await InsertNotificationAsync(owner.Id, "Before the read-all snapshot");
        var otherId = await InsertNotificationAsync(other.Id, "Another recipient");
        var connection = await app.WithDbAsync(db => Task.FromResult(db.Database.GetConnectionString()!));
        var gate = new NotificationUpdateGate();
        await using var db = new AppDbContext(new DbContextOptionsBuilder<AppDbContext>()
            .UseOracle(connection).AddInterceptors(gate).Options);
        using var scope = app.Services.CreateScope();
        var service = new NotificationsService(db,
            scope.ServiceProvider.GetRequiredService<IHubContext<NotificationHub>>(),
            scope.ServiceProvider.GetRequiredService<IPushNotificationService>(),
            scope.ServiceProvider.GetRequiredService<ILogger<NotificationsService>>());
        var pendingReadAll = service.MarkAllAsReadAsync(owner.Id);
        int newId;
        try
        {
            await gate.Entered.Task.WaitAsync(TimeSpan.FromSeconds(20));
            newId = await InsertNotificationAsync(owner.Id, "Arrived after the read-all snapshot");
        }
        finally { gate.Release.TrySetResult(true); }
        Assert.Equal(1, await pendingReadAll.WaitAsync(TimeSpan.FromSeconds(20)));
        await app.WithDbAsync(async actual =>
        {
            Assert.True(await actual.Notifications.Where(n => n.Id == oldId).Select(n => n.IsRead).SingleAsync());
            Assert.False(await actual.Notifications.Where(n => n.Id == newId).Select(n => n.IsRead).SingleAsync());
            Assert.False(await actual.Notifications.Where(n => n.Id == otherId).Select(n => n.IsRead).SingleAsync());
        });
    }

    private async Task<T> PostsAsync<T>(Func<IPostsService, Task<T>> action)
    {
        using var scope = app.Services.CreateScope();
        return await action(scope.ServiceProvider.GetRequiredService<IPostsService>());
    }
    private Task<int> InsertNotificationAsync(int userId, string message) => app.WithDbAsync(async db =>
    {
        var row = new Notification { UserId = userId, Message = message, Type = NotificationType.Like,
            DateCreated = DateTime.Now, DateUpdated = DateTime.Now };
        db.Notifications.Add(row);
        await db.SaveChangesAsync();
        return row.Id;
    });

    private sealed class NotificationUpdateGate : DbCommandInterceptor
    {
        public TaskCompletionSource<bool> Entered { get; } = new(TaskCreationOptions.RunContinuationsAsynchronously);
        public TaskCompletionSource<bool> Release { get; } = new(TaskCreationOptions.RunContinuationsAsynchronously);
        public override async ValueTask<InterceptionResult<int>> NonQueryExecutingAsync(DbCommand command,
            CommandEventData eventData, InterceptionResult<int> result, CancellationToken cancellationToken = default)
        {
            if (command.CommandText.Contains("UPDATE", StringComparison.OrdinalIgnoreCase) &&
                command.CommandText.Contains("\"Notifications\"", StringComparison.Ordinal) &&
                command.CommandText.Contains("\"IsRead\"", StringComparison.Ordinal))
            {
                Entered.TrySetResult(true);
                await Release.Task.WaitAsync(TimeSpan.FromSeconds(20), cancellationToken);
            }
            return result;
        }
    }
}
