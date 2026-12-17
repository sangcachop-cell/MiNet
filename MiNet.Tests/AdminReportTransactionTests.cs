using System.Data.Common;
using Microsoft.AspNetCore.Identity;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Diagnostics;
using Microsoft.Extensions.DependencyInjection;
using MiNet.Data;
using MiNet.Data.Models;
using MiNet.Data.Services;
using MiNet.Tests.Infrastructure;

namespace MiNet.Tests;

[Collection(SqlIntegrationCollection.Name)]
[Trait("Category", "SqlIntegration")]
public class AdminReportTransactionTests(SqlAppFixture app)
{
    [Fact]
    public async Task RejectFailureRollsBackCounterAndPreservesEveryReport()
    {
        var (post, _) = await ReportedPostAsync();
        var connection = await ConnectionAsync();
        await using var db = new AppDbContext(new DbContextOptionsBuilder<AppDbContext>()
            .UseOracle(connection).AddInterceptors(new FailReportDelete()).Options);
        using var scope = app.Services.CreateScope();
        var admin = Admin(db, scope.ServiceProvider);
        var failure = await Assert.ThrowsAsync<DbUpdateException>(() => admin.RejectReportAsync(post));
        Assert.Contains("Injected report delete failure", failure.ToString());
        await AssertCountsAsync(post, 2);
    }

    [Fact]
    public async Task RejectAndNewReportSerializeOnTheSamePostResource()
    {
        var (post, nextReporter) = await ReportedPostAsync();
        var connection = await ConnectionAsync();
        var gate = new ReportsReadGate();
        await using var db = new AppDbContext(new DbContextOptionsBuilder<AppDbContext>()
            .UseOracle(connection).AddInterceptors(gate).Options);
        using var scope = app.Services.CreateScope();
        var pendingReject = Admin(db, scope.ServiceProvider).RejectReportAsync(post);
        Task<PostReportResult>? pendingReport = null;
        try
        {
            await gate.Entered.Task.WaitAsync(TimeSpan.FromSeconds(20));
            await app.WithDbAsync(async probe =>
            {
                await probe.Database.OpenConnectionAsync();
                var acquired = await ParityQueries.TryAcquireSessionLockAsync(
                    probe.Database.GetDbConnection(), $"minet:post:{post}", CancellationToken.None);
                Assert.False(acquired);
            });
            pendingReport = ReportAsync(post, nextReporter.Id);
        }
        finally
        {
            gate.Release.TrySetResult(true);
            await pendingReject.WaitAsync(TimeSpan.FromSeconds(20));
        }
        Assert.NotNull(pendingReport);
        Assert.Equal(PostReportResult.Reported, await pendingReport.WaitAsync(TimeSpan.FromSeconds(20)));
        await AssertCountsAsync(post, 1);
        await app.WithDbAsync(async actual => Assert.Equal(nextReporter.Id,
            await actual.Reports.Where(r => r.PostId == post).Select(r => r.UserId).SingleAsync()));
    }

    [Fact]
    public async Task RejectIsIdempotentScopedToOnePostAndDoesNotOverwriteFreshFields()
    {
        var (post, _) = await ReportedPostAsync();
        var (other, _) = await ReportedPostAsync();
        using var scope = app.Services.CreateScope();
        var db = scope.ServiceProvider.GetRequiredService<AppDbContext>();
        await db.Posts.SingleAsync(p => p.Id == post);
        var changedAt = DateTime.Now;
        await app.WithDbAsync(actual => actual.Posts.Where(p => p.Id == post).ExecuteUpdateAsync(s => s
            .SetProperty(p => p.Content, "Changed in another request")
            .SetProperty(p => p.IsPrivate, true).SetProperty(p => p.IsDeleted, true)
            .SetProperty(p => p.DateUpdate, changedAt)));
        var admin = scope.ServiceProvider.GetRequiredService<IAdminService>();
        await admin.RejectReportAsync(post);
        await admin.RejectReportAsync(post);
        await admin.RejectReportAsync(int.MaxValue);
        await AssertCountsAsync(post, 0);
        await AssertCountsAsync(other, 2);
        await app.WithDbAsync(async actual =>
        {
            var saved = await actual.Posts.SingleAsync(p => p.Id == post);
            Assert.Equal("Changed in another request", saved.Content);
            Assert.True(saved.IsPrivate);
            Assert.True(saved.IsDeleted);
            Assert.Equal(changedAt, saved.DateUpdate);
        });
    }

