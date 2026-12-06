using System.Net;
using System.Reflection;
using System.Security.Claims;
using System.Text.RegularExpressions;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.WebUtilities;
using Microsoft.EntityFrameworkCore;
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
public class MvcSecurityRegressionTests(SqlAppFixture app)
{
    [Theory]
    [InlineData("/Authentication/Login")]
    [InlineData("/Authentication/Register")]
    public async Task AnonymousFormPostsWithoutCsrfAreRejected(string path)
    {
        using var client = app.CreateClient();
        using var response = await client.PostAsync(path, new FormUrlEncodedContent(new Dictionary<string, string>
        {
            ["Email"] = "csrf-test@example.invalid",
            ["Password"] = "AuditTest@1234!"
        }));
        await ContractAssertions.StatusAsync(response, HttpStatusCode.BadRequest);
    }

    [Fact]
    public async Task AdminFirstLoginRedirectsDirectlyToAdminAndProtectedPostRequiresCsrf()
    {
        var admin = await app.CreateUserAsync(AppRoles.Admin);
        var victim = await app.CreateUserAsync();
        using var client = app.CreateClient();
        using var login = await ContractAssertions.MvcLoginAsync(client, admin);
        await ContractAssertions.StatusAsync(login, HttpStatusCode.Redirect);
        Assert.True(login.Headers.Location?.OriginalString is "/Admin" or "/Admin/Index");
        using var page = await client.GetAsync("/Admin");
        await ContractAssertions.StatusAsync(page, HttpStatusCode.OK);
        using var denied = await client.PostAsync("/Admin/LockUser", new FormUrlEncodedContent(new Dictionary<string, string>
        {
            ["userId"] = victim.Id.ToString()
        }));
        await ContractAssertions.StatusAsync(denied, HttpStatusCode.BadRequest);
        await app.WithUserManagerAsync(async manager =>
        {
            var account = await manager.FindByIdAsync(victim.Id.ToString());
            Assert.NotNull(account);
            Assert.False(await manager.IsLockedOutAsync(account));
        });
        using var getLogout = await client.GetAsync("/Authentication/Logout");
        await ContractAssertions.StatusAsync(getLogout, HttpStatusCode.MethodNotAllowed);
    }

    [Fact]
    public async Task UserCookieCannotEnterAdminAndAccessDeniedPageReallyReturns403()
    {
        var user = await app.CreateUserAsync();
        using var client = app.CreateClient();
        using var login = await ContractAssertions.MvcLoginAsync(client, user);
        await ContractAssertions.StatusAsync(login, HttpStatusCode.Redirect);
        using var admin = await client.GetAsync("/Admin");
        await ContractAssertions.StatusAsync(admin, HttpStatusCode.Redirect);
        ContractAssertions.RedirectPath(admin, "/Authentication/AccessDenied");
        using var denied = await client.GetAsync(admin.Headers.Location);
        await ContractAssertions.StatusAsync(denied, HttpStatusCode.Forbidden);
    }

    [Fact]
    public async Task ValidCsrfStillCannotDeleteAnotherUsersPost()
    {
        var owner = await app.CreateUserAsync();
        var intruder = await app.CreateUserAsync();
        var postId = await app.SeedPostAsync(owner.Id, "MVC ownership regression");
        using var client = app.CreateClient();
        using var login = await ContractAssertions.MvcLoginAsync(client, intruder);
        await ContractAssertions.StatusAsync(login, HttpStatusCode.Redirect);
        var token = await ContractAssertions.AntiForgeryAsync(client);
        using var response = await client.PostAsync("/Home/PostRemove", new FormUrlEncodedContent(new Dictionary<string, string>
        {
            ["postId"] = postId.ToString(),
            ["__RequestVerificationToken"] = token
        }));
        await ContractAssertions.StatusAsync(response, HttpStatusCode.Redirect);
        ContractAssertions.RedirectPath(response, "/Authentication/AccessDenied");
        Assert.False(await app.WithDbAsync(db => db.Posts.Where(p => p.Id == postId).Select(p => p.IsDeleted).SingleAsync()));
    }

