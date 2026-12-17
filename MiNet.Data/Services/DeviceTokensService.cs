using System.Data;
using System.Security.Cryptography;
using System.Text;
using Microsoft.EntityFrameworkCore;
using MiNet.Data.Helpers;
using MiNet.Data.Models;

namespace MiNet.Data.Services
{
    public class DeviceTokensService : IDeviceTokensService
    {
        private const int MaxTokensPerUser = 20;

        private readonly AppDbContext _context;

        public DeviceTokensService(AppDbContext context)
        {
            _context = context;
        }

        public async Task<DeviceToken> RegisterOrUpdateAsync(
            int userId, string token, string platform, string? deviceName, long registrationSequence,
            string? expectedStampHash = null)
        {
            var trimmedToken = (token ?? string.Empty).Trim();
            if (string.IsNullOrEmpty(trimmedToken))
                throw new ArgumentException("Device token is required.", nameof(token));
            if (registrationSequence <= 0)
                throw new ArgumentOutOfRangeException(nameof(registrationSequence));

            var normalizedPlatform = (platform ?? string.Empty).Trim().ToLowerInvariant();
            if (string.IsNullOrEmpty(normalizedPlatform))
                throw new ArgumentException("Device platform is required.", nameof(platform));

            var normalizedDeviceName = string.IsNullOrWhiteSpace(deviceName) ? null : deviceName.Trim();
            var now = DateTime.Now;
            var tokenHash = HashToken(trimmedToken);

            // The per-token fence and DeviceTokens row change in one transaction. A delayed
            // request cannot pass the high-water check after a newer register/unregister.
            await using var transaction = await _context.Database.BeginTransactionAsync(IsolationLevel.ReadCommitted);
            await EnsureActiveUserLockedAsync(userId, expectedStampHash);
            var fence = await AdvanceFenceAsync(tokenHash, registrationSequence);

            if (fence.Sequence > registrationSequence)
                throw new DeviceTokenRegistrationConflictException();

            if (!fence.Advanced)
            {
                var alreadyApplied = await _context.DeviceTokens.AsNoTracking()
                    .SingleOrDefaultAsync(d => d.Token == trimmedToken);
                if (alreadyApplied == null ||
                    alreadyApplied.UserId != userId ||
                    alreadyApplied.RegistrationSequence != registrationSequence)
                    throw new DeviceTokenRegistrationConflictException();

                await transaction.CommitAsync();
                return alreadyApplied;
            }

            var entity = await _context.DeviceTokens
                .SingleOrDefaultAsync(d => d.Token == trimmedToken);
            if (entity == null)
            {
                entity = new DeviceToken
                {
                    UserId = userId,
                    Token = trimmedToken,
                    Platform = normalizedPlatform,
                    DeviceName = normalizedDeviceName,
                    DateCreated = now,
                    LastUsedAt = now,
                    RegistrationSequence = registrationSequence
                };
                await _context.DeviceTokens.AddAsync(entity);
            }
            else
            {
                if (entity.RegistrationSequence >= registrationSequence)
                    throw new DeviceTokenRegistrationConflictException();

                if (entity.UserId != userId)
                    entity.DateCreated = now;
                entity.UserId = userId;
                entity.Platform = normalizedPlatform;
                entity.DeviceName = normalizedDeviceName;
                entity.LastUsedAt = now;
                entity.RegistrationSequence = registrationSequence;
            }

            await _context.SaveChangesAsync();
            await EnforcePerUserCapAsync(userId);
            await transaction.CommitAsync();
            return entity;
        }

        public async Task<bool> UnregisterAsync(int userId, string token, long registrationSequence,
            string? expectedStampHash = null)
        {
            var trimmedToken = (token ?? string.Empty).Trim();
            if (string.IsNullOrEmpty(trimmedToken))
                return false;
            if (registrationSequence <= 0)
                throw new ArgumentOutOfRangeException(nameof(registrationSequence));

            var tokenHash = HashToken(trimmedToken);
            await using var transaction = await _context.Database.BeginTransactionAsync(IsolationLevel.ReadCommitted);
            await EnsureActiveUserLockedAsync(userId, expectedStampHash);
            var fence = await AdvanceFenceAsync(tokenHash, registrationSequence);
            if (fence.Sequence > registrationSequence)
                throw new DeviceTokenRegistrationConflictException();

            var entity = await _context.DeviceTokens
                .SingleOrDefaultAsync(d => d.Token == trimmedToken);
            if (entity == null)
            {
                // Persist the high-water mark even when a timed-out registration has not
                // created its DeviceTokens row yet. Replaying that older request is rejected.
                await transaction.CommitAsync();
                return true;
            }

            if (!fence.Advanced || entity.UserId != userId || entity.RegistrationSequence >= registrationSequence)
                throw new DeviceTokenRegistrationConflictException();

            _context.DeviceTokens.Remove(entity);
            await _context.SaveChangesAsync();
            await transaction.CommitAsync();
            return true;
        }

