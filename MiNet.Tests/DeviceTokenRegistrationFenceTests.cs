using System.Net;
using System.Net.Http.Json;
using Microsoft.EntityFrameworkCore;
using MiNet.Tests.Infrastructure;

namespace MiNet.Tests;

[Collection(SqlIntegrationCollection.Name)]
[Trait("Category", "SqlIntegration")]
public sealed class DeviceTokenRegistrationFenceTests(SqlAppFixture app)
{
    [Fact]
    public async Task UnregisterWithoutAnActiveRowFencesDelayedRegistrationFromPreviousAccount()
    {
        var previousOwner = await app.CreateUserAsync();
        var currentOwner = await app.CreateUserAsync();
        var token = "audit-fence-" + Guid.NewGuid().ToString("N");
        using var previousClient = await app.AuthenticatedClientAsync(previousOwner);
        using var currentClient = await app.AuthenticatedClientAsync(currentOwner);

        // Sequence 1 models a request already sent but not yet committed when A signs out.
        using var absentUnregister = await previousClient.PostAsJsonAsync(
            "/api/devices/unregister",
            new { Token = token, RegistrationSequence = 2L });
        await ContractAssertions.StatusAsync(absentUnregister, HttpStatusCode.NoContent);
        Assert.False(await app.WithDbAsync(db => db.DeviceTokens.AnyAsync(d => d.Token == token)));
        Assert.Equal(2L, await app.WithDbAsync(db => db.DeviceTokenRegistrationFences
            .Where(f => f.TokenHash == HashToken(token))
            .Select(f => f.RegistrationSequence)
            .SingleAsync()));

        using var currentRegistration = await currentClient.PostAsJsonAsync(
            "/api/devices/register",
            new { Token = token, Platform = "android", RegistrationSequence = 3L });
        await ContractAssertions.StatusAsync(currentRegistration, HttpStatusCode.OK);

        using var staleRegistration = await previousClient.PostAsJsonAsync(
            "/api/devices/register",
            new { Token = token, Platform = "ios", RegistrationSequence = 1L });
        await ContractAssertions.ProblemAsync(staleRegistration, HttpStatusCode.Conflict);

        using var staleCleanup = await previousClient.PostAsJsonAsync(
            "/api/devices/unregister",
            new { Token = token, RegistrationSequence = 2L });
        await ContractAssertions.ProblemAsync(staleCleanup, HttpStatusCode.Conflict);

        await app.WithDbAsync(async db =>
        {
            var row = await db.DeviceTokens.SingleAsync(d => d.Token == token);
            Assert.Equal(currentOwner.Id, row.UserId);
            Assert.Equal(3L, row.RegistrationSequence);
            Assert.Equal(3L, await db.DeviceTokenRegistrationFences
                .Where(f => f.TokenHash == HashToken(token))
                .Select(f => f.RegistrationSequence)
                .SingleAsync());
        });
    }

    [Fact]
    public async Task TimedOutClientWaitCannotLetOldInFlightRegistrationOverwriteNewerOwner()
    {
        var previousOwner = await app.CreateUserAsync();
        var currentOwner = await app.CreateUserAsync();
        var token = "audit-timeout-fence-" + Guid.NewGuid().ToString("N");
        using var previousClient = await app.AuthenticatedClientAsync(previousOwner);
        using var currentClient = await app.AuthenticatedClientAsync(currentOwner);

        await app.WithDbAsync(async db =>
        {
            // Hold A's account row so its request has started but cannot reach the fence yet.
            // The test caller's wait expires without canceling the underlying HTTP task, modeling
            // a request that continues executing on the server after the client times out.
            await using var blocker = await db.Database.BeginTransactionAsync();
            await db.Database.ExecuteSqlInterpolatedAsync(
                $"""UPDATE "Users" SET "Name" = "Name" WHERE "Id" = {previousOwner.Id}""");

            var delayedRegistration = previousClient.PostAsJsonAsync(
                "/api/devices/register",
                new { Token = token, Platform = "ios", RegistrationSequence = 1L });
            var callerWait = await Task.WhenAny(delayedRegistration, Task.Delay(TimeSpan.FromMilliseconds(250)));
            Assert.NotSame(delayedRegistration, callerWait);

            using var newerRegistration = await currentClient.PostAsJsonAsync(
                "/api/devices/register",
                new { Token = token, Platform = "android", RegistrationSequence = 3L });
            await ContractAssertions.StatusAsync(newerRegistration, HttpStatusCode.OK);

            await blocker.CommitAsync();
            using var delayedResponse = await delayedRegistration.WaitAsync(TimeSpan.FromSeconds(10));
            await ContractAssertions.ProblemAsync(delayedResponse, HttpStatusCode.Conflict);
        });

        await app.WithDbAsync(async db =>
        {
            var row = await db.DeviceTokens.SingleAsync(d => d.Token == token);
            Assert.Equal(currentOwner.Id, row.UserId);
            Assert.Equal(3L, row.RegistrationSequence);
        });
    }