    [Fact]
    public async Task MissingUserDetailsReturns404AndAnonymousMvcStillUsesCookieRedirect()
    {
        using var anonymous = app.CreateClient();
        using var redirected = await anonymous.GetAsync("/Home/Index");
        await ContractAssertions.StatusAsync(redirected, HttpStatusCode.Redirect);
        ContractAssertions.RedirectPath(redirected, "/Authentication/Login");
        var user = await app.CreateUserAsync();
        using var client = app.CreateClient();
        using var login = await ContractAssertions.MvcLoginAsync(client, user);
        await ContractAssertions.StatusAsync(login, HttpStatusCode.Redirect);
        using var missing = await client.GetAsync("/Users/Details");
        await ContractAssertions.StatusAsync(missing, HttpStatusCode.NotFound);
    }

    [Theory]
    [InlineData("TogglePostVisibility")]
    [InlineData("AddPostReport")]
    [InlineData("PostRemove")]
    public async Task PostMutationsPreserveLocalContextAndRejectExternalReturnUrls(string action)
    {
        var owner = await app.CreateUserAsync();
        var actor = action == "AddPostReport" ? await app.CreateUserAsync() : owner;
        using var client = app.CreateClient();
        using var login = await ContractAssertions.MvcLoginAsync(client, actor);
        await ContractAssertions.StatusAsync(login, HttpStatusCode.Redirect);
        var token = await ContractAssertions.AntiForgeryAsync(client);
        const string local = "/Search?q=code%20sample&type=posts&page=3&usersPage=2";
        foreach (var returnUrl in new[] { local, "https://example.invalid/escape", "//example.invalid/escape", "/\\example.invalid/escape" })
        {
            var postId = await app.SeedPostAsync(owner.Id, "Post navigation regression");
            using var response = await client.PostAsync("/Home/" + action, new FormUrlEncodedContent(new Dictionary<string, string>
            {
                ["postId"] = postId.ToString(),
                ["returnUrl"] = returnUrl,
                ["__RequestVerificationToken"] = token
            }));
            await ContractAssertions.StatusAsync(response, HttpStatusCode.Redirect);
            var location = response.Headers.Location?.OriginalString;
            if (returnUrl == local) Assert.Equal(local, location);
            else Assert.True(location is "/" or "/Home" or "/Home/Index", $"Unsafe redirect: {location}");
        }
    }

    [Fact]
    public async Task AjaxCardReplacementsKeepReturnContextForSubsequentPostActions()
    {
        var owner = await app.CreateUserAsync();
        var postId = await app.SeedPostAsync(owner.Id, "AJAX navigation regression");
        using var client = app.CreateClient();
        using var login = await ContractAssertions.MvcLoginAsync(client, owner);
        await ContractAssertions.StatusAsync(login, HttpStatusCode.Redirect);
        var token = await ContractAssertions.AntiForgeryAsync(client);
        var returnUrl = $"/Users/Details?userId={owner.Id}&page=2";
        string html = string.Empty;
        foreach (var action in new[] { "TogglePostLike", "TogglePostFavorite", "EditPost", "AddPostComment" })
        {
            using var response = await client.PostAsync("/Home/" + action, new FormUrlEncodedContent(new Dictionary<string, string>
            {
                ["postId"] = postId.ToString(),
                ["content"] = "Updated post or comment",
                ["returnUrl"] = returnUrl,
                ["__RequestVerificationToken"] = token
            }));
            await ContractAssertions.StatusAsync(response, HttpStatusCode.OK);
            html = await response.Content.ReadAsStringAsync();
            foreach (var nextAction in new[] { "TogglePostVisibility", "TogglePostLike", "TogglePostFavorite", "AddPostComment" })
                Assert.Equal(returnUrl, FormFields(html, "/Home/" + nextAction)["returnUrl"]);
        }
        var removeComment = FormFields(html, "/Home/RemovePostComment");
        Assert.Equal(returnUrl, removeComment["returnUrl"]);
        using var removed = await client.PostAsync("/Home/RemovePostComment", new FormUrlEncodedContent(removeComment));
        await ContractAssertions.StatusAsync(removed, HttpStatusCode.OK);
        html = await removed.Content.ReadAsStringAsync();
        var visibility = FormFields(html, "/Home/TogglePostVisibility");
        Assert.Equal(returnUrl, visibility["returnUrl"]);
        using var changed = await client.PostAsync("/Home/TogglePostVisibility", new FormUrlEncodedContent(visibility));
        await ContractAssertions.StatusAsync(changed, HttpStatusCode.Redirect);
        Assert.Equal(returnUrl, changed.Headers.Location?.OriginalString);

        var profileUrl = $"/Users/Details?userId={owner.Id}&page=1";
        using var profile = await client.GetAsync(profileUrl);
        await ContractAssertions.StatusAsync(profile, HttpStatusCode.OK);
        var profileHtml = await profile.Content.ReadAsStringAsync();
        Assert.Equal(profileUrl, FormFields(profileHtml, "/Home/EditPost")["returnUrl"]);
        var delete = FormFields(profileHtml, "/Home/PostRemove");
        Assert.Equal(profileUrl, delete["returnUrl"]);
        delete["postId"] = postId.ToString();
        using var deleted = await client.PostAsync("/Home/PostRemove", new FormUrlEncodedContent(delete));
        await ContractAssertions.StatusAsync(deleted, HttpStatusCode.Redirect);
        Assert.Equal(profileUrl, deleted.Headers.Location?.OriginalString);
    }