        public async Task<bool> UnregisterByIdAsync(int userId, int deviceId, string? expectedStampHash = null)
        {
            var token = await _context.DeviceTokens.AsNoTracking()
                .Where(d => d.Id == deviceId && d.UserId == userId)
                .Select(d => d.Token).SingleOrDefaultAsync();
            if (token == null) return false;
            var tokenHash = HashToken(token);

            await using var transaction = await _context.Database.BeginTransactionAsync(IsolationLevel.ReadCommitted);
            await EnsureActiveUserLockedAsync(userId, expectedStampHash);
            // Keep the same user -> token-fence -> device lock order as registration.
            // A remote installation's counter has no ordering relationship to this token.
            await ParityQueries.LockAsync(_context, $"minet:device-fence:{tokenHash}");
            var fence = await _context.DeviceTokenRegistrationFences.AsNoTracking()
                .SingleOrDefaultAsync(f => f.TokenHash == tokenHash);
            var device = await _context.DeviceTokens.AsNoTracking()
                .SingleOrDefaultAsync(d => d.Id == deviceId && d.UserId == userId && d.Token == token);
            if (device == null) return false;
            var sequence = Math.Max(fence?.RegistrationSequence ?? 0, device.RegistrationSequence);
            if (sequence == long.MaxValue) throw new DeviceTokenRegistrationConflictException();
            await AdvanceFenceAsync(tokenHash, sequence + 1);
            var removed = await _context.DeviceTokens
                .Where(d => d.Id == deviceId && d.UserId == userId && d.Token == token)
                .ExecuteDeleteAsync();
            await transaction.CommitAsync();
            return removed == 1;
        }

        private async Task<(long Sequence, bool Advanced)> AdvanceFenceAsync(string tokenHash, long registrationSequence)
        {
            // DBMS_LOCK serializes concurrent updates for this tokenHash, including first registration.
            await ParityQueries.LockAsync(_context, $"minet:device-fence:{tokenHash}");
            var affected = await _context.Database.ExecuteSqlInterpolatedAsync($"""
                MERGE INTO "DeviceTokenRegistrationFences" target
                USING (SELECT {tokenHash} AS "TokenHash", {registrationSequence} AS "RegistrationSequence" FROM DUAL) source
                ON (target."TokenHash" = source."TokenHash")
                WHEN MATCHED THEN
                    UPDATE SET target."RegistrationSequence" = source."RegistrationSequence"
                    WHERE target."RegistrationSequence" < source."RegistrationSequence"
                WHEN NOT MATCHED THEN
                    INSERT ("TokenHash", "RegistrationSequence")
                    VALUES (source."TokenHash", source."RegistrationSequence")
                """);

            var current = await _context.DeviceTokenRegistrationFences.AsNoTracking()
                .Where(f => f.TokenHash == tokenHash)
                .Select(f => f.RegistrationSequence)
                .SingleAsync();
            return (current, affected > 0);
        }

        private async Task EnsureActiveUserLockedAsync(int userId, string? expectedStampHash)
        {
            // Keep account status stable until the device-token transaction commits. Admin lock/delete
            // and logout-all rotate stamp/status before purging registrations, so delayed requests fail.
            await ParityQueries.LockUserRowAsync(_context, userId);
            var user = await _context.Users
                .AsNoTracking()
                .SingleOrDefaultAsync(u => u.Id == userId);
            var now = DateTimeOffset.Now;
            if (user == null || user.IsDeleted || user.LockoutEnd.HasValue && user.LockoutEnd > now)
                throw new DeviceTokenRegistrationConflictException();
            if (!string.IsNullOrEmpty(expectedStampHash) &&
                !SecurityStampFingerprint.Matches(userId, user.SecurityStamp, expectedStampHash))
                throw new DeviceTokenRegistrationConflictException();
        }

        private static string HashToken(string token) =>
            Convert.ToHexString(SHA256.HashData(Encoding.Unicode.GetBytes(token)));

        private async Task EnforcePerUserCapAsync(int userId)
        {
            var excessIds = await _context.DeviceTokens
                .AsNoTracking()
                .Where(d => d.UserId == userId)
                .OrderByDescending(d => d.LastUsedAt)
                .ThenByDescending(d => d.Id)
                .Skip(MaxTokensPerUser)
                .Select(d => d.Id)
                .ToListAsync();

            if (excessIds.Count == 0)
                return;

            foreach (var batch in excessIds.Chunk(500))
            {
                var batchList = batch.ToList();
                await _context.DeviceTokens
                    .Where(d => d.UserId == userId && batchList.Contains(d.Id))
                    .ExecuteDeleteAsync();
            }
        }

        public async Task<List<DeviceToken>> GetUserTokensAsync(int userId)
        {
            return await _context.DeviceTokens
                .AsNoTracking()
                .Where(d => d.UserId == userId)
                .OrderByDescending(d => d.LastUsedAt)
                .ThenByDescending(d => d.Id)
                .ToListAsync();
        }

        public async Task RemoveTokensAsync(IEnumerable<string> tokens)
        {
            if (tokens == null)
                return;

            var distinctTokens = tokens
                .Where(t => !string.IsNullOrWhiteSpace(t))
                .Select(t => t.Trim())
                .Distinct(StringComparer.Ordinal)
                .ToList();

            if (distinctTokens.Count == 0)
                return;

            foreach (var batch in distinctTokens.Chunk(500))
            {
                var batchList = batch.ToList();
                await _context.DeviceTokens
                    .Where(d => batchList.Contains(d.Token))
                    .ExecuteDeleteAsync();
            }
        }
    }
}