    [Fact]
    public async Task DeviceRegistrationRejectsZeroOrMissingSequence()
    {
        var owner = await app.CreateUserAsync();
        using var client = await app.AuthenticatedClientAsync(owner);
        var token = "audit-zero-" + Guid.NewGuid().ToString("N");

        using var missing = await client.PostAsJsonAsync(
            "/api/devices/register",
            new { Token = token, Platform = "android" });
        await ContractAssertions.ProblemAsync(missing, HttpStatusCode.BadRequest);

        using var zero = await client.PostAsJsonAsync(
            "/api/devices/register",
            new { Token = token, Platform = "android", RegistrationSequence = 0L });
        await ContractAssertions.ProblemAsync(zero, HttpStatusCode.BadRequest);

        Assert.False(await app.WithDbAsync(db => db.DeviceTokens.AnyAsync(d => d.Token == token)));
        Assert.False(await app.WithDbAsync(db => db.DeviceTokenRegistrationFences
            .AnyAsync(f => f.TokenHash == HashToken(token))));
    }

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public async Task RemoteDeleteUsesTargetFenceRatherThanDeletingInstallCounter(bool legacyCallerCounter)
    {
        var owner = await app.CreateUserAsync();
        using var client = await app.AuthenticatedClientAsync(owner);
        var token = "audit-remote-delete-" + Guid.NewGuid().ToString("N");
        using var registered = await client.PostAsJsonAsync("/api/devices/register",
            new { Token = token, Platform = "android", RegistrationSequence = 100L });
        var id = (await ContractAssertions.JsonAsync(registered)).GetProperty("id").GetInt32();

        // Another installation has only reached counter 2. That counter is unrelated to this token.
        var suffix = legacyCallerCounter ? "?registrationSequence=2" : "";
        using var deleted = await client.DeleteAsync($"/api/devices/{id}{suffix}");
        await ContractAssertions.StatusAsync(deleted, HttpStatusCode.NoContent);
        Assert.False(await app.WithDbAsync(db => db.DeviceTokens.AnyAsync(d => d.Id == id)));
        Assert.Equal(101L, await app.WithDbAsync(db => db.DeviceTokenRegistrationFences
            .Where(f => f.TokenHash == HashToken(token)).Select(f => f.RegistrationSequence).SingleAsync()));

        using var delayed = await client.PostAsJsonAsync("/api/devices/register",
            new { Token = token, Platform = "android", RegistrationSequence = 100L });
        await ContractAssertions.ProblemAsync(delayed, HttpStatusCode.Conflict);
        using var inFlight = await client.PostAsJsonAsync("/api/devices/register",
            new { Token = token, Platform = "android", RegistrationSequence = 101L });
        await ContractAssertions.ProblemAsync(inFlight, HttpStatusCode.Conflict);
        using var newRegistration = await client.PostAsJsonAsync("/api/devices/register",
            new { Token = token, Platform = "android", RegistrationSequence = 102L });
        var currentId = (await ContractAssertions.JsonAsync(newRegistration)).GetProperty("id").GetInt32();
        Assert.NotEqual(id, currentId);
        using var staleDelete = await client.DeleteAsync($"/api/devices/{id}?registrationSequence=9999");
        await ContractAssertions.ProblemAsync(staleDelete, HttpStatusCode.NotFound);
        Assert.True(await app.WithDbAsync(db => db.DeviceTokens.AnyAsync(d => d.Id == currentId)));
        Assert.Equal(102L, await app.WithDbAsync(db => db.DeviceTokenRegistrationFences
            .Where(f => f.TokenHash == HashToken(token)).Select(f => f.RegistrationSequence).SingleAsync()));
    }

    private static string HashToken(string token) =>
        Convert.ToHexString(System.Security.Cryptography.SHA256.HashData(System.Text.Encoding.Unicode.GetBytes(token)));
}
