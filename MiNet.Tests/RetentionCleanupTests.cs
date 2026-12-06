using Microsoft.AspNetCore.Hosting;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using MiNet.Data.Helpers.Constants;
using MiNet.Data.Models;
using MiNet.Data.Services;
using MiNet.Tests.Infrastructure;

namespace MiNet.Tests;

[Collection(SqlIntegrationCollection.Name)]
[Trait("Category", "SqlIntegration")]
public sealed class RetentionCleanupTests
{
    private readonly SqlAppFixture _fixture;

    public RetentionCleanupTests(SqlAppFixture fixture) => _fixture = fixture;

    [Fact]
    public async Task CleanupPurgesOnlyExpiredTokensAgedStoriesAndTerminalCallsWhilePreservingActiveData()
    {
        var user = await _fixture.CreateUserAsync(AppRoles.User, "Retention Owner");
        var peer = await _fixture.CreateUserAsync(AppRoles.User, "Retention Peer");
        var now = DateTime.Now;

        var webRoot = _fixture.Services.GetRequiredService<IWebHostEnvironment>().WebRootPath;
        var uploadDir = Path.Combine(webRoot, "images", "stories");
        Directory.CreateDirectory(uploadDir);
        var oldStoryFileName = $"{Guid.NewGuid():D}.png";
        var activeStoryFileName = $"{Guid.NewGuid():D}.png";
        var oldStoryPhysicalPath = Path.Combine(uploadDir, oldStoryFileName);
        var activeStoryPhysicalPath = Path.Combine(uploadDir, activeStoryFileName);
        await File.WriteAllBytesAsync(oldStoryPhysicalPath, [0x89, 0x50, 0x4E, 0x47]);
        await File.WriteAllBytesAsync(activeStoryPhysicalPath, [0x89, 0x50, 0x4E, 0x47]);

        try
        {
            int expiredTokenId = 0, activeTokenId = 0;
            int oldStoryId = 0, activeStoryId = 0;
            int agedCallId = 0, activeCallId = 0, callLogMessageId = 0;

            await _fixture.WithDbAsync(async db =>
            {
                var expiredToken = new RefreshToken
                {
                    UserId = user.Id,
                    TokenHash = Guid.NewGuid().ToString("N"),
                    DateCreated = now.AddDays(-20),
                    ExpiresAt = now.AddDays(-10)
                };
                var activeToken = new RefreshToken
                {
                    UserId = user.Id,
                    TokenHash = Guid.NewGuid().ToString("N"),
                    DateCreated = now,
                    ExpiresAt = now.AddDays(14)
                };
                db.RefreshTokens.AddRange(expiredToken, activeToken);

                var oldStory = new Story
                {
                    UserId = user.Id,
                    ImageUrl = $"/images/stories/{oldStoryFileName}",
                    DateCreated = now.AddDays(-10),
                    IsDeleted = false
                };
                var activeStory = new Story
                {
                    UserId = user.Id,
                    ImageUrl = $"/images/stories/{activeStoryFileName}",
                    DateCreated = now.AddHours(-2),
                    IsDeleted = false
                };
                db.Stories.AddRange(oldStory, activeStory);

                var conv = new Conversation { IsGroup = false, DateCreated = now };
                db.Conversations.Add(conv);
                await db.SaveChangesAsync();

                var agedCall = new CallSession
                {
                    ConversationId = conv.Id,
                    InitiatedByUserId = user.Id,
                    Kind = CallKind.Audio,
                    Status = CallSessionStatus.Ended,
                    DateCreated = now.AddDays(-100),
                    ExpiresAt = now.AddDays(-100).AddSeconds(45),
                    EndedAt = now.AddDays(-95),
                    EndReason = "ended"
                };
                var activeCall = new CallSession
                {
                    ConversationId = conv.Id,
                    InitiatedByUserId = user.Id,
                    Kind = CallKind.Video,
                    Status = CallSessionStatus.Ended,
                    DateCreated = now.AddDays(-2),
                    ExpiresAt = now.AddDays(-2).AddSeconds(45),
                    EndedAt = now.AddDays(-2),
                    EndReason = "ended"
                };
                db.CallSessions.AddRange(agedCall, activeCall);
                await db.SaveChangesAsync();

                db.CallParticipants.AddRange(
                    new CallParticipant { CallSessionId = agedCall.Id, UserId = user.Id, Status = CallParticipantStatus.Left },
                    new CallParticipant { CallSessionId = agedCall.Id, UserId = peer.Id, Status = CallParticipantStatus.Left });

                var callLogMsg = new Message
                {
                    ConversationId = conv.Id,
                    SenderId = user.Id,
                    Content = "Audio call ended",
                    Type = MessageType.CallLog,
                    CallSessionId = agedCall.Id,
                    DateSent = now.AddDays(-95)
                };
                db.Messages.Add(callLogMsg);
                await db.SaveChangesAsync();

                expiredTokenId = expiredToken.Id;
                activeTokenId = activeToken.Id;
                oldStoryId = oldStory.Id;
                activeStoryId = activeStory.Id;
                agedCallId = agedCall.Id;
                activeCallId = activeCall.Id;
                callLogMessageId = callLogMsg.Id;
            });

            RetentionCleanupResult result;
            using (var scope = _fixture.Services.CreateScope())
            {
                var svc = scope.ServiceProvider.GetRequiredService<IRetentionCleanupService>();
                result = await svc.RunCleanupAsync(now);
            }

            Assert.True(result.DeletedRefreshTokens >= 1);
            Assert.True(result.PurgedStories >= 1);
            Assert.True(result.DeletedStoryFiles >= 1);
            Assert.True(result.DeletedCallSessions >= 1);

            Assert.False(File.Exists(oldStoryPhysicalPath));
            Assert.True(File.Exists(activeStoryPhysicalPath));

            await _fixture.WithDbAsync(async db =>
            {
                Assert.Null(await db.RefreshTokens.FindAsync(expiredTokenId));
                Assert.NotNull(await db.RefreshTokens.FindAsync(activeTokenId));
                Assert.Null(await db.Stories.FindAsync(oldStoryId));
                Assert.NotNull(await db.Stories.FindAsync(activeStoryId));
                Assert.Null(await db.CallSessions.FindAsync(agedCallId));
                Assert.NotNull(await db.CallSessions.FindAsync(activeCallId));

                var preservedMsg = await db.Messages.AsNoTracking().FirstAsync(m => m.Id == callLogMessageId);
                Assert.Null(preservedMsg.CallSessionId);
                Assert.Equal("Audio call ended", preservedMsg.Content);
            });
        }
        finally
        {
            if (File.Exists(oldStoryPhysicalPath)) File.Delete(oldStoryPhysicalPath);
            if (File.Exists(activeStoryPhysicalPath)) File.Delete(activeStoryPhysicalPath);
        }
    }
}
