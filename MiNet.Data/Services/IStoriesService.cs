using MiNet.Data.Models;
using MiNet.Data.Dtos.Api;
using Microsoft.AspNetCore.Http;
using System;
using System.Collections.Generic;
using System.Linq;
using System.Text;
using System.Threading.Tasks;

namespace MiNet.Data.Services
{
    public interface IStoriesService
    {
        Task<List<Story>> GetAllStoriesAsync();
        Task<Story> CreateStoryAsync(Story story);
        Task<List<StoryApiDto>> GetApiStoriesAsync(int currentUserId);
        Task<StoryApiDto?> CreateApiStoryAsync(int userId, string imageUrl);
        Task<DeleteStoryResult> DeleteStoryAsync(int storyId, int userId);
    }

    public enum DeleteStoryResult { Deleted, NotFound, Forbidden }
}
