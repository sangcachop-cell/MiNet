using Microsoft.EntityFrameworkCore;
using MiNet.Data.Helpers;
using MiNet.Data.Models;

namespace MiNet.Data.Services
{
    public class HashtagsService : IHashtagsService
    {
        private readonly AppDbContext _context;

        public HashtagsService(AppDbContext context)
        {
            _context = context;
        }

        public Task ProcessHashtagsForNewPostAsync(string content) => AdjustAsync(string.Empty, content);
        public Task ProcessHashtagsForRemovedPostAsync(string content) => AdjustAsync(content, string.Empty);
        public Task ProcessHashtagsForUpdatedPostAsync(string oldContent, string newContent) => AdjustAsync(oldContent, newContent);

        private async Task AdjustAsync(string? oldContent, string? newContent)
        {
            var oldTags = HashtagHelper.GetHashtags(oldContent ?? string.Empty).ToHashSet(StringComparer.OrdinalIgnoreCase);
            var newTags = HashtagHelper.GetHashtags(newContent ?? string.Empty).ToHashSet(StringComparer.OrdinalIgnoreCase);
            var changes = newTags.Except(oldTags, StringComparer.OrdinalIgnoreCase).ToDictionary(t => t, _ => 1);
            foreach (var removed in oldTags.Except(newTags, StringComparer.OrdinalIgnoreCase))
                changes[removed] = -1;
            if (changes.Count == 0)
                return;

            var ownsTransaction = _context.Database.CurrentTransaction == null;
            await using var tx = ownsTransaction ? await _context.Database.BeginTransactionAsync() : null;
            await ParityQueries.LockAsync(_context, "minet:hashtags");
            var names = changes.Keys.ToList();
            var existing = await _context.Hashtags.Where(h => names.Contains(h.Name)).OrderBy(h => h.Id).ToListAsync();
            var now = DateTime.Now;
            foreach (var change in changes.OrderBy(c => c.Key, StringComparer.Ordinal))
            {
                var hashtag = existing.FirstOrDefault(h => h.Name.Equals(change.Key, StringComparison.OrdinalIgnoreCase));
                if (hashtag != null)
                {
                    hashtag.Count = Math.Max(0, hashtag.Count + change.Value);
                    hashtag.DateUpdate = now;
                }
                else if (change.Value > 0)
                {
                    _context.Hashtags.Add(new Hashtag
                    {
                        Name = change.Key,
                        Count = 1,
                        DateCreated = now,
                        DateUpdate = now
                    });
                }
            }
            await _context.SaveChangesAsync();
            if (tx != null)
                await tx.CommitAsync();
        }

        public async Task<List<Hashtag>> GetTrendingHashtagsAsync(int take = 3)
        {
            take = Math.Clamp(take, 1, 50);
            // Aggregate only currently visible public posts; global counters may include private posts.
            var rows = ParityQueries.VisiblePosts(_context, 0).AsNoTracking()
                .Where(p => p.Content.Contains("#"))
                .Select(p => new { p.Content, p.DateCreated, p.DateUpdate }).AsAsyncEnumerable();
            var counts = new Dictionary<string, Hashtag>(StringComparer.OrdinalIgnoreCase);
            await foreach (var row in rows)
            {
                foreach (var name in HashtagHelper.GetHashtags(row.Content ?? string.Empty))
                {
                    if (!counts.TryGetValue(name, out var item))
                    {
                        item = new Hashtag { Name = name, DateCreated = row.DateCreated, DateUpdate = row.DateUpdate };
                        counts.Add(name, item);
                    }
                    item.Count++;
                    if (row.DateCreated < item.DateCreated) item.DateCreated = row.DateCreated;
                    if (row.DateUpdate > item.DateUpdate) item.DateUpdate = row.DateUpdate;
                }
            }
            return counts.Values.OrderByDescending(h => h.Count).ThenBy(h => h.Name).Take(take).ToList();
        }
    }
}
