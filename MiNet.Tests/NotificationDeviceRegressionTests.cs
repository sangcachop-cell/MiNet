using System.Net;
using System.Net.Http.Json;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using MiNet.Data.Helpers.Constants;
using MiNet.Data.Models;
using MiNet.Data.Services;
using MiNet.Tests.Infrastructure;

namespace MiNet.Tests;

[Collection(SqlIntegrationCollection.Name)]
[Trait("Category", "SqlIntegration")]
public class NotificationDeviceRegressionTests(SqlAppFixture app)
{
    [Fact]
    public async Task ReadAllOnlyMarksCallerNotificationsAndBadgeIsIndependentOfThePage()
    {
        var owner = await app.CreateUserAsync();
        var other = await app.CreateUserAsync();
        var ids = await app.WithDbAsync(async db =>
        {
            var timestamp = DateTime.Now;
            var notifications = Enumerable.Range(0, 3).Select(i => new Notification
            {
                UserId = owner.Id, Message = "Owner notification " + i, Type = NotificationType.Like,
                DateCreated = timestamp, DateUpdated = timestamp
            }).ToArray();
            db.Notifications.AddRange(notifications);
            db.Notifications.Add(new Notification { UserId = other.Id, Message = "Other notification", Type = NotificationType.Like,
                DateCreated = timestamp, DateUpdated = timestamp });
            await db.SaveChangesAsync();
            return notifications.Select(n => n.Id).OrderDescending().ToArray();
        });
        using var client = await app.AuthenticatedClientAsync(owner);
        using var before = await client.GetAsync("/api/notifications?skip=0&take=1");
        var page = await ContractAssertions.JsonAsync(before);
        Assert.Equal(3, page.GetProperty("totalCount").GetInt32());
        Assert.Equal(3, page.GetProperty("unreadCount").GetInt32());
        Assert.True(page.GetProperty("hasMore").GetBoolean());
        Assert.Equal(ids[0], Assert.Single(page.GetProperty("items").EnumerateArray()).GetProperty("id").GetInt32());
        using var readAll = await client.PostAsync("/api/notifications/read-all", null);
        var result = await ContractAssertions.JsonAsync(readAll);
        Assert.Equal(0, result.GetProperty("unreadCount").GetInt32());
        await app.WithDbAsync(async db =>
        {
            Assert.Equal(3, await db.Notifications.CountAsync(n => n.UserId == owner.Id && n.IsRead));
            Assert.Equal(1, await db.Notifications.CountAsync(n => n.UserId == other.Id && !n.IsRead));
        });
        using var after = await client.GetAsync("/api/notifications?skip=1&take=1");
        var afterPage = await ContractAssertions.JsonAsync(after);
        Assert.Equal(0, afterPage.GetProperty("unreadCount").GetInt32());
        Assert.Equal(ids[1], Assert.Single(afterPage.GetProperty("items").EnumerateArray()).GetProperty("id").GetInt32());
        using var repeat = await client.PostAsync("/api/notifications/read-all", null);
        Assert.Equal(0, (await ContractAssertions.JsonAsync(repeat)).GetProperty("unreadCount").GetInt32());
    }

    [Fact]
    public async Task SingleReadRejectsOtherOwnerAndNewNotificationUsesDeterministicPush()
    {
        var owner = await app.CreateUserAsync();
        var other = await app.CreateUserAsync();
        using (var scope = app.Services.CreateScope())
            await scope.ServiceProvider.GetRequiredService<INotificationsService>()
                .AddCustomNotificationAsync(owner.Id, NotificationType.WeeklyDigest, "Deterministic audit notification");
        var id = await app.WithDbAsync(db => db.Notifications.Where(n => n.UserId == owner.Id).Select(n => n.Id).SingleAsync());
        Assert.Contains(app.Push.Calls, push => push.UserId == owner.Id && push.Body == "Deterministic audit notification");
        using var client = await app.AuthenticatedClientAsync(other);
        using var rejected = await client.PostAsync($"/api/notifications/{id}/read", null);
        await ContractAssertions.ProblemAsync(rejected, HttpStatusCode.Forbidden);
        Assert.False(await app.WithDbAsync(db => db.Notifications.Where(n => n.Id == id).Select(n => n.IsRead).SingleAsync()));
    }