    [Fact]
    public async Task AdminListDetailsAndAccountMutationsKeepSearchStatusAndPage()
    {
        var admin = await app.CreateUserAsync(AppRoles.Admin);
        var victim = await app.CreateUserAsync(name: "AdminNavigation" + Guid.NewGuid().ToString("N"));
        using var client = app.CreateClient();
        using var login = await ContractAssertions.MvcLoginAsync(client, admin);
        await ContractAssertions.StatusAsync(login, HttpStatusCode.Redirect);
        var name = await app.WithDbAsync(db => db.Users.Where(u => u.Id == victim.Id).Select(u => u.Name).SingleAsync());
        var listUrl = $"/Admin/Users?q={name}&status=active&page=1";
        using var list = await client.GetAsync(listUrl);
        await ContractAssertions.StatusAsync(list, HttpStatusCode.OK);
        var listHtml = await list.Content.ReadAsStringAsync();
        Assert.Equal(listUrl, FormFields(listHtml, "/Admin/LockUser")["returnUrl"]);
        var detailsLink = Regex.Match(listHtml, "href=\"([^\"]*UserDetails[^\"]*)\"");
        Assert.True(detailsLink.Success);
        var detailsUrl = WebUtility.HtmlDecode(detailsLink.Groups[1].Value);
        Assert.Equal(listUrl, QueryHelpers.ParseQuery(new Uri(client.BaseAddress!, detailsUrl).Query)["returnUrl"].ToString());

        foreach (var action in new[] { "LockUser", "UnlockUser" })
        {
            using var details = await client.GetAsync(detailsUrl);
            await ContractAssertions.StatusAsync(details, HttpStatusCode.OK);
            var html = await details.Content.ReadAsStringAsync();
            Assert.Contains("href=\"" + WebUtility.HtmlEncode(listUrl) + "\"", html);
            var fields = FormFields(html, "/Admin/" + action);
            Assert.Equal(detailsUrl, fields["returnUrl"]);
            using var changed = await client.PostAsync("/Admin/" + action, new FormUrlEncodedContent(fields));
            await ContractAssertions.StatusAsync(changed, HttpStatusCode.Redirect);
            Assert.Equal(detailsUrl, changed.Headers.Location?.OriginalString);
        }
        using var finalDetails = await client.GetAsync(detailsUrl);
        var delete = FormFields(await finalDetails.Content.ReadAsStringAsync(), "/Admin/DeleteUser");
        Assert.Equal(listUrl, delete["returnUrl"]);
        using var deleted = await client.PostAsync("/Admin/DeleteUser", new FormUrlEncodedContent(delete));
        await ContractAssertions.StatusAsync(deleted, HttpStatusCode.Redirect);
        Assert.Equal(listUrl, deleted.Headers.Location?.OriginalString);
    }

    [Theory]
    [InlineData("LockUser")]
    [InlineData("UnlockUser")]
    [InlineData("DeleteUser")]
    public async Task AdminMutationsRejectExternalReturnUrls(string action)
    {
        var admin = await app.CreateUserAsync(AppRoles.Admin);
        using var client = app.CreateClient();
        using var login = await ContractAssertions.MvcLoginAsync(client, admin);
        await ContractAssertions.StatusAsync(login, HttpStatusCode.Redirect);
        var token = await ContractAssertions.AntiForgeryAsync(client);
        foreach (var returnUrl in new[] { "https://example.invalid/escape", "//example.invalid/escape", "/\\example.invalid/escape" })
        {
            var victim = await app.CreateUserAsync();
            using var details = await client.GetAsync("/Admin/UserDetails?userId=" + victim.Id + "&returnUrl=" + Uri.EscapeDataString(returnUrl));
            await ContractAssertions.StatusAsync(details, HttpStatusCode.OK);
            Assert.DoesNotContain("href=\"" + WebUtility.HtmlEncode(returnUrl) + "\"", await details.Content.ReadAsStringAsync());
            using var response = await client.PostAsync("/Admin/" + action, new FormUrlEncodedContent(new Dictionary<string, string>
            {
                ["userId"] = victim.Id.ToString(), ["returnUrl"] = returnUrl, ["__RequestVerificationToken"] = token
            }));
            await ContractAssertions.StatusAsync(response, HttpStatusCode.Redirect);
            var location = response.Headers.Location?.OriginalString;
            Assert.NotNull(location);
            Assert.StartsWith(action == "DeleteUser" ? "/Admin/Users" : "/Admin/UserDetails", location);
        }
    }

