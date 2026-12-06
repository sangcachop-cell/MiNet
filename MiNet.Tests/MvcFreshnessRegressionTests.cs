using System.Net;
using System.Reflection;
using System.Security.Claims;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging.Abstractions;
using MiNet.Controllers;
using MiNet.Data.Helpers.Constants;
using MiNet.Data.Models;
using MiNet.Data.Services;
using MiNet.Tests.Infrastructure;
using MiNet.ViewModels.Home;

namespace MiNet.Tests;

[Collection(SqlIntegrationCollection.Name)]
[Trait("Category", "SqlIntegration")]
public class MvcFreshnessRegressionTests(SqlAppFixture app)
{
    [Fact]
    public async Task ExistingEmailUsernameCookieUsesCurrentDisplayNameForPostAndFriendNotifications()
    {
        var actor = await app.CreateUserAsync(name: "Old display name");
        var recipient = await app.CreateUserAsync();
        var requester = await app.CreateUserAsync();
        await app.WithUserManagerAsync(async manager =>
        {
            var user = await manager.FindByIdAsync(actor.Id.ToString());
            Assert.NotNull(user);
            Assert.True((await manager.SetUserNameAsync(user, actor.Email)).Succeeded);
        });
        using var client = app.CreateClient();
        using var login = await ContractAssertions.MvcLoginAsync(client, actor);
        await ContractAssertions.StatusAsync(login, HttpStatusCode.Redirect);
        var csrf = await ContractAssertions.AntiForgeryAsync(client);
        const string currentName = "Current display name";
        await app.WithDbAsync(db => db.Users.Where(u => u.Id == actor.Id)
            .ExecuteUpdateAsync(s => s.SetProperty(u => u.Name, currentName)));
        var post = await app.SeedPostAsync(recipient.Id, "Cookie notification privacy regression");
        foreach (var action in new[] { "TogglePostLike", "TogglePostFavorite", "AddPostComment" })
        {
            using var result = await client.PostAsync("/Home/" + action, new FormUrlEncodedContent(new Dictionary<string, string>
            {
                ["PostId"] = post.ToString(), ["Content"] = "Comment from an existing cookie",
                ["__RequestVerificationToken"] = csrf
            }));
            await ContractAssertions.StatusAsync(result, HttpStatusCode.OK);
        }
        using var sent = await client.PostAsync("/Friends/SendFriendRequest", new FormUrlEncodedContent(new Dictionary<string, string>
        {
            ["receiverId"] = recipient.Id.ToString(), ["__RequestVerificationToken"] = csrf
        }));
        await ContractAssertions.StatusAsync(sent, HttpStatusCode.Redirect);
        var requestId = await app.WithDbAsync(async db =>
        {
            var request = new FriendRequest { SenderId = requester.Id, ReceiverId = actor.Id, Status = FriendshipStatus.Pending,
                DateCreated = DateTime.Now, DateUpdated = DateTime.Now };
            db.FriendRequests.Add(request);
            await db.SaveChangesAsync();
            return request.Id;
        });
        using var accepted = await client.PostAsync("/Friends/UpdateFriendRequest", new FormUrlEncodedContent(new Dictionary<string, string>
        {
            ["requestId"] = requestId.ToString(), ["status"] = FriendshipStatus.Accepted,
            ["__RequestVerificationToken"] = csrf
        }));
        await ContractAssertions.StatusAsync(accepted, HttpStatusCode.Redirect);
        var notifications = await app.WithDbAsync(db => db.Notifications.AsNoTracking()
            .Where(n => n.UserId == recipient.Id || n.UserId == requester.Id).ToListAsync());
        Assert.Equal(5, notifications.Count);
        Assert.All(notifications, notification =>
        {
            Assert.StartsWith(currentName + " ", notification.Message);
            Assert.DoesNotContain(actor.Email, notification.Message, StringComparison.OrdinalIgnoreCase);
            Assert.DoesNotContain("Old display name", notification.Message);
            Assert.Contains(app.Push.Calls, call => call.UserId == notification.UserId && call.Body == notification.Message);
        });
    }

    [Theory]
    [InlineData("private")]
    [InlineData("deleted")]
    [InlineData("reported")]
    public async Task CommentRemovalRechecksFreshSqlStateAfterAnotherWriterHidesThePost(string state)
    {
        var owner = await app.CreateUserAsync();
        var commenter = await app.CreateUserAsync();
        var postId = await app.SeedPostAsync(owner.Id, "Never return this content once hidden");
        var reporters = state == "reported"
            ? await Task.WhenAll(Enumerable.Range(0, 5).Select(_ => app.CreateUserAsync()))
            : Array.Empty<TestAccount>();
        var commentId = await app.WithDbAsync(async db =>
        {
            var comment = new Comment { PostId = postId, UserId = commenter.Id, Content = "Previously public comment",
                DateCreated = DateTime.Now, DateUpdated = DateTime.Now };
            db.Comments.Add(comment);
            await db.SaveChangesAsync();
            return comment.Id;
        });
        using var scope = app.Services.CreateScope();
        var real = scope.ServiceProvider.GetRequiredService<IPostsService>();
        var wrapped = DispatchProxy.Create<IPostsService, AfterRemovalProxy>();
        var proxy = (AfterRemovalProxy)wrapped;
        proxy.Inner = real;
        proxy.AfterRemoval = () => app.WithDbAsync(async db =>
        {
            if (state == "private") await db.Posts.Where(p => p.Id == postId).ExecuteUpdateAsync(s => s.SetProperty(p => p.IsPrivate, true));
            else if (state == "deleted") await db.Posts.Where(p => p.Id == postId).ExecuteUpdateAsync(s => s.SetProperty(p => p.IsDeleted, true));
            else
            {
                db.Reports.AddRange(reporters.Select(user => new Report { PostId = postId, UserId = user.Id, DateCreated = DateTime.Now }));
                await db.SaveChangesAsync();
            }
        });
        var controller = new HomeController(NullLogger<HomeController>.Instance, wrapped, null!, null!, null!, null!)
        {
            ControllerContext = new ControllerContext
            {
                HttpContext = new DefaultHttpContext
                {
                    User = new ClaimsPrincipal(new ClaimsIdentity(new[] { new Claim(ClaimTypes.NameIdentifier, commenter.Id.ToString()) }, "Test"))
                }
            }
        };
        var result = await controller.RemovePostComment(new RemoveCommentVM { CommentId = commentId });
        if (state == "private") Assert.IsType<ForbidResult>(result);
        else Assert.IsType<NotFoundResult>(result);
        Assert.False(await app.WithDbAsync(db => db.Comments.AnyAsync(c => c.Id == commentId)));
    }

    public class AfterRemovalProxy : DispatchProxy
    {
        public IPostsService Inner { get; set; } = null!;
        public Func<Task> AfterRemoval { get; set; } = null!;
        protected override object? Invoke(MethodInfo? targetMethod, object?[]? args)
        {
            if (targetMethod?.Name == nameof(IPostsService.RemovePostCommentAsync))
                return RemoveAsync((int)args![0]!);
            return targetMethod!.Invoke(Inner, args);
        }
        private async Task RemoveAsync(int id)
        {
            await Inner.RemovePostCommentAsync(id);
            await AfterRemoval();
        }
    }
}
