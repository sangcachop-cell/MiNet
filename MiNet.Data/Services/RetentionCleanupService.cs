using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Options;
using MiNet.Data.Helpers.Enums;
using MiNet.Data.Helpers.Options;
using MiNet.Data.Models;

namespace MiNet.Data.Services;

/// <summary>
/// Periodically purges strictly expired tokens, old stories (+ story files), and aged terminal call sessions.
/// </summary>
public sealed class RetentionCleanupService : IRetentionCleanupService
{
    private static readonly CallSessionStatus[] TerminalCallStatuses =
    [
        CallSessionStatus.Declined,
        CallSessionStatus.Cancelled,
        CallSessionStatus.Missed,
        CallSessionStatus.Ended,
        CallSessionStatus.Failed
    ];

    private readonly AppDbContext _db;
    private readonly IFilesService _files;
    private readonly RetentionOptions _options;

    public RetentionCleanupService(
        AppDbContext db,
        IFilesService files,
        IOptions<RetentionOptions> options)
    {
        _db = db;
        _files = files;
        _options = options.Value;
    }

    public async Task<RetentionCleanupResult> RunCleanupAsync(DateTime now, CancellationToken cancellationToken = default)
    {
        var batchSize = Math.Clamp(_options.BatchSize, 10, 1000);
        var tokenCutoff = now.AddDays(-Math.Max(1, _options.ExpiredTokenRetentionDays));
        var storyCutoff = now.AddDays(-Math.Max(1, _options.ExpiredStoryRetentionDays));
        var callCutoff = now.AddDays(-Math.Max(7, _options.EndedCallRetentionDays));

        // 1. Delete strictly expired or long-revoked refresh tokens.
        var deletedTokens = await _db.RefreshTokens
            .Where(t => t.ExpiresAt <= tokenCutoff || (t.RevokedAt != null && t.RevokedAt <= tokenCutoff))
            .OrderBy(t => t.Id)
            .Take(batchSize)
            .ExecuteDeleteAsync(cancellationToken);

        // 2. Purge old stories (stories stay active for 24h) and clean up orphaned story image files.
        var oldStories = await _db.Stories
            .Where(s => s.DateCreated <= storyCutoff)
            .OrderBy(s => s.Id)
            .Take(batchSize)
            .ToListAsync(cancellationToken);

        var deletedStoryFiles = 0;
        if (oldStories.Count > 0)
        {
            var storyIds = oldStories.Select(s => s.Id).ToList();
            var imagePaths = oldStories
                .Select(s => s.ImageUrl)
                .Where(u => !string.IsNullOrWhiteSpace(u))
                .Distinct(StringComparer.OrdinalIgnoreCase)
                .ToList();

            await _db.Stories
                .Where(s => storyIds.Contains(s.Id))
                .ExecuteDeleteAsync(cancellationToken);

            var referencedPaths = (await _db.Stories.AsNoTracking()
                .Where(s => s.ImageUrl != null && imagePaths.Contains(s.ImageUrl))
                .Select(s => s.ImageUrl!)
                .Distinct()
                .ToListAsync(cancellationToken))
                .ToHashSet(StringComparer.OrdinalIgnoreCase);

            foreach (var path in imagePaths)
            {
                if (string.IsNullOrWhiteSpace(path) || referencedPaths.Contains(path))
                    continue;
                try
                {
                    await _files.DeleteUploadedImageAsync(path, ImageFileType.StoryImage);
                    deletedStoryFiles++;
                }
                catch (ArgumentException)
                {
                    // Skip non-GUID or external paths instead of aborting cleanup of remaining items.
                }
            }
        }

        // 3. Remove aged terminal call sessions while preserving chat CallLog messages cleanly.
        var agedCallIds = await _db.CallSessions
            .Where(c => TerminalCallStatuses.Contains(c.Status) &&
                        ((c.EndedAt != null && c.EndedAt <= callCutoff) ||
                         (c.EndedAt == null && c.ExpiresAt <= callCutoff)))
            .OrderBy(c => c.Id)
            .Select(c => c.Id)
            .Take(batchSize)
            .ToListAsync(cancellationToken);

        var deletedCalls = 0;
        if (agedCallIds.Count > 0)
        {
            await _db.Messages
                .Where(m => m.CallSessionId != null && agedCallIds.Contains(m.CallSessionId.Value))
                .ExecuteUpdateAsync(s => s.SetProperty(m => m.CallSessionId, (int?)null), cancellationToken);

            await _db.CallParticipants
                .Where(p => agedCallIds.Contains(p.CallSessionId))
                .ExecuteDeleteAsync(cancellationToken);

            deletedCalls = await _db.CallSessions
                .Where(c => agedCallIds.Contains(c.Id))
                .ExecuteDeleteAsync(cancellationToken);
        }

        return new RetentionCleanupResult
        {
            DeletedRefreshTokens = deletedTokens,
            PurgedStories = oldStories.Count,
            DeletedStoryFiles = deletedStoryFiles,
            DeletedCallSessions = deletedCalls
        };
    }
}
