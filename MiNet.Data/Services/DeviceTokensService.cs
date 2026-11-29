using Microsoft.EntityFrameworkCore;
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

        public async Task<DeviceToken> RegisterOrUpdateAsync(int userId, string token, string platform, string? deviceName)
        {
            var trimmedToken = (token ?? string.Empty).Trim();
            if (string.IsNullOrEmpty(trimmedToken))
                throw new ArgumentException("Device token is required.", nameof(token));

            var normalizedPlatform = (platform ?? string.Empty).Trim().ToLowerInvariant();
            if (string.IsNullOrEmpty(normalizedPlatform))
                throw new ArgumentException("Device platform is required.", nameof(platform));

            var normalizedDeviceName = string.IsNullOrWhiteSpace(deviceName)
                ? null
                : deviceName.Trim();

            var now = DateTime.Now;
            var existing = await _context.DeviceTokens
                .FirstOrDefaultAsync(d => d.Token == trimmedToken);

            DeviceToken saved;
            if (existing != null)
            {
                if (existing.UserId != userId)
                {
                    existing.DateCreated = now;
                }

                existing.UserId = userId;
                existing.Platform = normalizedPlatform;
                existing.DeviceName = normalizedDeviceName;
                existing.LastUsedAt = now;
                await _context.SaveChangesAsync();
                saved = existing;
            }
            else
            {
                var entity = new DeviceToken
                {
                    UserId = userId,
                    Token = trimmedToken,
                    Platform = normalizedPlatform,
                    DeviceName = normalizedDeviceName,
                    DateCreated = now,
                    LastUsedAt = now
                };

                await _context.DeviceTokens.AddAsync(entity);

                try
                {
                    await _context.SaveChangesAsync();
                    saved = entity;
                }
                catch (DbUpdateException)
                {
                    // A concurrent request may have inserted the same unique token first; detach and retry as update once.
                    _context.Entry(entity).State = EntityState.Detached;

                    var concurrent = await _context.DeviceTokens
                        .FirstOrDefaultAsync(d => d.Token == trimmedToken);

                    if (concurrent == null)
                        throw;

                    var retryNow = DateTime.Now;
                    if (concurrent.UserId != userId)
                    {
                        concurrent.DateCreated = retryNow;
                    }

                    concurrent.UserId = userId;
                    concurrent.Platform = normalizedPlatform;
                    concurrent.DeviceName = normalizedDeviceName;
                    concurrent.LastUsedAt = retryNow;
                    await _context.SaveChangesAsync();
                    saved = concurrent;
                }
            }

            await EnforcePerUserCapAsync(userId);
            return saved;
        }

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

        public async Task<bool> UnregisterAsync(int userId, string token)
        {
            var trimmedToken = (token ?? string.Empty).Trim();
            if (string.IsNullOrEmpty(trimmedToken))
                return false;

            var deleted = await _context.DeviceTokens
                .Where(d => d.UserId == userId && d.Token == trimmedToken)
                .ExecuteDeleteAsync();

            return deleted > 0;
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