    private static Dictionary<string, string> FormFields(string html, string action)
    {
        var form = Assert.Single(Regex.Matches(html, @"<form\b[^>]*>.*?</form>", RegexOptions.Singleline | RegexOptions.IgnoreCase)
            .Cast<Match>().Select(m => m.Value)
            .Where(value => Attribute(value, "action") == action));
        return Regex.Matches(form, @"<input\b[^>]*>", RegexOptions.IgnoreCase).Cast<Match>()
            .Where(m => Attribute(m.Value, "name") != null)
            .ToDictionary(m => Attribute(m.Value, "name")!, m => Attribute(m.Value, "value") ?? string.Empty);
    }

    private static string? Attribute(string html, string name)
    {
        var match = Regex.Match(html, "\\b" + Regex.Escape(name) + "=\"([^\"]*)\"", RegexOptions.IgnoreCase);
        return match.Success ? WebUtility.HtmlDecode(match.Groups[1].Value) : null;
    }
}

public class MvcCommentVisibilityRegressionTests
{
    [Theory]
    [InlineData("private", false)]
    [InlineData("reported", false)]
    [InlineData("deleted", false)]
    [InlineData("private", true)]
    [InlineData("reported", true)]
    [InlineData("deleted", true)]
    public async Task CommentAuthorCannotReceiveHiddenPostBeforeOrAfterRemoval(string hiddenState, bool changesDuringRemoval)
    {
        const int commenterId = 7;
        var hidden = new Post { Id = 1, UserId = 8, Content = "Private content must never reach a partial" };
        if (hiddenState == "private") hidden.IsPrivate = true;
        if (hiddenState == "reported") hidden.Reports = Enumerable.Range(1, 5).Select(i => new Report { Id = i }).ToList();
        if (hiddenState == "deleted") hidden.IsDeleted = true;
        var service = DispatchProxy.Create<IPostsService, CommentRemovalProxy>();
        var proxy = (CommentRemovalProxy)service;
        proxy.Comment = new Comment { Id = 2, PostId = 1, UserId = commenterId, Content = "Former public comment" };
        if (changesDuringRemoval) proxy.Posts.Enqueue(new Post { Id = 1, UserId = 8, Content = "Previously public" });
        proxy.Posts.Enqueue(hidden);
        var controller = new HomeController(NullLogger<HomeController>.Instance, service, null!, null!, null!, null!)
        {
            ControllerContext = new ControllerContext
            {
                HttpContext = new DefaultHttpContext
                {
                    User = new ClaimsPrincipal(new ClaimsIdentity(new[] { new Claim(ClaimTypes.NameIdentifier, commenterId.ToString()) }, "Test"))
                }
            }
        };
        var response = await controller.RemovePostComment(new RemoveCommentVM { CommentId = 2 });
        if (hiddenState == "private") Assert.IsType<ForbidResult>(response);
        else Assert.IsType<NotFoundResult>(response);
        Assert.Equal(changesDuringRemoval, proxy.Removed);
        Assert.Empty(proxy.Posts);
    }

    public class CommentRemovalProxy : DispatchProxy
    {
        public Comment Comment { get; set; } = null!;
        public Queue<Post> Posts { get; } = new();
        public bool Removed { get; private set; }

        protected override object? Invoke(MethodInfo? targetMethod, object?[]? args)
        {
            switch (targetMethod?.Name)
            {
                case nameof(IPostsService.GetCommentByIdAsync): return Task.FromResult<Comment?>(Comment);
                case nameof(IPostsService.GetPostByIdAsync): return Task.FromResult(Posts.Dequeue());
                case nameof(IPostsService.RemovePostCommentAsync): Removed = true; return Task.CompletedTask;
                default: throw new InvalidOperationException("Unexpected post service call: " + targetMethod?.Name);
            }
        }
    }
}