    [Fact]
    public async Task DeleteDeviceRequiresCurrentOwnerAndNeverExposesFullPushToken()
    {
        var owner = await app.CreateUserAsync();
        var other = await app.CreateUserAsync();
        var token = "audit-device-" + Guid.NewGuid().ToString("N");
        using var client = await app.AuthenticatedClientAsync(owner);
        using var registration = await client.PostAsJsonAsync("/api/devices/register", new { Token = token, Platform = "android", DeviceName = "Audit fixture device", RegistrationSequence = 1L });
        await ContractAssertions.StatusAsync(registration, HttpStatusCode.OK);
        var deviceId = await app.WithDbAsync(db => db.DeviceTokens.Where(d => d.Token == token).Select(d => d.Id).SingleAsync());
        using var otherClient = await app.AuthenticatedClientAsync(other);
        using var forbidden = await otherClient.DeleteAsync($"/api/devices/{deviceId}?registrationSequence=2");
        await ContractAssertions.ProblemAsync(forbidden, HttpStatusCode.NotFound);
        Assert.True(await app.WithDbAsync(db => db.DeviceTokens.AnyAsync(d => d.Id == deviceId && d.UserId == owner.Id)));
        using var list = await client.GetAsync("/api/devices");
        var devices = await ContractAssertions.JsonAsync(list);
        Assert.DoesNotContain(token, devices.GetRawText());
        Assert.Equal(deviceId, Assert.Single(devices.EnumerateArray()).GetProperty("id").GetInt32());
        using var deleted = await client.DeleteAsync($"/api/devices/{deviceId}?registrationSequence=2");
        await ContractAssertions.StatusAsync(deleted, HttpStatusCode.NoContent);
        Assert.False(await app.WithDbAsync(db => db.DeviceTokens.AnyAsync(d => d.Id == deviceId)));
        using var repeat = await client.DeleteAsync($"/api/devices/{deviceId}?registrationSequence=3");
        await ContractAssertions.ProblemAsync(repeat, HttpStatusCode.NotFound);
    }

    [Fact]
    public async Task SameDeviceTokenMovesOwnershipAndOldOwnerCannotDeleteIt()
    {
        var oldOwner = await app.CreateUserAsync();
        var newOwner = await app.CreateUserAsync();
        var token = "audit-switch-" + Guid.NewGuid().ToString("N");
        using var oldClient = await app.AuthenticatedClientAsync(oldOwner);
        using var first = await oldClient.PostAsJsonAsync("/api/devices/register", new { Token = token, Platform = "android", RegistrationSequence = 1L });
        await ContractAssertions.StatusAsync(first, HttpStatusCode.OK);
        var deviceId = await app.WithDbAsync(db => db.DeviceTokens.Where(d => d.Token == token).Select(d => d.Id).SingleAsync());
        using var newClient = await app.AuthenticatedClientAsync(newOwner);
        using var moved = await newClient.PostAsJsonAsync("/api/devices/register", new { Token = token, Platform = "android", RegistrationSequence = 2L });
        await ContractAssertions.StatusAsync(moved, HttpStatusCode.OK);
        using var denied = await oldClient.DeleteAsync($"/api/devices/{deviceId}?registrationSequence=3");
        await ContractAssertions.ProblemAsync(denied, HttpStatusCode.NotFound);
        Assert.Equal(newOwner.Id, await app.WithDbAsync(db => db.DeviceTokens.Where(d => d.Id == deviceId).Select(d => d.UserId).SingleAsync()));
    }
}
