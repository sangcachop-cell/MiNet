using MiNet.Data.Models;
using MiNet.Data.Dtos.Api;
using System.Text.RegularExpressions;
using Microsoft.AspNetCore.Http;
using Microsoft.EntityFrameworkCore;
using System;
using System.Collections.Generic;
using System.Linq;
using System.Text;
using System.Threading.Tasks;
using static System.Net.Mime.MediaTypeNames;

namespace MiNet.Data.Services
{
    public class StoriesService : IStoriesService
    {
        private readonly AppDbContext _context;

        public StoriesService(AppDbContext context)
        {
            _context = context;
        }
        public async Task<List<Story>> GetAllStoriesAsync()
        {
            var cutoff = DateTime.Now.AddHours(-24);
            var activeUserIds = ParityQueries.ActiveUsers(_context).Select(user => user.Id);
            var allStories = await _context.Stories
                .AsNoTracking()
                .Where(story => !story.IsDeleted && story.DateCreated >= cutoff && activeUserIds.Contains(story.UserId))
                .Include(s => s.User)
                .OrderByDescending(story => story.DateCreated).ThenByDescending(story => story.Id)
                .Take(100)
                .ToListAsync();

            return allStories;
        }

        public async Task<List<StoryApiDto>> GetApiStoriesAsync(int currentUserId)
        {
            var now = DateTime.Now;
            var stories = await GetAllStoriesAsync();
            return stories.Where(story => story.DateCreated <= now)
                .Select(story => ToApiDto(story, story.User, currentUserId))
                .Where(story => story != null).Select(story => story!).ToList();
        }

        public async Task<StoryApiDto?> CreateApiStoryAsync(int userId, string imageUrl)
        {
            var user = await ParityQueries.ActiveUsers(_context).AsNoTracking()
                .SingleOrDefaultAsync(user => user.Id == userId);
            if (user == null) return null;
            var safeUrl = SafeImagePath(imageUrl, storiesOnly: true);
            if (safeUrl == null) throw new ArgumentException("The story image path is invalid.");
            var story = await CreateStoryAsync(new Story
            {
                UserId = userId,
                ImageUrl = safeUrl,
                DateCreated = DateTime.Now,
                IsDeleted = false
            });
            return ToApiDto(story, user, userId);
        }

        public async Task<DeleteStoryResult> DeleteStoryAsync(int storyId, int userId)
        {
            var story = await _context.Stories.AsNoTracking()
                .Where(story => story.Id == storyId && !story.IsDeleted)
                .Select(story => new { story.UserId }).SingleOrDefaultAsync();
            if (story == null) return DeleteStoryResult.NotFound;
            if (story.UserId != userId) return DeleteStoryResult.Forbidden;
            var changed = await _context.Stories
                .Where(story => story.Id == storyId && story.UserId == userId && !story.IsDeleted)
                .ExecuteUpdateAsync(setters => setters.SetProperty(story => story.IsDeleted, true));
            return changed == 1 ? DeleteStoryResult.Deleted : DeleteStoryResult.NotFound;
        }

        private static StoryApiDto? ToApiDto(Story story, User user, int currentUserId)
        {
            var imageUrl = SafeImagePath(story.ImageUrl, storiesOnly: true);
            if (imageUrl == null) return null;
            var name = user.Name?.Trim();
            if (string.IsNullOrWhiteSpace(name) || name.Contains('@') ||
                string.Equals(name, user.Email, StringComparison.OrdinalIgnoreCase)) name = "User";
            return new StoryApiDto
            {
                Id = story.Id,
                ImageUrl = imageUrl,
                DateCreated = story.DateCreated,
                ExpiresAt = story.DateCreated.AddHours(24),
                IsOwner = story.UserId == currentUserId,
                Author = new StoryAuthorApiDto
                {
                    Id = story.UserId,
                    Name = name,
                    ProfilePictureUrl = SafeImagePath(user.ProfilePictureUrl)
                }
            };
        }

        private static string? SafeImagePath(string? path, bool storiesOnly = false)
        {
            if (string.IsNullOrWhiteSpace(path)) return null;
            var relative = "/" + path.Trim().TrimStart('/');
            if (storiesOnly && !relative.StartsWith("/images/stories/", StringComparison.Ordinal)) return null;
            return Regex.IsMatch(relative, @"^/images/(?:[A-Za-z0-9_-]+/)*[A-Za-z0-9_-]+\.(?:jpe?g|png|gif|webp)$",
                RegexOptions.IgnoreCase | RegexOptions.CultureInvariant) ? relative : null;
        }

        public async Task<Story> CreateStoryAsync(Story story)
        {
            
            await _context.Stories.AddAsync(story);
            await _context.SaveChangesAsync();

            return story;
        }
    }
}