    [Fact]
    public async Task RejectResetsFreshReportsWhenTheContextPreviouslyTrackedZero()
    {
        var owner = await app.CreateUserAsync();
        var reporter = await app.CreateUserAsync();
        var post = await app.SeedPostAsync(owner.Id, "Pretracked zero report counter");
        using var scope = app.Services.CreateScope();
        var db = scope.ServiceProvider.GetRequiredService<AppDbContext>();
        Assert.Equal(0, (await db.Posts.SingleAsync(p => p.Id == post)).NrOfReports);
        Assert.Equal(PostReportResult.Reported, await ReportAsync(post, reporter.Id));
        await scope.ServiceProvider.GetRequiredService<IAdminService>().RejectReportAsync(post);
        await AssertCountsAsync(post, 0);
    }

    private async Task<(int Post, TestAccount NextReporter)> ReportedPostAsync()
    {
        var owner = await app.CreateUserAsync();
        var reporter1 = await app.CreateUserAsync();
        var reporter2 = await app.CreateUserAsync();
        var next = await app.CreateUserAsync();
        var post = await app.SeedPostAsync(owner.Id, "Admin report transaction control");
        Assert.Equal(PostReportResult.Reported, await ReportAsync(post, reporter1.Id));
        Assert.Equal(PostReportResult.Reported, await ReportAsync(post, reporter2.Id));
        return (post, next);
    }

    private async Task<PostReportResult> ReportAsync(int post, int user)
    {
        using var scope = app.Services.CreateScope();
        return await scope.ServiceProvider.GetRequiredService<IPostsService>().ReportPostAsync(post, user);
    }

    private Task<string> ConnectionAsync() => app.WithDbAsync(db => Task.FromResult(db.Database.GetConnectionString()!));

    private Task AssertCountsAsync(int post, int expected) => app.WithDbAsync(async actual =>
    {
        Assert.Equal(expected, await actual.Reports.CountAsync(r => r.PostId == post));
        Assert.Equal(expected, await actual.Posts.Where(p => p.Id == post).Select(p => p.NrOfReports).SingleAsync());
    });

    private static AdminService Admin(AppDbContext db, IServiceProvider services) => new(db,
        services.GetRequiredService<UserManager<User>>(),
        services.GetRequiredService<IChatConnectionTracker>(),
        services.GetRequiredService<IChatService>(),
        services.GetRequiredService<IAccountConnectionRegistry>(),
        services.GetRequiredService<IFilesService>(),
        services.GetRequiredService<IHashtagsService>(),
        services.GetRequiredService<Microsoft.Extensions.Logging.ILogger<AdminService>>());

    private sealed class FailReportDelete : DbCommandInterceptor
    {
        public override ValueTask<InterceptionResult<DbDataReader>> ReaderExecutingAsync(DbCommand command,
            CommandEventData eventData, InterceptionResult<DbDataReader> result, CancellationToken cancellationToken = default)
        {
            if (command.CommandText.Contains("DELETE FROM \"Reports\"", StringComparison.OrdinalIgnoreCase))
                throw new InvalidOperationException("Injected report delete failure");
            return ValueTask.FromResult(result);
        }

        public override ValueTask<InterceptionResult<int>> NonQueryExecutingAsync(DbCommand command,
            CommandEventData eventData, InterceptionResult<int> result, CancellationToken cancellationToken = default)
        {
            if (command.CommandText.Contains("DELETE FROM \"Reports\"", StringComparison.OrdinalIgnoreCase))
                throw new InvalidOperationException("Injected report delete failure");
            return ValueTask.FromResult(result);
        }
    }

    private sealed class ReportsReadGate : DbCommandInterceptor
    {
        public TaskCompletionSource<bool> Entered { get; } = new(TaskCreationOptions.RunContinuationsAsynchronously);
        public TaskCompletionSource<bool> Release { get; } = new(TaskCreationOptions.RunContinuationsAsynchronously);
        public override async ValueTask<InterceptionResult<DbDataReader>> ReaderExecutingAsync(DbCommand command,
            CommandEventData eventData, InterceptionResult<DbDataReader> result, CancellationToken cancellationToken = default)
        {
            if (command.CommandText.Contains("FROM \"Reports\"", StringComparison.OrdinalIgnoreCase) &&
                command.CommandText.TrimStart().StartsWith("SELECT", StringComparison.OrdinalIgnoreCase))
            {
                Entered.TrySetResult(true);
                await Release.Task.WaitAsync(TimeSpan.FromSeconds(20), cancellationToken);
            }
            return result;
        }
    }
}
